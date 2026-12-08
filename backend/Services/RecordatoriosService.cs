using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;

namespace OmegaTesoreria.Api.Services;

public interface IRecordatoriosService
{
    Task<RecordatoriosResumenResponseDto> GetRecordatoriosAsync();
    Task<RecordatorioDto> CreateRecordatorioAsync(CreateOrUpdateRecordatorioRequest request, string currentUserName);
    Task<RecordatorioDto> UpdateRecordatorioAsync(int id, CreateOrUpdateRecordatorioRequest request, string currentUserName);
    Task<RecordatorioDto> ToggleEstadoAsync(int id, string currentUserName);
    Task DeleteRecordatorioAsync(int id, string currentUserName);
    Task<List<RecordatorioEjecucionDto>> GetHistorialEjecucionesAsync(int? recordatorioId = null);
    Task<RecordatorioEjecucionDto?> EjecutarRecordatorioPorIdAsync(int id, string? claveCustom = null);
    Task<int> ProcesarRecordatoriosPendientesAsync(DateTime? utcNowOverride = null);

    // Campanita interna
    Task<NotificacionesBandejaDto> GetNotificacionesUsuarioAsync(int userId);
    Task MarcarNotificacionLeidaAsync(int userId, int notificacionId);
    Task MarcarTodasLeidasAsync(int userId);
}

public class RecordatoriosService : IRecordatoriosService
{
    private readonly AppDbContext _context;
    private readonly IDeudasEventosService _deudasService;
    private readonly IPushNotificationService _pushService;

    private static readonly string[] DiasSemanaNombres =
    {
        "Domingo", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado"
    };

    public RecordatoriosService(
        AppDbContext context,
        IDeudasEventosService deudasService,
        IPushNotificationService pushService)
    {
        _context = context;
        _deudasService = deudasService;
        _pushService = pushService;
    }

