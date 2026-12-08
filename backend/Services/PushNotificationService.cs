using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;
using WebPush;

namespace OmegaTesoreria.Api.Services;

public record PushEnvioResultado(int DispositivosIntentados, int Enviados, int Fallidos, string? UltimoError);

public interface IPushNotificationService
{
    Task<(string PublicKey, string PrivateKey, string Subject)> GetOrCreateVapidKeysAsync();
    Task<string> GetPublicKeyAsync();
    Task<PushEstadoUsuarioDto> GetEstadoUsuarioAsync(int userId, string? endpointActual);
    Task<PushEstadoUsuarioDto> SuscribirAsync(int userId, PushSuscripcionRequest request, string? userAgent);
    Task DesuscribirAsync(int userId, string? endpoint);
    Task DesuscribirPorIdAsync(int userId, int dispositivoId);
    Task<PushDiagnosticoEnvioDto> EnviarPruebaDispositivoAsync(int userId, int? dispositivoId, string? endpointActual);
    Task<PushEnvioResultado> EnviarPushAUsuarioAsync(int userId, string titulo, string mensaje, string rutaDestino);
}

public class PushNotificationService : IPushNotificationService
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _configuration;

    public PushNotificationService(AppDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    private static string DetectarProveedorPush(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return "Desconocido";
        var lower = endpoint.ToLowerInvariant();
        if (lower.Contains("web.push.apple.com")) return "Apple APNs";
        if (lower.Contains("fcm.googleapis.com")) return "Google FCM";
        if (lower.Contains("notify.windows.com")) return "Microsoft WNS";
        if (lower.Contains("updates.push.services.mozilla.com")) return "Mozilla Autopush";
        try
        {
            return new Uri(endpoint).Host;
        }
        catch
        {
            return "Web Push";
        }
    }

    private static (string Plataforma, string Navegador) ParsearUserAgent(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua))
            return ("Dispositivo Web", "Navegador");

        string plataforma = "Escritorio";
        if (ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase)) plataforma = "iPhone (iOS)";
        else if (ua.Contains("iPad", StringComparison.OrdinalIgnoreCase)) plataforma = "iPad (iPadOS)";
        else if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase)) plataforma = "Android";
        else if (ua.Contains("Windows", StringComparison.OrdinalIgnoreCase)) plataforma = "Windows";
        else if (ua.Contains("Macintosh", StringComparison.OrdinalIgnoreCase) || ua.Contains("Mac OS X", StringComparison.OrdinalIgnoreCase)) plataforma = "macOS";
        else if (ua.Contains("Linux", StringComparison.OrdinalIgnoreCase)) plataforma = "Linux";

        string navegador = "Navegador";
        if (ua.Contains("Edg/", StringComparison.OrdinalIgnoreCase) || ua.Contains("EdgiOS", StringComparison.OrdinalIgnoreCase) || ua.Contains("EdgA", StringComparison.OrdinalIgnoreCase))
            navegador = "Edge";
        else if (ua.Contains("CriOS", StringComparison.OrdinalIgnoreCase) || (ua.Contains("Chrome/", StringComparison.OrdinalIgnoreCase) && !ua.Contains("Edg/", StringComparison.OrdinalIgnoreCase)))
            navegador = "Chrome";
        else if (ua.Contains("FxiOS", StringComparison.OrdinalIgnoreCase) || ua.Contains("Firefox/", StringComparison.OrdinalIgnoreCase))
            navegador = "Firefox";
        else if (ua.Contains("Safari/", StringComparison.OrdinalIgnoreCase))
            navegador = "Safari";

        return (plataforma, navegador);
    }

    public async Task<(string PublicKey, string PrivateKey, string Subject)> GetOrCreateVapidKeysAsync()
    {
        var envPub = Environment.GetEnvironmentVariable("VAPID_PUBLIC_KEY") ?? _configuration["Vapid:PublicKey"];
        var envPriv = Environment.GetEnvironmentVariable("VAPID_PRIVATE_KEY") ?? _configuration["Vapid:PrivateKey"];
        var renderUrl = Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL");
        var defaultSubj = !string.IsNullOrWhiteSpace(renderUrl) && renderUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? renderUrl.Trim()
            : "mailto:soporte@omega-tesoreria.org";
        var envSubj = Environment.GetEnvironmentVariable("VAPID_SUBJECT") ?? _configuration["Vapid:Subject"] ?? defaultSubj;

        if (!string.IsNullOrWhiteSpace(envPub) && !string.IsNullOrWhiteSpace(envPriv))
            return (envPub.Trim(), envPriv.Trim(), envSubj.Trim());

        var existing = await _context.VapidConfiguraciones.OrderBy(v => v.Id).FirstOrDefaultAsync();
        if (existing != null)
        {
            var subj = existing.Subject.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
                ? defaultSubj
                : existing.Subject;
            return (existing.PublicKey, existing.PrivateKey, subj);
        }

        var generated = VapidHelper.GenerateVapidKeys();
        var nuevo = new VapidConfiguracion
        {
            PublicKey = generated.PublicKey,
            PrivateKey = generated.PrivateKey,
            Subject = envSubj.Trim(),
            FechaCreacion = DateTime.UtcNow
        };
        _context.VapidConfiguraciones.Add(nuevo);
        await _context.SaveChangesAsync();

        return (nuevo.PublicKey, nuevo.PrivateKey, nuevo.Subject);
    }

    public async Task<string> GetPublicKeyAsync()
    {
        var (pub, _, _) = await GetOrCreateVapidKeysAsync();
        return pub;
    }

    public async Task<PushEstadoUsuarioDto> GetEstadoUsuarioAsync(int userId, string? endpointActual)
    {
        var activas = await _context.PushSuscripciones
            .AsNoTracking()
            .Where(s => s.UsuarioId == userId && s.Activa)
            .OrderByDescending(s => s.UltimoEnvioUtc ?? s.FechaCreacion)
            .ToListAsync();

        var endpointNorm = endpointActual?.Trim();
        bool suscritoEste = !string.IsNullOrWhiteSpace(endpointNorm) &&
                            activas.Any(s => s.Endpoint == endpointNorm);
        var pub = await GetPublicKeyAsync();

        var dispositivos = activas.Select(s =>
        {
            var (plat, nav) = ParsearUserAgent(s.UserAgent);
            return new PushDispositivoDto(
                s.Id,
                plat,
                nav,
                DetectarProveedorPush(s.Endpoint),
                !string.IsNullOrWhiteSpace(endpointNorm) && s.Endpoint == endpointNorm,
                s.Activa,
                s.FechaCreacion,
                s.UltimoEnvioUtc,
                s.UltimoError
            );
        }).ToList();

        return new PushEstadoUsuarioDto(suscritoEste, activas.Count, pub, dispositivos);
    }

    public async Task<PushEstadoUsuarioDto> SuscribirAsync(int userId, PushSuscripcionRequest request, string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(request.Endpoint) ||
            string.IsNullOrWhiteSpace(request.P256dh) ||
            string.IsNullOrWhiteSpace(request.Auth))
        {
            throw new InvalidOperationException("La suscripción Push es inválida.");
        }

        var endpoint = request.Endpoint.Trim();

        // Evitar que otro usuario que compartió el mismo navegador conserve activo este mismo endpoint
        var otrosUsuariosMismoEndpoint = await _context.PushSuscripciones
            .Where(s => s.UsuarioId != userId && s.Endpoint == endpoint && s.Activa)
            .ToListAsync();
        foreach (var otra in otrosUsuariosMismoEndpoint)
        {
            otra.Activa = false;
            otra.UltimoError = "Reasignado a otro usuario autenticado en el mismo dispositivo.";
        }

        var existing = await _context.PushSuscripciones
            .FirstOrDefaultAsync(s => s.UsuarioId == userId && s.Endpoint == endpoint);

        if (existing == null)
        {
            _context.PushSuscripciones.Add(new PushSuscripcion
            {
                UsuarioId = userId,
                Endpoint = endpoint,
                P256dh = request.P256dh.Trim(),
                Auth = request.Auth.Trim(),
                UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : (userAgent.Length > 250 ? userAgent[..250] : userAgent),
                Activa = true,
                FechaCreacion = DateTime.UtcNow
            });
        }
        else
        {
            existing.P256dh = request.P256dh.Trim();
            existing.Auth = request.Auth.Trim();
            existing.UserAgent = string.IsNullOrWhiteSpace(userAgent) ? existing.UserAgent : (userAgent.Length > 250 ? userAgent[..250] : userAgent);
            existing.Activa = true;
            existing.UltimoError = null;
        }

        await _context.SaveChangesAsync();
        return await GetEstadoUsuarioAsync(userId, endpoint);
    }

    public async Task DesuscribirAsync(int userId, string? endpoint)
    {
        var query = _context.PushSuscripciones.Where(s => s.UsuarioId == userId && s.Activa);
        if (!string.IsNullOrWhiteSpace(endpoint))
            query = query.Where(s => s.Endpoint == endpoint.Trim());

        var lista = await query.ToListAsync();
        foreach (var s in lista)
        {
            s.Activa = false;
        }
        await _context.SaveChangesAsync();
    }

    public async Task DesuscribirPorIdAsync(int userId, int dispositivoId)
    {
        var sub = await _context.PushSuscripciones
            .FirstOrDefaultAsync(s => s.Id == dispositivoId && s.UsuarioId == userId);
        if (sub == null)
            throw new InvalidOperationException("No se encontró el dispositivo especificado.");

        sub.Activa = false;
        await _context.SaveChangesAsync();
    }

    private static async Task<(bool Ok, int? StatusCode, bool Expirada, string? Error)> EnviarConReintentoAsync(
        WebPushClient client,
        PushSuscripcion sub,
        string payload,
        VapidDetails vapidDetails)
    {
        var pushSub = new PushSubscription(sub.Endpoint, sub.P256dh, sub.Auth);
        for (int intento = 1; intento <= 2; intento++)
        {
            try
            {
                await client.SendNotificationAsync(pushSub, payload, vapidDetails);
                return (true, (int)HttpStatusCode.Created, false, null);
            }
            catch (WebPushException ex) when (ex.StatusCode == HttpStatusCode.Gone || ex.StatusCode == HttpStatusCode.NotFound)
            {
                return (false, (int)ex.StatusCode, true, $"Suscripción expirada (HTTP {(int)ex.StatusCode})");
            }
            catch (WebPushException ex)
            {
                int code = (int)ex.StatusCode;
                bool esTransitorio = code == 429 || code >= 500;
                if (esTransitorio && intento == 1)
                {
                    await Task.Delay(400);
                    continue;
                }
                return (false, code, false, $"HTTP {code}: {ex.Message}");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                if (intento == 1)
                {
                    await Task.Delay(400);
                    continue;
                }
                return (false, null, false, ex.Message);
            }
            catch (Exception ex)
            {
                return (false, null, false, ex.Message);
            }
        }
        return (false, null, false, "Error desconocido al enviar Push");
    }

    public async Task<PushDiagnosticoEnvioDto> EnviarPruebaDispositivoAsync(int userId, int? dispositivoId, string? endpointActual)
    {
        PushSuscripcion? sub = null;
        if (dispositivoId.HasValue)
        {
            sub = await _context.PushSuscripciones
                .FirstOrDefaultAsync(s => s.Id == dispositivoId.Value && s.UsuarioId == userId && s.Activa);
        }
        else if (!string.IsNullOrWhiteSpace(endpointActual))
        {
            var ep = endpointActual.Trim();
            sub = await _context.PushSuscripciones
                .FirstOrDefaultAsync(s => s.UsuarioId == userId && s.Endpoint == ep && s.Activa);
        }

        if (sub == null)
            throw new InvalidOperationException("No se encontró una suscripción Push activa para el dispositivo seleccionado.");

        var (pub, priv, subj) = await GetOrCreateVapidKeysAsync();
        var vapidDetails = new VapidDetails(subj, pub, priv);
        using var client = new WebPushClient();
        var diagnosticId = $"diag-{Guid.NewGuid():N}"[..16];

        var payload = JsonSerializer.Serialize(new
        {
            title = "Prueba de notificación Omega",
            body = "Si ves este aviso, tu dispositivo recibe notificaciones Push correctamente.",
            url = $"/?tab=deudas&pushAck={diagnosticId}",
            tag = $"omega-diag-{diagnosticId}",
            diagnosticId
        });

        var (ok, statusCode, expirada, error) = await EnviarConReintentoAsync(client, sub, payload, vapidDetails);
        var ahora = DateTime.UtcNow;

        if (ok)
        {
            sub.UltimoEnvioUtc = ahora;
            sub.UltimoError = null;
        }
        else
        {
            if (expirada) sub.Activa = false;
            sub.UltimoError = error != null && error.Length > 400 ? error[..400] : error;
        }

        await _context.SaveChangesAsync();

        return new PushDiagnosticoEnvioDto(
            sub.Id,
            DetectarProveedorPush(sub.Endpoint),
            diagnosticId,
            ok,
            statusCode,
            sub.UltimoError,
            ahora
        );
    }

    public async Task<PushEnvioResultado> EnviarPushAUsuarioAsync(int userId, string titulo, string mensaje, string rutaDestino)
    {
        var suscripciones = await _context.PushSuscripciones
            .Where(s => s.UsuarioId == userId && s.Activa)
            .ToListAsync();

        if (suscripciones.Count == 0)
            return new PushEnvioResultado(0, 0, 0, null);

        var (pub, priv, subj) = await GetOrCreateVapidKeysAsync();
        var vapidDetails = new VapidDetails(subj, pub, priv);
        using var client = new WebPushClient();

        var payload = JsonSerializer.Serialize(new
        {
            title = titulo,
            body = mensaje,
            url = $"/?tab={rutaDestino}",
            tag = $"omega-{rutaDestino}"
        });

        int enviados = 0;
        int fallidos = 0;
        string? ultimoError = null;

        foreach (var sub in suscripciones)
        {
            var (ok, _, expirada, error) = await EnviarConReintentoAsync(client, sub, payload, vapidDetails);
            if (ok)
            {
                sub.UltimoEnvioUtc = DateTime.UtcNow;
                sub.UltimoError = null;
                enviados++;
            }
            else
            {
                if (expirada) sub.Activa = false;
                sub.UltimoError = error != null && error.Length > 400 ? error[..400] : error;
                ultimoError = sub.UltimoError;
                fallidos++;
            }
        }

        await _context.SaveChangesAsync();
        return new PushEnvioResultado(suscripciones.Count, enviados, fallidos, ultimoError);
    }
}
