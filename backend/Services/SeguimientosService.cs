using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;

namespace OmegaTesoreria.Api.Services;

public interface ISeguimientosService
{
    Task<List<SeguimientoResumenDto>> GetSeguimientosAsync();
    Task<SeguimientoDetalleDto> GetSeguimientoDetalleAsync(int seguimientoId);
    Task<SeguimientoDetalleDto> CreateSeguimientoAsync(CreateSeguimientoRequest request, string currentUserName);
    Task<SeguimientoResumenDto> UpdateSeguimientoAsync(int seguimientoId, UpdateSeguimientoRequest request, string currentUserName);
    Task<SincronizarSeguimientoResultDto> SincronizarExcelAsync(int seguimientoId, Stream? archivoStream, string currentUserName);
    Task<SeguimientoDetalleDto> RelacionarParticipanteOmegaAsync(int seguimientoId, RelacionarParticipanteOmegaRequest request, string currentUserName);
    Task<SeguimientoDetalleDto> RegistrarPagoAsync(int seguimientoId, int participanteId, RegistrarPagoSeguimientoRequest request, int currentUserId, string currentUserName, bool isAdmin);
    Task<SeguimientoDetalleDto> CambiarAsistenciaAsync(int seguimientoId, int participanteId, CambiarAsistenciaRequest request, int currentUserId, string currentUserName, bool isAdmin);
    Task<SeguimientoDetalleDto> CambiarAsistenciaLoteAsync(int seguimientoId, CambiarAsistenciaLoteRequest request, int currentUserId, string currentUserName, bool isAdmin);
    Task<SeguimientoDetalleDto> CerrarSeguimientoAsync(int seguimientoId, string currentUserName);
    Task<SeguimientoDetalleDto> ReabrirSeguimientoAsync(int seguimientoId, string currentUserName);
}

public class SeguimientosService : ISeguimientosService
{
    private readonly AppDbContext _context;
    private readonly IDeudasEventosService _deudasService;
    private readonly IHttpClientFactory? _httpClientFactory;

    public SeguimientosService(
        AppDbContext context,
        IDeudasEventosService deudasService,
        IHttpClientFactory? httpClientFactory = null)
    {
        _context = context;
        _deudasService = deudasService;
        _httpClientFactory = httpClientFactory;
    }

    internal static string NormalizarNombre(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var collapsed = Regex.Replace(texto.Trim().ToLowerInvariant(), @"\s+", " ");
        var formD = collapsed.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static DateTime EnsureUtc(DateTime dt) =>
        dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : dt.ToUniversalTime();

    private static (int? MatchId, string? MatchNombre) BuscarPosibleCoincidencia(
        SeguimientoParticipante externo,
        List<SeguimientoParticipante> omegaSinVincular)
    {
        if (externo.UsuarioId != null || string.IsNullOrWhiteSpace(externo.NombreNormalizado))
            return (null, null);

        var tokensExt = externo.NombreNormalizado
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3)
            .ToHashSet();

        foreach (var om in omegaSinVincular)
        {
            var nombreOmNorm = NormalizarNombre(om.Usuario?.Nombre);
            if (string.IsNullOrEmpty(nombreOmNorm)) continue;

            if (nombreOmNorm == externo.NombreNormalizado ||
                nombreOmNorm.Contains(externo.NombreNormalizado) ||
                externo.NombreNormalizado.Contains(nombreOmNorm))
            {
                return (om.Id, om.Usuario?.Nombre);
            }

            if (tokensExt.Count >= 2)
            {
                var tokensOm = nombreOmNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int comunes = tokensOm.Count(t => t.Length >= 3 && tokensExt.Contains(t));
                if (comunes >= 2)
                    return (om.Id, om.Usuario?.Nombre);
            }
        }

        return (null, null);
    }