    internal static TimeZoneInfo ResolveTimeZone(string? tzId)
    {
        var id = string.IsNullOrWhiteSpace(tzId) ? "America/Merida" : tzId.Trim();
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch
        {
            // Fallback en Windows para America/Merida (UTC-6 sin horario de verano)
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time (Mexico)");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("America/Merida", TimeSpan.FromHours(-6), "America/Merida", "America/Merida");
            }
        }
    }

    private static (TimeSpan Hora, string Normalizada) ParseHora(string? horaEnvio)
    {
        if (string.IsNullOrWhiteSpace(horaEnvio) ||
            !TimeSpan.TryParseExact(horaEnvio.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var ts))
        {
            throw new InvalidOperationException("La hora de envío debe tener formato HH:mm (ejemplo: 19:00).");
        }
        return (ts, $"{ts.Hours:D2}:{ts.Minutes:D2}");
    }

    private static (DateTime? ProximoUtc, string TextoLocal) CalcularProximoEnvio(RecordatorioProgramado r, DateTime utcNow)
    {
        if (!r.Activo)
            return (null, "Pausado");

        var tz = ResolveTimeZone(r.ZonaHoraria);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), tz);

        TimeSpan hora = TimeSpan.TryParseExact(r.HoraEnvio, @"hh\:mm", CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : new TimeSpan(19, 0, 0);

        int daysAhead = ((r.DiaSemana - (int)localNow.DayOfWeek) + 7) % 7;
        var candidateLocal = localNow.Date.AddDays(daysAhead).Add(hora);
        if (candidateLocal <= localNow)
            candidateLocal = candidateLocal.AddDays(7);

        var proximoUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(candidateLocal, DateTimeKind.Unspecified), tz);
        var diaNombre = DiasSemanaNombres[Math.Clamp(r.DiaSemana, 0, 6)];
        return (proximoUtc, $"{diaNombre} {candidateLocal:dd/MM/yyyy HH:mm}");
    }

    private static RecordatorioDto MapDto(RecordatorioProgramado r, DateTime utcNow)
    {
        var (proximoUtc, textoLocal) = CalcularProximoEnvio(r, utcNow);
        var diaNombre = DiasSemanaNombres[Math.Clamp(r.DiaSemana, 0, 6)];
        return new RecordatorioDto(
            r.Id,
            r.Nombre,
            r.Descripcion,
            r.TipoRecordatorio,
            r.Frecuencia,
            r.DiaSemana,
            diaNombre,
            r.HoraEnvio,
            r.ZonaHoraria,
            r.EnviarPush,
            r.EnviarCampanita,
            r.TituloNotificacion,
            r.MensajeNotificacion,
            r.Activo,
            r.UltimoEnvioUtc,
            proximoUtc,
            textoLocal,
            r.CreadoPor,
            r.FechaCreacion
        );
    }

    public async Task<RecordatoriosResumenResponseDto> GetRecordatoriosAsync()
    {
        var now = DateTime.UtcNow;
        var list = await _context.RecordatoriosProgramados
            .AsNoTracking()
            .OrderByDescending(r => r.Activo)
            .ThenBy(r => r.DiaSemana)
            .ThenBy(r => r.HoraEnvio)
            .ToListAsync();

        var dtos = list.Select(r => MapDto(r, now)).ToList();
        return new RecordatoriosResumenResponseDto(
            dtos.Count,
            dtos.Count(d => d.Activo),
            dtos.Count(d => !d.Activo),
            dtos);
    }

    private static void ValidateRequest(CreateOrUpdateRecordatorioRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Nombre))
            throw new InvalidOperationException("El nombre del recordatorio es obligatorio.");
        if (request.DiaSemana < 0 || request.DiaSemana > 6)
            throw new InvalidOperationException("El día de la semana debe estar entre 0 (Domingo) y 6 (Sábado).");
        ParseHora(request.HoraEnvio);
        if (!request.EnviarPush && !request.EnviarCampanita)
            throw new InvalidOperationException("Debes habilitar al menos un canal de notificación (Push o Campanita).");
        if (string.IsNullOrWhiteSpace(request.TituloNotificacion))
            throw new InvalidOperationException("El título de la notificación es obligatorio.");
        if (string.IsNullOrWhiteSpace(request.MensajeNotificacion))
            throw new InvalidOperationException("El mensaje de la notificación es obligatorio.");
    }

    public async Task<RecordatorioDto> CreateRecordatorioAsync(CreateOrUpdateRecordatorioRequest request, string currentUserName)
    {
        ValidateRequest(request);
        var (_, horaNorm) = ParseHora(request.HoraEnvio);

        var entity = new RecordatorioProgramado
        {
            Nombre = request.Nombre.Trim(),
            Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim(),
            TipoRecordatorio = string.IsNullOrWhiteSpace(request.TipoRecordatorio) ? "DEUDAS_PENDIENTES" : request.TipoRecordatorio.Trim().ToUpperInvariant(),
            Frecuencia = string.IsNullOrWhiteSpace(request.Frecuencia) ? "SEMANAL" : request.Frecuencia.Trim().ToUpperInvariant(),
            DiaSemana = request.DiaSemana,
            HoraEnvio = horaNorm,
            ZonaHoraria = string.IsNullOrWhiteSpace(request.ZonaHoraria) ? "America/Merida" : request.ZonaHoraria.Trim(),
            EnviarPush = request.EnviarPush,
            EnviarCampanita = request.EnviarCampanita,
            TituloNotificacion = request.TituloNotificacion.Trim(),
            MensajeNotificacion = request.MensajeNotificacion.Trim(),
            Activo = request.Activo,
            CreadoPor = currentUserName,
            FechaCreacion = DateTime.UtcNow
        };

        _context.RecordatoriosProgramados.Add(entity);
        _context.Auditoria.Add(new Auditoria
        {
            UsuarioNombre = currentUserName,
            Accion = "CREAR_RECORDATORIO",
            Entidad = "RecordatorioProgramado",
            EntidadId = "0",
            FechaHora = DateTime.UtcNow,
            Descripcion = $"Creó recordatorio '{entity.Nombre}' ({DiasSemanaNombres[entity.DiaSemana]} {entity.HoraEnvio} {entity.ZonaHoraria})."
        });

        await _context.SaveChangesAsync();
        return MapDto(entity, DateTime.UtcNow);
    }

    public async Task<RecordatorioDto> UpdateRecordatorioAsync(int id, CreateOrUpdateRecordatorioRequest request, string currentUserName)
    {
        ValidateRequest(request);
        var (_, horaNorm) = ParseHora(request.HoraEnvio);

        var entity = await _context.RecordatoriosProgramados.FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new KeyNotFoundException("Recordatorio no encontrado.");

        entity.Nombre = request.Nombre.Trim();
        entity.Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim();
        entity.TipoRecordatorio = string.IsNullOrWhiteSpace(request.TipoRecordatorio) ? "DEUDAS_PENDIENTES" : request.TipoRecordatorio.Trim().ToUpperInvariant();
        entity.Frecuencia = string.IsNullOrWhiteSpace(request.Frecuencia) ? "SEMANAL" : request.Frecuencia.Trim().ToUpperInvariant();
        entity.DiaSemana = request.DiaSemana;
        entity.HoraEnvio = horaNorm;
        entity.ZonaHoraria = string.IsNullOrWhiteSpace(request.ZonaHoraria) ? "America/Merida" : request.ZonaHoraria.Trim();
        entity.EnviarPush = request.EnviarPush;
        entity.EnviarCampanita = request.EnviarCampanita;
        entity.TituloNotificacion = request.TituloNotificacion.Trim();
        entity.MensajeNotificacion = request.MensajeNotificacion.Trim();
        entity.Activo = request.Activo;
        entity.ModificadoPor = currentUserName;
        entity.FechaModificacion = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return MapDto(entity, DateTime.UtcNow);
    }

    public async Task<RecordatorioDto> ToggleEstadoAsync(int id, string currentUserName)
    {
        var entity = await _context.RecordatoriosProgramados.FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new KeyNotFoundException("Recordatorio no encontrado.");

        entity.Activo = !entity.Activo;
        entity.ModificadoPor = currentUserName;
        entity.FechaModificacion = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return MapDto(entity, DateTime.UtcNow);
    }

    public async Task DeleteRecordatorioAsync(int id, string currentUserName)
    {
        var entity = await _context.RecordatoriosProgramados.FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new KeyNotFoundException("Recordatorio no encontrado.");

        _context.Auditoria.Add(new Auditoria
        {
            UsuarioNombre = currentUserName,
            Accion = "ELIMINAR_RECORDATORIO",
            Entidad = "RecordatorioProgramado",
            EntidadId = entity.Id.ToString(),
            FechaHora = DateTime.UtcNow,
            Descripcion = $"Eliminó recordatorio '{entity.Nombre}'."
        });

        _context.RecordatoriosProgramados.Remove(entity);
        await _context.SaveChangesAsync();
    }

    private async Task<RecordatorioEjecucionDto?> EjecutarInternoAsync(
        RecordatorioProgramado rec,
        string claveEjecucion,
        string fechaProgramadaLocal)
    {
        // Idempotencia: evitar doble ejecución del mismo slot (incluso tras reinicios o concurrencia)
        bool yaEjecutado = await _context.RecordatorioEjecuciones
            .AnyAsync(e => e.RecordatorioId == rec.Id && e.ClaveEjecucion == claveEjecucion);
        if (yaEjecutado) return null;

        var canalesList = new List<string>();
        if (rec.EnviarCampanita) canalesList.Add("CAMPANITA");
        if (rec.EnviarPush) canalesList.Add("PUSH");
        var canalesStr = string.Join(", ", canalesList);

        var ejecucion = new RecordatorioEjecucion
        {
            RecordatorioId = rec.Id,
            ClaveEjecucion = claveEjecucion,
            FechaEjecucionUtc = DateTime.UtcNow,
            FechaProgramadaLocal = fechaProgramadaLocal,
            CanalesUtilizados = canalesStr,
            Estado = "COMPLETADO"
        };

        try
        {
            _context.RecordatorioEjecuciones.Add(ejecucion);
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Otra instancia concurrente registró exactamente la misma clave única
            _context.Entry(ejecucion).State = EntityState.Detached;
            return null;
        }

        // Consultar estado ACTUALIZADO de deudas pendientes (nunca listas cacheadas ni montos sensibles en notificación)
        var resumenDeudas = await _deudasService.GetResumenGlobalAsync();
        var destinatarios = resumenDeudas.Usuarios
            .Where(u => u.DeudaTotal > 0m)
            .GroupBy(u => u.UsuarioId)
            .Select(g => g.First())
            .ToList();

        var logs = new List<RecordatorioDestinatarioLogDto>();
        var errores = new List<string>();
        int enviadasOk = 0;
        int fallidas = 0;

        foreach (var dest in destinatarios)
        {
            bool campOk = false;
            bool pushOk = false;
            string? errMsg = null;

            try
            {
                if (rec.EnviarCampanita)
                {
                    bool yaExisteNotif = await _context.NotificacionesUsuario.AnyAsync(n =>
                        n.UsuarioId == dest.UsuarioId && n.RecordatorioEjecucionId == ejecucion.Id);

                    if (!yaExisteNotif)
                    {
                        _context.NotificacionesUsuario.Add(new NotificacionUsuario
                        {
                            UsuarioId = dest.UsuarioId,
                            RecordatorioEjecucionId = ejecucion.Id,
                            RecordatorioId = rec.Id,
                            Titulo = rec.TituloNotificacion,
                            Mensaje = rec.MensajeNotificacion,
                            Tipo = rec.TipoRecordatorio,
                            RutaDestino = "deudas",
                            Leida = false,
                            FechaCreacion = DateTime.UtcNow
                        });
                        await _context.SaveChangesAsync();
                    }
                    campOk = true;
                }

                if (rec.EnviarPush)
                {
                    var pushRes = await _pushService.EnviarPushAUsuarioAsync(
                        dest.UsuarioId,
                        rec.TituloNotificacion,
                        rec.MensajeNotificacion,
                        "deudas");

                    pushOk = pushRes.Enviados > 0;
                    if (pushRes.Fallidos > 0 && !string.IsNullOrWhiteSpace(pushRes.UltimoError))
                        errMsg = pushRes.UltimoError;
                }

                if (campOk || pushOk || !rec.EnviarCampanita)
                    enviadasOk++;
                else
                    fallidas++;
            }
            catch (Exception ex)
            {
                fallidas++;
                errMsg = ex.Message;
                errores.Add($"{dest.Nombre}: {ex.Message}");
            }

            logs.Add(new RecordatorioDestinatarioLogDto(dest.UsuarioId, dest.Nombre, campOk, pushOk, errMsg));
        }

        ejecucion.TotalDestinatarios = destinatarios.Count;
        ejecucion.EnviadasCorrectamente = enviadasOk;
        ejecucion.Fallidas = fallidas;
        ejecucion.Estado = destinatarios.Count == 0
            ? "SIN_DESTINATARIOS"
            : fallidas > 0
            ? "CON_ERRORES"
            : "COMPLETADO";
        ejecucion.DestinatariosJson = JsonSerializer.Serialize(logs);
        ejecucion.DetalleErroresJson = errores.Count > 0 ? JsonSerializer.Serialize(errores) : null;

        rec.UltimaEjecucionLocal = claveEjecucion;
        rec.UltimoEnvioUtc = ejecucion.FechaEjecucionUtc;

        await _context.SaveChangesAsync();

        return MapEjecucionDto(ejecucion, rec.Nombre);
    }

    public async Task<RecordatorioEjecucionDto?> EjecutarRecordatorioPorIdAsync(int id, string? claveCustom = null)
    {
        var rec = await _context.RecordatoriosProgramados.FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new KeyNotFoundException("Recordatorio no encontrado.");

        var tz = ResolveTimeZone(rec.ZonaHoraria);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        var clave = string.IsNullOrWhiteSpace(claveCustom)
            ? $"MANUAL-{localNow:yyyy-MM-ddTHH:mm:ss}-{Guid.NewGuid():N}"
            : claveCustom;

        return await EjecutarInternoAsync(rec, clave, localNow.ToString("yyyy-MM-dd HH:mm"));
    }

    public async Task<int> ProcesarRecordatoriosPendientesAsync(DateTime? utcNowOverride = null)
    {
        var utcNow = utcNowOverride ?? DateTime.UtcNow;
        var activos = await _context.RecordatoriosProgramados
            .Where(r => r.Activo)
            .ToListAsync();

        int ejecutados = 0;

        foreach (var rec in activos)
        {
            var tz = ResolveTimeZone(rec.ZonaHoraria);
            var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), tz);

            if ((int)localNow.DayOfWeek != rec.DiaSemana)
                continue;

            if (!TimeSpan.TryParseExact(rec.HoraEnvio, @"hh\:mm", CultureInfo.InvariantCulture, out var horaTarget))
                continue;

            var scheduledLocal = localNow.Date.Add(horaTarget);
            var diffMinutes = (localNow - scheduledLocal).TotalMinutes;

            // Ventana segura de 15 minutos por si el servidor estuvo suspendido o reiniciando en Render
            if (diffMinutes >= 0 && diffMinutes <= 15)
            {
                var claveSlot = $"{scheduledLocal:yyyy-MM-dd}T{rec.HoraEnvio}";
                var res = await EjecutarInternoAsync(rec, claveSlot, scheduledLocal.ToString("yyyy-MM-dd HH:mm"));
                if (res != null) ejecutados++;
            }
        }

        return ejecutados;
    }

    private static RecordatorioEjecucionDto MapEjecucionDto(RecordatorioEjecucion e, string nombre)
    {
        var dests = new List<RecordatorioDestinatarioLogDto>();
        if (!string.IsNullOrWhiteSpace(e.DestinatariosJson))
        {
            try { dests = JsonSerializer.Deserialize<List<RecordatorioDestinatarioLogDto>>(e.DestinatariosJson) ?? new(); }
            catch { /* ignore */ }
        }

        var errs = new List<string>();
        if (!string.IsNullOrWhiteSpace(e.DetalleErroresJson))
        {
            try { errs = JsonSerializer.Deserialize<List<string>>(e.DetalleErroresJson) ?? new(); }
            catch { /* ignore */ }
        }

        return new RecordatorioEjecucionDto(
            e.Id,
            e.RecordatorioId,
            nombre,
            e.ClaveEjecucion,
            e.FechaEjecucionUtc,
            e.FechaProgramadaLocal,
            e.TotalDestinatarios,
            e.EnviadasCorrectamente,
            e.Fallidas,
            e.CanalesUtilizados,
            e.Estado,
            dests,
            errs
        );
    }

    public async Task<List<RecordatorioEjecucionDto>> GetHistorialEjecucionesAsync(int? recordatorioId = null)
    {
        var query = _context.RecordatorioEjecuciones
            .AsNoTracking()
            .Include(e => e.Recordatorio)
            .AsQueryable();

        if (recordatorioId.HasValue)
            query = query.Where(e => e.RecordatorioId == recordatorioId.Value);

        var list = await query
            .OrderByDescending(e => e.FechaEjecucionUtc)
            .Take(100)
            .ToListAsync();

        return list.Select(e => MapEjecucionDto(e, e.Recordatorio?.Nombre ?? $"Recordatorio #{e.RecordatorioId}")).ToList();
    }

    public async Task<NotificacionesBandejaDto> GetNotificacionesUsuarioAsync(int userId)
    {
        var list = await _context.NotificacionesUsuario
            .AsNoTracking()
            .Where(n => n.UsuarioId == userId)
            .OrderByDescending(n => n.FechaCreacion)
            .Take(40)
            .Select(n => new NotificacionUsuarioDto(
                n.Id,
                n.Titulo,
                n.Mensaje,
                n.Tipo,
                n.RutaDestino,
                n.Leida,
                n.FechaCreacion,
                n.FechaLectura
            ))
            .ToListAsync();

        int noLeidas = await _context.NotificacionesUsuario
            .CountAsync(n => n.UsuarioId == userId && !n.Leida);

        return new NotificacionesBandejaDto(noLeidas, list);
    }

    public async Task MarcarNotificacionLeidaAsync(int userId, int notificacionId)
    {
        var n = await _context.NotificacionesUsuario
            .FirstOrDefaultAsync(x => x.Id == notificacionId && x.UsuarioId == userId);
        if (n == null || n.Leida) return;

        n.Leida = true;
        n.FechaLectura = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    public async Task MarcarTodasLeidasAsync(int userId)
    {
        var pendientes = await _context.NotificacionesUsuario
            .Where(x => x.UsuarioId == userId && !x.Leida)
            .ToListAsync();
        if (pendientes.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var n in pendientes)
        {
            n.Leida = true;
            n.FechaLectura = now;
        }
        await _context.SaveChangesAsync();
    }
}
