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

    public async Task<(string PublicKey, string PrivateKey, string Subject)> GetOrCreateVapidKeysAsync()
    {
        var envPub = Environment.GetEnvironmentVariable("VAPID_PUBLIC_KEY") ?? _configuration["Vapid:PublicKey"];
        var envPriv = Environment.GetEnvironmentVariable("VAPID_PRIVATE_KEY") ?? _configuration["Vapid:PrivateKey"];
        var envSubj = Environment.GetEnvironmentVariable("VAPID_SUBJECT") ?? _configuration["Vapid:Subject"] ?? "mailto:tesoreria@omega.local";

        if (!string.IsNullOrWhiteSpace(envPub) && !string.IsNullOrWhiteSpace(envPriv))
            return (envPub.Trim(), envPriv.Trim(), envSubj.Trim());

        var existing = await _context.VapidConfiguraciones.OrderBy(v => v.Id).FirstOrDefaultAsync();
        if (existing != null)
            return (existing.PublicKey, existing.PrivateKey, existing.Subject);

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
            .ToListAsync();

        bool suscritoEste = !string.IsNullOrWhiteSpace(endpointActual) &&
                            activas.Any(s => s.Endpoint == endpointActual.Trim());
        var pub = await GetPublicKeyAsync();

        return new PushEstadoUsuarioDto(suscritoEste, activas.Count, pub);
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

    public async Task<PushEnvioResultado> EnviarPushAUsuarioAsync(int userId, string titulo, string mensaje, string rutaDestino)
    {
        var suscripciones = await _context.PushSuscripciones
            .Where(s => s.UsuarioId == userId && s.Activa)
            .ToListAsync();

        if (suscripciones.Count == 0)
            return new PushEnvioResultado(0, 0, 0, null);

        var (pub, priv, subj) = await GetOrCreateVapidKeysAsync();
        var vapidDetails = new VapidDetails(subj, pub, priv);
        var client = new WebPushClient();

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
            try
            {
                var pushSub = new PushSubscription(sub.Endpoint, sub.P256dh, sub.Auth);
                await client.SendNotificationAsync(pushSub, payload, vapidDetails);
                sub.UltimoEnvioUtc = DateTime.UtcNow;
                sub.UltimoError = null;
                enviados++;
            }
            catch (WebPushException ex) when (ex.StatusCode == HttpStatusCode.Gone || ex.StatusCode == HttpStatusCode.NotFound)
            {
                // Suscripción expirada o revocada en el navegador: desactivar automáticamente
                sub.Activa = false;
                sub.UltimoError = $"Suscripción expirada (HTTP {(int)ex.StatusCode})";
                ultimoError = sub.UltimoError;
                fallidos++;
            }
            catch (Exception ex)
            {
                sub.UltimoError = ex.Message.Length > 400 ? ex.Message[..400] : ex.Message;
                ultimoError = sub.UltimoError;
                fallidos++;
            }
        }

        await _context.SaveChangesAsync();
        return new PushEnvioResultado(suscripciones.Count, enviados, fallidos, ultimoError);
    }
}