    private static SeguimientoDetalleDto BuildDetalleDto(SeguimientoRetiro seg)
    {
        decimal cuota = seg.ActividadDeuda?.Importe ?? 0m;
        var participantes = seg.Participantes.ToList();
        var omegaSinVincular = participantes.Where(p => p.UsuarioId != null && p.Origen == "OMEGA").ToList();

        var participanteDtos = new List<SeguimientoParticipanteDto>(participantes.Count);
        decimal totalPagosRegistrados = 0m;
        decimal totalPendientePago = 0m;

        foreach (var p in participantes)
        {
            bool esOmega = p.UsuarioId != null;
            decimal totalPagado = 0m;
            decimal totalAjustado = 0m;

            if (esOmega && p.AsignacionActividadDeuda != null)
            {
                totalPagado = (p.AsignacionActividadDeuda.HistorialPagos ?? Enumerable.Empty<HistorialPagoDeuda>())
                    .Where(h => h.Estado == "CONFIRMADO")
                    .Sum(h => h.Importe);
                totalAjustado = (p.AsignacionActividadDeuda.Ajustes ?? Enumerable.Empty<AjusteDeuda>())
                    .Where(a => a.Estado == "CONFIRMADO")
                    .Sum(a => a.Importe);
            }
            else
            {
                totalPagado = (p.Pagos ?? Enumerable.Empty<SeguimientoRetiroPago>())
                    .Where(pg => pg.Estado == "CONFIRMADO")
                    .Sum(pg => pg.Importe);
            }

            // Si quedó marcado como No asistió, se considera resuelto sin deuda pendiente
            bool noAsistio = p.EstadoAsistencia == "NO_ASISTIO" ||
                             (esOmega && p.AsignacionActividadDeuda?.Estado == "NO_ASISTIO" && p.EstadoAsistencia == "NO_ASISTIO");

            decimal saldoPendiente = noAsistio
                ? 0m
                : Math.Max(0m, cuota - (totalPagado + totalAjustado));

            string estadoPago;
            if (noAsistio && totalPagado <= 0m)
                estadoPago = "NO_APLICA";
            else if (noAsistio && totalPagado > 0m)
                estadoPago = "PAGADO_NO_ASISTIO";
            else if (cuota > 0 && saldoPendiente <= 0m)
                estadoPago = "PAGADO";
            else if (totalPagado + totalAjustado > 0m)
                estadoPago = "PARCIAL";
            else
                estadoPago = "PENDIENTE";

            totalPagosRegistrados += totalPagado;
            totalPendientePago += saldoPendiente;

            var (matchId, matchNombre) = esOmega
                ? (null, null)
                : BuscarPosibleCoincidencia(p, omegaSinVincular);

            var nombreCompleto = esOmega
                ? (p.Usuario?.Nombre ?? p.NombreExcel ?? $"Usuario #{p.UsuarioId}")
                : (p.NombreExcel ?? "Participante externo");

            participanteDtos.Add(new SeguimientoParticipanteDto(
                p.Id,
                p.SeguimientoRetiroId,
                nombreCompleto,
                p.NombreExcel,
                p.UsuarioId,
                p.Usuario?.Nombre,
                p.AsignacionActividadDeudaId,
                p.Origen,
                esOmega,
                cuota,
                totalPagado,
                totalAjustado,
                saldoPendiente,
                estadoPago,
                p.EstadoAsistencia,
                p.FechaAsistencia,
                p.AsistenciaRegistradaPor,
                matchId,
                matchNombre
            ));
        }

        participanteDtos = participanteDtos
            .OrderBy(p => p.NombreCompleto, StringComparer.Create(CultureInfo.GetCultureInfo("es-MX"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace))
            .ThenBy(p => p.Id)
            .ToList();

        var resumen = new SeguimientoResumenDto(
            seg.Id,
            seg.Nombre,
            seg.ActividadDeudaId,
            seg.ActividadDeuda?.Nombre ?? string.Empty,
            cuota,
            seg.GoogleSheetsUrl,
            seg.Estado,
            seg.CreadoPor,
            seg.FechaCreacion,
            seg.UltimaSincronizacion,
            seg.CerradoPor,
            seg.FechaCierre,
            participantes.Count,
            participantes.Count(p => p.UsuarioId != null),
            participantes.Count(p => p.UsuarioId == null),
            totalPagosRegistrados,
            totalPendientePago,
            participantes.Count(p => p.EstadoAsistencia == "ASISTIO"),
            participantes.Count(p => p.EstadoAsistencia == "NO_ASISTIO"),
            participantes.Count(p => p.EstadoAsistencia == "PENDIENTE")
        );

        var pagosDto = seg.Pagos
            .OrderByDescending(pg => pg.FechaPago)
            .ThenByDescending(pg => pg.Id)
            .Select(pg =>
            {
                var part = participantes.FirstOrDefault(x => x.Id == pg.ParticipanteId);
                var nombrePart = part?.Usuario?.Nombre ?? part?.NombreExcel ?? $"Participante #{pg.ParticipanteId}";
                return new SeguimientoPagoDto(
                    pg.Id,
                    pg.ParticipanteId,
                    nombrePart,
                    pg.EsExterno,
                    pg.Importe,
                    pg.FormaPago,
                    pg.CajaId,
                    pg.CajaNombre,
                    pg.FechaPago,
                    pg.RegistradoPor,
                    pg.OperacionTesoreriaId,
                    pg.HistorialPagoDeudaId,
                    pg.Estado
                );
            })
            .ToList();

        var historialDto = seg.Historial
            .OrderByDescending(h => h.FechaEvento)
            .ThenByDescending(h => h.Id)
            .Select(h => new SeguimientoHistorialDto(
                h.Id,
                h.ParticipanteId,
                h.TipoEvento,
                h.Descripcion,
                h.UsuarioNombre,
                h.FechaEvento
            ))
            .ToList();

        return new SeguimientoDetalleDto(resumen, participanteDtos, pagosDto, historialDto);
    }

    private async Task<SeguimientoRetiro> LoadSeguimientoCompletoAsync(int seguimientoId)
    {
        return await _context.SeguimientosRetiro
            .Include(s => s.ActividadDeuda)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.AsignacionActividadDeuda!)
                    .ThenInclude(a => a.HistorialPagos)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.AsignacionActividadDeuda!)
                    .ThenInclude(a => a.Ajustes)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Pagos)
            .Include(s => s.Pagos)
            .Include(s => s.Historial)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId)
            ?? throw new KeyNotFoundException("Seguimiento de retiro no encontrado.");
    }

    public async Task<List<SeguimientoResumenDto>> GetSeguimientosAsync()
    {
        var list = await _context.SeguimientosRetiro
            .AsNoTracking()
            .Include(s => s.ActividadDeuda)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.AsignacionActividadDeuda!)
                    .ThenInclude(a => a.HistorialPagos)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.AsignacionActividadDeuda!)
                    .ThenInclude(a => a.Ajustes)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Pagos)
            .OrderByDescending(s => s.FechaCreacion)
            .ToListAsync();

        return list.Select(s => BuildDetalleDto(s).Resumen).ToList();
    }

    public async Task<SeguimientoDetalleDto> GetSeguimientoDetalleAsync(int seguimientoId)
    {
        var seg = await LoadSeguimientoCompletoAsync(seguimientoId);
        return BuildDetalleDto(seg);
    }

    public async Task<SeguimientoDetalleDto> CreateSeguimientoAsync(CreateSeguimientoRequest request, string currentUserName)
    {
        if (string.IsNullOrWhiteSpace(request.Nombre))
            throw new InvalidOperationException("El nombre del seguimiento o retiro es obligatorio.");

        var actividad = await _context.ActividadesDeuda
            .FirstOrDefaultAsync(a => a.Id == request.ActividadDeudaId)
            ?? throw new KeyNotFoundException("La actividad seleccionada en Deudas no existe.");

        // Asegurar que todos los usuarios Omega activos tengan su asignación existente en Deudas (sin duplicar)
        await _deudasService.AsignarUsuariosFaltantesAsync(actividad.Id, currentUserName);

        var asignaciones = await _context.AsignacionesActividadDeuda
            .Include(a => a.Usuario)
            .Where(a => a.ActividadDeudaId == actividad.Id)
            .ToListAsync();

        var seg = new SeguimientoRetiro
        {
            Nombre = request.Nombre.Trim(),
            ActividadDeudaId = actividad.Id,
            GoogleSheetsUrl = string.IsNullOrWhiteSpace(request.GoogleSheetsUrl) ? null : request.GoogleSheetsUrl.Trim(),
            Estado = "ABIERTO",
            CreadoPor = currentUserName,
            FechaCreacion = DateTime.UtcNow
        };

        foreach (var asig in asignaciones)
        {
            if (asig.Usuario == null || !asig.Usuario.Activo) continue;
            seg.Participantes.Add(new SeguimientoParticipante
            {
                UsuarioId = asig.UsuarioId,
                AsignacionActividadDeudaId = asig.Id,
                NombreNormalizado = NormalizarNombre(asig.Usuario.Nombre),
                Origen = "OMEGA",
                EstadoAsistencia = asig.Estado == "NO_ASISTIO" ? "NO_ASISTIO" : "PENDIENTE",
                FechaRegistro = DateTime.UtcNow
            });
        }

        seg.Historial.Add(new SeguimientoRetiroHistorial
        {
            TipoEvento = "CREACION",
            Descripcion = $"Seguimiento '{seg.Nombre}' creado y relacionado con la actividad '{actividad.Nombre}' (${actividad.Importe:N2}).",
            UsuarioNombre = currentUserName,
            FechaEvento = DateTime.UtcNow
        });

        _context.SeguimientosRetiro.Add(seg);
        _context.Auditoria.Add(new Auditoria
        {
            UsuarioNombre = currentUserName,
            Accion = "CREAR_SEGUIMIENTO_RETIRO",
            Entidad = "SeguimientoRetiro",
            EntidadId = actividad.Id.ToString(),
            FechaHora = DateTime.UtcNow,
            Descripcion = $"Creó seguimiento '{seg.Nombre}' vinculado a actividad de deuda '{actividad.Nombre}' con {seg.Participantes.Count} usuarios Omega."
        });

        await _context.SaveChangesAsync();
        return await GetSeguimientoDetalleAsync(seg.Id);
    }

    public async Task<SeguimientoResumenDto> UpdateSeguimientoAsync(int seguimientoId, UpdateSeguimientoRequest request, string currentUserName)
    {
        if (string.IsNullOrWhiteSpace(request.Nombre))
            throw new InvalidOperationException("El nombre del seguimiento es obligatorio.");

        var seg = await _context.SeguimientosRetiro
            .FirstOrDefaultAsync(s => s.Id == seguimientoId)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        seg.Nombre = request.Nombre.Trim();
        seg.GoogleSheetsUrl = string.IsNullOrWhiteSpace(request.GoogleSheetsUrl) ? null : request.GoogleSheetsUrl.Trim();

        await _context.SaveChangesAsync();
        return (await GetSeguimientoDetalleAsync(seguimientoId)).Resumen;
    }

    private static string? BuildGoogleSheetsExportUrl(string url)
    {
        var match = Regex.Match(url, @"spreadsheets/d/([a-zA-Z0-9-_]+)");
        if (!match.Success) return null;

        var sheetId = match.Groups[1].Value;
        var gidMatch = Regex.Match(url, @"[?&#]gid=(\d+)");
        var gidQuery = gidMatch.Success ? $"&gid={gidMatch.Groups[1].Value}" : string.Empty;
        return $"https://docs.google.com/spreadsheets/d/{sheetId}/export?format=xlsx{gidQuery}";
    }

    private async Task<byte[]> DescargarGoogleSheetXlsxAsync(string url)
    {
        var exportUrl = BuildGoogleSheetsExportUrl(url)
            ?? throw new InvalidOperationException("El enlace de Google Sheets no es válido. Usa la URL completa de la hoja de cálculo o sube el archivo .xlsx directamente.");

        var client = _httpClientFactory?.CreateClient() ?? new HttpClient();
        client.Timeout = TimeSpan.FromSeconds(25);

        using var response = await client.GetAsync(exportUrl);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"No se pudo descargar la hoja de Google Sheets (HTTP {(int)response.StatusCode}). Verifica que el enlace tenga acceso de lectura o sube el archivo .xlsx manualmente.");

        return await response.Content.ReadAsByteArrayAsync();
    }

    /// <summary>
    /// Extrae ÚNICAMENTE el nombre completo del participante desde un archivo Excel (.xlsx).
    /// No importa ni lee ninguna otra columna (teléfono, correo, forma de pago, fecha, estado, etc.).
    /// </summary>
    internal static List<string> ExtraerSoloNombresDeExcel(Stream excelStream)
    {
        using var workbook = new XLWorkbook(excelStream);
        var ws = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidOperationException("El archivo de Excel no contiene ninguna hoja.");

        var rangeUsed = ws.RangeUsed();
        if (rangeUsed == null)
            return new List<string>();

        int firstRow = rangeUsed.FirstRow().RowNumber();
        int lastRow = rangeUsed.LastRow().RowNumber();
        int firstCol = rangeUsed.FirstColumn().ColumnNumber();
        int lastCol = rangeUsed.LastColumn().ColumnNumber();

        int nameCol = -1;
        int startDataRow = firstRow;

        // Buscar encabezado explícito de nombre completo en las primeras filas
        int headerScanEnd = Math.Min(lastRow, firstRow + 4);
        for (int r = firstRow; r <= headerScanEnd && nameCol == -1; r++)
        {
            for (int c = firstCol; c <= lastCol; c++)
            {
                var headerNorm = NormalizarNombre(ws.Cell(r, c).GetString());
                if (headerNorm is "nombre completo" or "nombre" or "nombres" or "participante" or "asistente" or "nombre y apellido" or "nombre completo del participante")
                {
                    nameCol = c;
                    startDataRow = r + 1;
                    break;
                }
            }
        }

        if (nameCol == -1)
        {
            nameCol = firstCol;
            var firstCellNorm = NormalizarNombre(ws.Cell(firstRow, nameCol).GetString());
            if (firstCellNorm.Contains("nombre") || firstCellNorm.Contains("participante") || firstCellNorm == "#")
                startDataRow = firstRow + 1;
        }

        var nombres = new List<string>();
        var vistosNorm = new HashSet<string>();

        for (int r = startDataRow; r <= lastRow; r++)
        {
            var raw = ws.Cell(r, nameCol).GetString();
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var cleaned = Regex.Replace(raw.Trim(), @"\s+", " ");
            var norm = NormalizarNombre(cleaned);
            if (string.IsNullOrWhiteSpace(norm)) continue;
            if (vistosNorm.Add(norm))
                nombres.Add(cleaned);
        }

        return nombres;
    }

    public async Task<SincronizarSeguimientoResultDto> SincronizarExcelAsync(int seguimientoId, Stream? archivoStream, string currentUserName)
    {
        var seg = await _context.SeguimientosRetiro
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento está cerrado. Reábrelo antes de sincronizar nuevos participantes.");

        List<string> nombresLeidos;
        if (archivoStream != null)
        {
            nombresLeidos = ExtraerSoloNombresDeExcel(archivoStream);
        }
        else if (!string.IsNullOrWhiteSpace(seg.GoogleSheetsUrl))
        {
            var bytes = await DescargarGoogleSheetXlsxAsync(seg.GoogleSheetsUrl);
            using var ms = new MemoryStream(bytes);
            nombresLeidos = ExtraerSoloNombresDeExcel(ms);
        }
        else
        {
            throw new InvalidOperationException("Configura un enlace de Google Sheets o adjunta un archivo .xlsx para actualizar.");
        }

        // Solo omitir nombres que ya existen en este seguimiento provenientes de Excel (externos o ya vinculados a Omega)
        var existentesPorNorm = seg.Participantes
            .Where(p => !string.IsNullOrWhiteSpace(p.NombreExcel))
            .Select(p => NormalizarNombre(p.NombreExcel))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToHashSet();

        int agregados = 0;
        int omitidos = 0;
        var nuevosExternos = new List<SeguimientoParticipante>();

        foreach (var nombre in nombresLeidos)
        {
            var norm = NormalizarNombre(nombre);
            if (existentesPorNorm.Contains(norm))
            {
                omitidos++;
                continue;
            }

            existentesPorNorm.Add(norm);
            var nuevo = new SeguimientoParticipante
            {
                SeguimientoRetiroId = seg.Id,
                NombreExcel = nombre,
                NombreNormalizado = norm,
                Origen = "EXCEL_EXTERNO",
                EstadoAsistencia = "PENDIENTE",
                FechaRegistro = DateTime.UtcNow
            };
            seg.Participantes.Add(nuevo);
            nuevosExternos.Add(nuevo);
            agregados++;
        }

        var omegaSinVincular = seg.Participantes.Where(p => p.UsuarioId != null && p.Origen == "OMEGA").ToList();
        int coincidencias = seg.Participantes
            .Where(p => p.UsuarioId == null)
            .Count(ext => BuscarPosibleCoincidencia(ext, omegaSinVincular).MatchId != null);

        var ahora = DateTime.UtcNow;
        seg.UltimaSincronizacion = ahora;

        seg.Historial.Add(new SeguimientoRetiroHistorial
        {
            TipoEvento = "SINCRONIZACION_EXCEL",
            Descripcion = $"Sincronización completada: {nombresLeidos.Count} leídos, {agregados} nuevos agregados, {omitidos} existentes omitidos.",
            UsuarioNombre = currentUserName,
            FechaEvento = ahora
        });

        _context.Auditoria.Add(new Auditoria
        {
            UsuarioNombre = currentUserName,
            Accion = "SINCRONIZAR_SEGUIMIENTO_EXCEL",
            Entidad = "SeguimientoRetiro",
            EntidadId = seg.Id.ToString(),
            FechaHora = ahora,
            Descripcion = $"Sincronización Excel/Sheets en '{seg.Nombre}': +{agregados} nuevos, {omitidos} ya existentes."
        });

        await _context.SaveChangesAsync();

        return new SincronizarSeguimientoResultDto(
            nombresLeidos.Count,
            agregados,
            omitidos,
            coincidencias,
            ahora,
            agregados > 0
                ? $"Se agregaron {agregados} participante(s) nuevo(s)."
                : "No se encontraron participantes nuevos en el archivo.");
    }

    public async Task<SeguimientoDetalleDto> RelacionarParticipanteOmegaAsync(
        int seguimientoId,
        RelacionarParticipanteOmegaRequest request,
        string currentUserName)
    {
        if (request.ParticipanteExternoId == request.ParticipanteOmegaId)
            throw new InvalidOperationException("Selecciona un participante externo y un usuario Omega distintos.");

        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var seg = await _context.SeguimientosRetiro
                .Include(s => s.ActividadDeuda)
                .Include(s => s.Participantes)
                    .ThenInclude(p => p.Usuario)
                .Include(s => s.Participantes)
                    .ThenInclude(p => p.Pagos)
                .FirstOrDefaultAsync(s => s.Id == seguimientoId)
                ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

            if (seg.Estado == "CERRADO")
                throw new InvalidOperationException("El seguimiento está cerrado.");

            var externo = seg.Participantes.FirstOrDefault(p => p.Id == request.ParticipanteExternoId)
                ?? throw new KeyNotFoundException("Participante externo no encontrado en este seguimiento.");
            var omega = seg.Participantes.FirstOrDefault(p => p.Id == request.ParticipanteOmegaId)
                ?? throw new KeyNotFoundException("Usuario Omega no encontrado en este seguimiento.");

            if (externo.UsuarioId != null)
                throw new InvalidOperationException("El participante origen ya está vinculado a una cuenta Omega.");
            if (omega.UsuarioId == null)
                throw new InvalidOperationException("El registro destino debe ser un usuario Omega.");

            // Unificar en una sola persona conservando relación con Excel y cuenta Omega
            omega.NombreExcel = externo.NombreExcel;
            if (!string.IsNullOrWhiteSpace(externo.NombreNormalizado))
                omega.NombreNormalizado = externo.NombreNormalizado;
            omega.Origen = "OMEGA_VINCULADO";
            omega.FechaVinculacion = DateTime.UtcNow;
            omega.VinculadoPor = currentUserName;

            if (omega.EstadoAsistencia == "PENDIENTE" && externo.EstadoAsistencia != "PENDIENTE")
            {
                omega.EstadoAsistencia = externo.EstadoAsistencia;
                omega.FechaAsistencia = externo.FechaAsistencia;
                omega.AsistenciaRegistradaPor = externo.AsistenciaRegistradaPor;
            }

            // Reasignar historial de pagos del registro externo al unificado sin duplicar entradas a caja
            var pagosExterno = await _context.SeguimientoRetiroPagos
                .Where(pg => pg.ParticipanteId == externo.Id)
                .ToListAsync();
            foreach (var pg in pagosExterno)
            {
                pg.ParticipanteId = omega.Id;
            }

            _context.SeguimientoParticipantes.Remove(externo);

            var nombreOmega = omega.Usuario?.Nombre ?? $"Usuario #{omega.UsuarioId}";
            _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
            {
                SeguimientoRetiroId = seg.Id,
                ParticipanteId = omega.Id,
                TipoEvento = "VINCULACION_OMEGA",
                Descripcion = $"Se relacionó el registro de Excel '{externo.NombreExcel}' con el usuario Omega '{nombreOmega}'.",
                UsuarioNombre = currentUserName,
                FechaEvento = DateTime.UtcNow
            });

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioNombre = currentUserName,
                Accion = "VINCULAR_PARTICIPANTE_OMEGA",
                Entidad = "SeguimientoParticipante",
                EntidadId = omega.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"En seguimiento '{seg.Nombre}', vinculó '{externo.NombreExcel}' con usuario Omega '{nombreOmega}'."
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    public async Task<SeguimientoDetalleDto> RegistrarPagoAsync(
        int seguimientoId,
        int participanteId,
        RegistrarPagoSeguimientoRequest request,
        int currentUserId,
        string currentUserName,
        bool isAdmin)
    {
        var formaPago = (request.FormaPago ?? string.Empty).Trim().ToUpperInvariant();
        if (formaPago != "EFECTIVO" && formaPago != "TRANSFERENCIA")
            throw new InvalidOperationException("La forma de pago únicamente puede ser EFECTIVO o TRANSFERENCIA.");

        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            bool yaProcesado = await _context.SeguimientoRetiroPagos.AnyAsync(pg =>
                pg.SeguimientoRetiroId == seguimientoId &&
                pg.ParticipanteId == participanteId &&
                pg.IdempotencyKey == request.IdempotencyKey &&
                pg.Estado == "CONFIRMADO");
            if (yaProcesado)
                return await GetSeguimientoDetalleAsync(seguimientoId);
        }

        var participante = await _context.SeguimientoParticipantes
            .Include(p => p.SeguimientoRetiro!)
                .ThenInclude(s => s.ActividadDeuda)
            .Include(p => p.Usuario)
            .Include(p => p.Pagos)
            .FirstOrDefaultAsync(p => p.Id == participanteId && p.SeguimientoRetiroId == seguimientoId)
            ?? throw new KeyNotFoundException("Participante no encontrado en este seguimiento.");

        var seg = participante.SeguimientoRetiro!;
        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento está cerrado y no admite nuevos pagos.");

        if (participante.EstadoAsistencia == "NO_ASISTIO")
            throw new InvalidOperationException("El participante está marcado como 'No asistió' y no debe generar pagos ni entradas a caja.");

        // CASO 1: Participante Omega -> delegar íntegramente al proceso financiero existente de Deudas
        if (participante.UsuarioId != null && participante.AsignacionActividadDeudaId != null)
        {
            var asigDto = await _deudasService.RegistrarPagoAsync(
                participante.AsignacionActividadDeudaId.Value,
                new RegistrarPagoDeudaRequest(request.Importe, formaPago, request.CajaId, request.FechaPago),
                currentUserId,
                currentUserName,
                isAdmin);

            var ultimoAbono = await _context.HistorialPagosDeuda
                .AsNoTracking()
                .Where(h => h.AsignacionActividadDeudaId == participante.AsignacionActividadDeudaId.Value && h.Estado == "CONFIRMADO")
                .OrderByDescending(h => h.Id)
                .FirstOrDefaultAsync();

            if (ultimoAbono != null)
            {
                _context.SeguimientoRetiroPagos.Add(new SeguimientoRetiroPago
                {
                    SeguimientoRetiroId = seg.Id,
                    ParticipanteId = participante.Id,
                    Importe = ultimoAbono.Importe,
                    FormaPago = ultimoAbono.FormaPago,
                    CajaId = ultimoAbono.CajaId,
                    CajaNombre = ultimoAbono.CajaNombre,
                    FechaPago = ultimoAbono.FechaPago,
                    RegistradoPor = currentUserName,
                    UsuarioRegistroId = currentUserId,
                    OperacionTesoreriaId = ultimoAbono.OperacionTesoreriaId,
                    HistorialPagoDeudaId = ultimoAbono.Id,
                    EsExterno = false,
                    Estado = "CONFIRMADO",
                    IdempotencyKey = request.IdempotencyKey,
                    FechaRegistro = DateTime.UtcNow
                });

                _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
                {
                    SeguimientoRetiroId = seg.Id,
                    ParticipanteId = participante.Id,
                    TipoEvento = "PAGO",
                    Descripcion = $"Pago Omega de ${ultimoAbono.Importe:N2} ({formaPago}) en '{ultimoAbono.CajaNombre}' aplicado a deuda existente de {participante.Usuario?.Nombre}.",
                    UsuarioNombre = currentUserName,
                    FechaEvento = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
            }

            return await GetSeguimientoDetalleAsync(seguimientoId);
        }

        // CASO 2: Participante Externo -> registrar entrada directa a Caja sin crear deuda en Deudas
        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            decimal cuota = seg.ActividadDeuda?.Importe ?? 0m;
            if (cuota <= 0)
                throw new InvalidOperationException("La cuota de la actividad debe ser mayor a cero.");

            decimal pagadoPrevio = participante.Pagos
                .Where(pg => pg.Estado == "CONFIRMADO")
                .Sum(pg => pg.Importe);

            decimal saldoPendiente = Math.Max(0m, cuota - pagadoPrevio);
            if (saldoPendiente <= 0)
                throw new InvalidOperationException("Este participante ya cubrió la cuota completa ($0.00 pendiente).");

            decimal monto = request.Importe.HasValue && request.Importe.Value > 0
                ? request.Importe.Value
                : saldoPendiente;

            if (monto <= 0)
                throw new InvalidOperationException("El importe debe ser mayor a cero.");
            if (monto > saldoPendiente)
                throw new InvalidOperationException($"El importe (${monto:N2}) supera el saldo pendiente (${saldoPendiente:N2}).");

            var caja = await _context.Cajas.FirstOrDefaultAsync(c => c.Id == request.CajaId)
                ?? throw new InvalidOperationException("La caja seleccionada no existe.");
            if (!caja.Activa)
                throw new InvalidOperationException($"La caja '{caja.Nombre}' no está activa.");

            if (formaPago == "EFECTIVO" && !string.Equals(caja.Tipo, "EFECTIVO", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Los pagos en EFECTIVO deben registrarse en una caja de efectivo.");
            if (formaPago == "TRANSFERENCIA" && !string.Equals(caja.Tipo, "TRANSFERENCIAS", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Los pagos por TRANSFERENCIA deben registrarse en una caja de Transferencias.");

            var fechaPago = request.FechaPago.HasValue ? EnsureUtc(request.FechaPago.Value) : DateTime.UtcNow;
            var nombreParticipante = participante.NombreExcel ?? "Participante externo";

            caja.SaldoActual += monto;

            var operacion = new Operacion
            {
                TipoOperacion = "ENTRADA",
                CajaDestinoId = caja.Id,
                FechaOperacion = fechaPago,
                Importe = monto,
                Concepto = $"Pago retiro '{seg.Nombre}' - {nombreParticipante}",
                Descripcion = $"Pago externo de ${monto:N2} en {formaPago} para '{seg.Nombre}' ({nombreParticipante})",
                Estado = "CONFIRMADA",
                UsuarioId = currentUserId,
                UsuarioNombre = currentUserName,
                FechaRegistro = DateTime.UtcNow,
                Observaciones = $"SeguimientoRetiroId:{seg.Id}|ParticipanteId:{participante.Id}|Externo:true|FormaPago:{formaPago}"
            };

            _context.Operaciones.Add(operacion);
            await _context.SaveChangesAsync();

            _context.SeguimientoRetiroPagos.Add(new SeguimientoRetiroPago
            {
                SeguimientoRetiroId = seg.Id,
                ParticipanteId = participante.Id,
                Importe = monto,
                FormaPago = formaPago,
                CajaId = caja.Id,
                CajaNombre = caja.Nombre,
                FechaPago = fechaPago,
                RegistradoPor = currentUserName,
                UsuarioRegistroId = currentUserId,
                OperacionTesoreriaId = operacion.Id,
                HistorialPagoDeudaId = null,
                EsExterno = true,
                Estado = "CONFIRMADO",
                IdempotencyKey = request.IdempotencyKey,
                FechaRegistro = DateTime.UtcNow
            });

            _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
            {
                SeguimientoRetiroId = seg.Id,
                ParticipanteId = participante.Id,
                TipoEvento = "PAGO",
                Descripcion = $"Pago externo de ${monto:N2} ({formaPago}) registrado en '{caja.Nombre}' para {nombreParticipante}.",
                UsuarioNombre = currentUserName,
                FechaEvento = DateTime.UtcNow
            });

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = currentUserId,
                UsuarioNombre = currentUserName,
                Accion = "PAGO_SEGUIMIENTO_EXTERNO",
                Entidad = "SeguimientoRetiroPago",
                EntidadId = participante.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Pago externo ${monto:N2} ({formaPago}) en '{caja.Nombre}' para '{nombreParticipante}' en '{seg.Nombre}'."
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    private async Task ActualizarAsistenciaInternoAsync(
        SeguimientoRetiro seg,
        SeguimientoParticipante participante,
        string nuevoEstado,
        string? motivo,
        int currentUserId,
        string currentUserName,
        bool isAdmin)
    {
        var anterior = participante.EstadoAsistencia;
        if (anterior == nuevoEstado) return;

        participante.EstadoAsistencia = nuevoEstado;
        participante.FechaAsistencia = DateTime.UtcNow;
        participante.AsistenciaRegistradaPor = currentUserName;

        var nombrePart = participante.Usuario?.Nombre ?? participante.NombreExcel ?? $"Participante #{participante.Id}";

        // Regla obligatoria para NO_ASISTIO:
        // Si es usuario Omega y NO tiene pagos confirmados, resolver/cancelar su deuda en Deudas sin mover dinero.
        // Si ya había pagado, conservar íntegramente su historial de pago real sin revertirlo automáticamente.
        if (nuevoEstado == "NO_ASISTIO" && participante.UsuarioId != null && participante.AsignacionActividadDeudaId != null)
        {
            var asig = await _context.AsignacionesActividadDeuda
                .Include(a => a.HistorialPagos)
                .FirstOrDefaultAsync(a => a.Id == participante.AsignacionActividadDeudaId.Value);

            if (asig != null)
            {
                bool tienePagosReales = (asig.HistorialPagos ?? Enumerable.Empty<HistorialPagoDeuda>())
                    .Any(h => h.Estado == "CONFIRMADO");

                if (!tienePagosReales && asig.Estado != "NO_ASISTIO")
                {
                    await _deudasService.CambiarEstadoAsync(
                        asig.Id,
                        new CambiarEstadoAsignacionRequest("NO_ASISTIO", motivo ?? $"Marcado como No asistió en seguimiento '{seg.Nombre}'"),
                        currentUserId,
                        currentUserName,
                        isAdmin);
                }
            }
        }
        else if (nuevoEstado != "NO_ASISTIO" && anterior == "NO_ASISTIO" && participante.UsuarioId != null && participante.AsignacionActividadDeudaId != null)
        {
            var asig = await _context.AsignacionesActividadDeuda
                .FirstOrDefaultAsync(a => a.Id == participante.AsignacionActividadDeudaId.Value);
            if (asig != null && asig.Estado == "NO_ASISTIO")
            {
                await _deudasService.CambiarEstadoAsync(
                    asig.Id,
                    new CambiarEstadoAsignacionRequest("PENDIENTE", motivo ?? $"Reactivado desde seguimiento '{seg.Nombre}'"),
                    currentUserId,
                    currentUserName,
                    isAdmin);
            }
        }

        _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
        {
            SeguimientoRetiroId = seg.Id,
            ParticipanteId = participante.Id,
            TipoEvento = "ASISTENCIA",
            Descripcion = $"Asistencia de '{nombrePart}' cambiada de {anterior} a {nuevoEstado}.",
            UsuarioNombre = currentUserName,
            FechaEvento = DateTime.UtcNow
        });
    }

    public async Task<SeguimientoDetalleDto> CambiarAsistenciaAsync(
        int seguimientoId,
        int participanteId,
        CambiarAsistenciaRequest request,
        int currentUserId,
        string currentUserName,
        bool isAdmin)
    {
        var estado = (request.EstadoAsistencia ?? string.Empty).Trim().ToUpperInvariant();
        if (estado != "PENDIENTE" && estado != "ASISTIO" && estado != "NO_ASISTIO")
            throw new InvalidOperationException("El estado de asistencia debe ser PENDIENTE, ASISTIO o NO_ASISTIO.");

        var seg = await _context.SeguimientosRetiro
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento está cerrado.");

        var participante = seg.Participantes.FirstOrDefault(p => p.Id == participanteId)
            ?? throw new KeyNotFoundException("Participante no encontrado.");

        await ActualizarAsistenciaInternoAsync(seg, participante, estado, request.Motivo, currentUserId, currentUserName, isAdmin);
        await _context.SaveChangesAsync();

        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    public async Task<SeguimientoDetalleDto> CambiarAsistenciaLoteAsync(
        int seguimientoId,
        CambiarAsistenciaLoteRequest request,
        int currentUserId,
        string currentUserName,
        bool isAdmin)
    {
        var seg = await _context.SeguimientosRetiro
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento está cerrado.");

        foreach (var item in request.Cambios)
        {
            var estado = (item.EstadoAsistencia ?? string.Empty).Trim().ToUpperInvariant();
            if (estado != "PENDIENTE" && estado != "ASISTIO" && estado != "NO_ASISTIO")
                throw new InvalidOperationException($"Estado de asistencia inválido: '{item.EstadoAsistencia}'.");

            var part = seg.Participantes.FirstOrDefault(p => p.Id == item.ParticipanteId);
            if (part != null)
            {
                await ActualizarAsistenciaInternoAsync(seg, part, estado, request.Motivo, currentUserId, currentUserName, isAdmin);
            }
        }

        await _context.SaveChangesAsync();
        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    public async Task<SeguimientoDetalleDto> CerrarSeguimientoAsync(int seguimientoId, string currentUserName)
    {
        var seg = await LoadSeguimientoCompletoAsync(seguimientoId);
        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento ya se encuentra cerrado.");

        var detalle = BuildDetalleDto(seg);
        if (detalle.Resumen.AsistenciasPendientes > 0)
            throw new InvalidOperationException($"No se puede cerrar el seguimiento porque aún hay {detalle.Resumen.AsistenciasPendientes} participante(s) con asistencia pendiente.");

        if (detalle.Resumen.TotalPendientePago > 0)
            throw new InvalidOperationException($"No se puede cerrar el seguimiento porque aún existe un saldo pendiente de pago por ${detalle.Resumen.TotalPendientePago:N2}.");

        seg.Estado = "CERRADO";
        seg.CerradoPor = currentUserName;
        seg.FechaCierre = DateTime.UtcNow;

        seg.Historial.Add(new SeguimientoRetiroHistorial
        {
            TipoEvento = "CIERRE",
            Descripcion = $"Seguimiento '{seg.Nombre}' cerrado. Total participantes: {detalle.Resumen.TotalParticipantes}, recaudado: ${detalle.Resumen.TotalPagosRegistrados:N2}.",
            UsuarioNombre = currentUserName,
            FechaEvento = DateTime.UtcNow
        });

        _context.Auditoria.Add(new Auditoria
        {
            UsuarioNombre = currentUserName,
            Accion = "CERRAR_SEGUIMIENTO_RETIRO",
            Entidad = "SeguimientoRetiro",
            EntidadId = seg.Id.ToString(),
            FechaHora = DateTime.UtcNow,
            Descripcion = $"Cerró seguimiento '{seg.Nombre}'."
        });

        await _context.SaveChangesAsync();
        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    public async Task<SeguimientoDetalleDto> ReabrirSeguimientoAsync(int seguimientoId, string currentUserName)
    {
        var seg = await _context.SeguimientosRetiro
            .Include(s => s.Historial)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        if (seg.Estado == "ABIERTO")
            return await GetSeguimientoDetalleAsync(seguimientoId);

        seg.Estado = "ABIERTO";
        seg.Historial.Add(new SeguimientoRetiroHistorial
        {
            TipoEvento = "REAPERTURA",
            Descripcion = $"Seguimiento '{seg.Nombre}' reabierto.",
            UsuarioNombre = currentUserName,
            FechaEvento = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();
        return await GetSeguimientoDetalleAsync(seguimientoId);
    }
}
