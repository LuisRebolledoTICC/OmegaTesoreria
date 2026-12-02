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
    Task<SeguimientoDetalleDto> DesvincularParticipanteOmegaAsync(int seguimientoId, int participanteId, string currentUserName);
    Task<SeguimientoDetalleDto> RegistrarPagoAsync(int seguimientoId, int participanteId, RegistrarPagoSeguimientoRequest request, int currentUserId, string currentUserName, bool isAdmin);
    Task<SeguimientoDetalleDto> CambiarAsistenciaAsync(int seguimientoId, int participanteId, CambiarAsistenciaRequest request, int currentUserId, string currentUserName, bool isAdmin);
    Task<SeguimientoDetalleDto> CambiarAsistenciaLoteAsync(int seguimientoId, CambiarAsistenciaLoteRequest request, int currentUserId, string currentUserName, bool isAdmin);
    Task<SeguimientoDetalleDto> CerrarSeguimientoAsync(int seguimientoId, string currentUserName);
    Task<SeguimientoDetalleDto> ReabrirSeguimientoAsync(int seguimientoId, string currentUserName);
    Task<SeguimientoDetalleDto> CorregirNombreParticipanteAsync(int seguimientoId, int participanteId, CorregirNombreParticipanteRequest request, string currentUserName);
    Task<List<UsuarioOmegaDisponibleDto>> GetUsuariosOmegaDisponiblesAsync(int seguimientoId);
    Task<SeguimientoDetalleDto> AgregarParticipanteManualAsync(int seguimientoId, AgregarParticipanteManualRequest request, string currentUserName);
    Task EliminarSeguimientoAsync(int seguimientoId, string currentUserName);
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

    internal static bool EsMarcaTemporalOEncabezado(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var trimmed = texto.Trim();
        var norm = NormalizarNombre(trimmed);

        if (norm is "marca temporal" or "timestamp" or "nombre(s)" or "apellido paterno" or "apellido materno" or "nombre completo")
            return true;

        if (Regex.IsMatch(trimmed, @"^\d{1,4}[/-]\d{1,2}[/-]\d{1,4}(\s+\d{1,2}:\d{2}(:\d{2})?.*)?$"))
            return true;

        return false;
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
                p.Usuario?.UserName,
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
                matchNombre,
                !esOmega && EsMarcaTemporalOEncabezado(p.NombreExcel)
            ));
        }

        participanteDtos = participanteDtos
            .OrderBy(p => p.NombreCompleto, StringComparer.Create(CultureInfo.GetCultureInfo("es-MX"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace))
            .ThenBy(p => p.Id)
            .ToList();

        var pagosConfirmadosSeg = seg.Pagos.Where(pg => pg.Estado == "CONFIRMADO").ToList();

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
            pagosConfirmadosSeg.Count,
            pagosConfirmadosSeg.Sum(pg => pg.Importe),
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
            .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
            ?? throw new KeyNotFoundException("Seguimiento de retiro no encontrado.");
    }

    public async Task<List<SeguimientoResumenDto>> GetSeguimientosAsync()
    {
        var list = await _context.SeguimientosRetiro
            .AsNoTracking()
            .Where(s => !s.Eliminado)
            .Include(s => s.ActividadDeuda)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.AsignacionActividadDeuda!)
                    .ThenInclude(a => a.HistorialPagos)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.AsignacionActividadDeuda!)
                    .ThenInclude(a => a.Ajustes)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Pagos)
            .Include(s => s.Pagos)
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
    /// Extrae ÚNICAMENTE el nombre completo concatenando las columnas D (Nombre(s)), E (Apellido Paterno)
    /// y F (Apellido Materno) desde la fila 2 en adelante.
    /// Ignora por completo la fila 1 (encabezados), la columna A (Marca temporal) y cualquier otra columna.
    /// </summary>
    internal static List<string> ExtraerSoloNombresDeExcel(Stream excelStream)
    {
        using var workbook = new XLWorkbook(excelStream);
        var ws = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidOperationException("El archivo de Excel no contiene ninguna hoja.");

        var rangeUsed = ws.RangeUsed();
        if (rangeUsed == null)
            throw new InvalidOperationException("El archivo de Excel está vacío. Debe contener las columnas D (Nombre(s)), E (Apellido Paterno) y F (Apellido Materno) en la fila 1.");

        int lastRow = rangeUsed.LastRow().RowNumber();
        int lastCol = rangeUsed.LastColumn().ColumnNumber();

        if (lastCol < 6)
            throw new InvalidOperationException("El archivo no tiene la estructura esperada. Debe contener al menos hasta la columna F con: Columna D 'Nombre(s)', Columna E 'Apellido Paterno' y Columna F 'Apellido Materno'.");

        // Validar encabezados en la fila 1 (priorizando columnas D=4, E=5, F=6; nunca usar columna A / Marca temporal)
        int colNombre = 4;
        int colPaterno = 5;
        int colMaterno = 6;

        var hD = NormalizarNombre(ws.Cell(1, 4).GetString());
        var hE = NormalizarNombre(ws.Cell(1, 5).GetString());
        var hF = NormalizarNombre(ws.Cell(1, 6).GetString());

        bool defValid = hD.Contains("nombre") && !hD.Contains("marca") &&
                        hE.Contains("paterno") &&
                        hF.Contains("materno");

        if (!defValid)
        {
            // Buscar por encabezado exacto en columnas >= 2 (nunca columna A / Marca temporal)
            colNombre = -1;
            colPaterno = -1;
            colMaterno = -1;
            for (int c = 2; c <= lastCol; c++)
            {
                var h = NormalizarNombre(ws.Cell(1, c).GetString());
                if (h == "marca temporal" || h == "timestamp") continue;
                if (colNombre == -1 && (h == "nombre(s)" || h == "nombres" || h == "nombre")) colNombre = c;
                else if (colPaterno == -1 && (h == "apellido paterno" || h == "paterno")) colPaterno = c;
                else if (colMaterno == -1 && (h == "apellido materno" || h == "materno")) colMaterno = c;
            }

            if (colNombre == -1 || colPaterno == -1 || colMaterno == -1)
            {
                throw new InvalidOperationException(
                    "El archivo no tiene la estructura esperada en la fila 1. " +
                    "Se requieren las columnas: Columna D 'Nombre(s)', Columna E 'Apellido Paterno' y Columna F 'Apellido Materno'. " +
                    "La sincronización fue cancelada sin importar datos.");
            }
        }

        if (lastRow < 2)
            return new List<string>();

        var nombres = new List<string>();
        var vistosNorm = new HashSet<string>();

        // Lectura obligatoria desde la fila 2 en adelante (la fila 1 nunca se importa)
        for (int r = 2; r <= lastRow; r++)
        {
            var partNombre = Regex.Replace((ws.Cell(r, colNombre).GetString() ?? string.Empty).Trim(), @"\s+", " ");
            var partPaterno = Regex.Replace((ws.Cell(r, colPaterno).GetString() ?? string.Empty).Trim(), @"\s+", " ");
            var partMaterno = Regex.Replace((ws.Cell(r, colMaterno).GetString() ?? string.Empty).Trim(), @"\s+", " ");

            var fullName = string.Join(" ", new[] { partNombre, partPaterno, partMaterno }.Where(s => !string.IsNullOrEmpty(s)));
            if (string.IsNullOrWhiteSpace(fullName)) continue;

            // Protección adicional para nunca importar un valor de marca temporal
            if (EsMarcaTemporalOEncabezado(fullName)) continue;

            var norm = NormalizarNombre(fullName);
            if (string.IsNullOrWhiteSpace(norm)) continue;
            if (vistosNorm.Add(norm))
                nombres.Add(fullName);
        }

        return nombres;
    }

    public async Task<SincronizarSeguimientoResultDto> SincronizarExcelAsync(int seguimientoId, Stream? archivoStream, string currentUserName)
    {
        var seg = await _context.SeguimientosRetiro
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Pagos)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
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

        // Limpiar de forma segura filas que correspondan exactamente a encabezados importados por error previo (sin pagos ni asistencia)
        var encabezadosErroneos = seg.Participantes
            .Where(p => p.UsuarioId == null &&
                        p.Pagos.Count == 0 &&
                        p.EstadoAsistencia == "PENDIENTE" &&
                        NormalizarNombre(p.NombreExcel) is "marca temporal" or "timestamp" or "nombre(s)" or "apellido paterno" or "apellido materno" or "nombre completo")
            .ToList();
        foreach (var enc in encabezadosErroneos)
        {
            seg.Participantes.Remove(enc);
            _context.SeguimientoParticipantes.Remove(enc);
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
                .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
                ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

            if (seg.Estado == "CERRADO")
                throw new InvalidOperationException("El seguimiento está cerrado.");

            var origen = seg.Participantes.FirstOrDefault(p => p.Id == request.ParticipanteExternoId)
                ?? throw new KeyNotFoundException("Participante origen no encontrado en este seguimiento.");
            var omega = seg.Participantes.FirstOrDefault(p => p.Id == request.ParticipanteOmegaId)
                ?? throw new KeyNotFoundException("Usuario Omega no encontrado en este seguimiento.");

            if (omega.UsuarioId == null)
                throw new InvalidOperationException("El registro destino debe ser un usuario Omega.");
            if (omega.Origen == "OMEGA_VINCULADO" && !string.IsNullOrWhiteSpace(omega.NombreExcel))
                throw new InvalidOperationException($"El usuario Omega '{omega.Usuario?.Nombre}' ya está relacionado con '{omega.NombreExcel}'.");

            var nombreExcel = origen.NombreExcel;
            var nombreNorm = origen.NombreNormalizado;

            if (origen.UsuarioId != null)
            {
                if (origen.Origen != "OMEGA_VINCULADO" || string.IsNullOrWhiteSpace(nombreExcel))
                    throw new InvalidOperationException("El participante origen no tiene un registro de Excel vinculado para reasignar.");

                // Reasignar únicamente la relación del Excel al nuevo usuario Omega sin tocar pagos, deudas ni asistencias
                origen.Origen = "OMEGA";
                origen.NombreExcel = null;
                origen.NombreNormalizado = NormalizarNombre(origen.Usuario?.Nombre);
                origen.FechaVinculacion = null;
                origen.VinculadoPor = null;

                omega.NombreExcel = nombreExcel;
                if (!string.IsNullOrWhiteSpace(nombreNorm))
                    omega.NombreNormalizado = nombreNorm;
                omega.Origen = "OMEGA_VINCULADO";
                omega.FechaVinculacion = DateTime.UtcNow;
                omega.VinculadoPor = currentUserName;
            }
            else
            {
                // Unificar externo en una sola persona conservando relación con Excel y cuenta Omega
                omega.NombreExcel = nombreExcel;
                if (!string.IsNullOrWhiteSpace(nombreNorm))
                    omega.NombreNormalizado = nombreNorm;
                omega.Origen = "OMEGA_VINCULADO";
                omega.FechaVinculacion = DateTime.UtcNow;
                omega.VinculadoPor = currentUserName;

                if (omega.EstadoAsistencia == "PENDIENTE" && origen.EstadoAsistencia != "PENDIENTE")
                {
                    omega.EstadoAsistencia = origen.EstadoAsistencia;
                    omega.FechaAsistencia = origen.FechaAsistencia;
                    omega.AsistenciaRegistradaPor = origen.AsistenciaRegistradaPor;
                }

                // Reasignar historial de pagos del registro externo al unificado sin duplicar entradas a caja
                var pagosExterno = await _context.SeguimientoRetiroPagos
                    .Where(pg => pg.ParticipanteId == origen.Id)
                    .ToListAsync();
                foreach (var pg in pagosExterno)
                {
                    pg.ParticipanteId = omega.Id;
                }

                _context.SeguimientoParticipantes.Remove(origen);
            }

            var nombreOmega = omega.Usuario?.Nombre ?? $"Usuario #{omega.UsuarioId}";
            _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
            {
                SeguimientoRetiroId = seg.Id,
                ParticipanteId = omega.Id,
                TipoEvento = "VINCULACION_OMEGA",
                Descripcion = $"Se relacionó el registro de Excel '{nombreExcel}' con el usuario Omega '{nombreOmega}'.",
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
                Descripcion = $"En seguimiento '{seg.Nombre}', vinculó '{nombreExcel}' con usuario Omega '{nombreOmega}'."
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

    public async Task<SeguimientoDetalleDto> DesvincularParticipanteOmegaAsync(
        int seguimientoId,
        int participanteId,
        string currentUserName)
    {
        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var seg = await _context.SeguimientosRetiro
                .Include(s => s.Participantes)
                    .ThenInclude(p => p.Usuario)
                .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
                ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

            if (seg.Estado == "CERRADO")
                throw new InvalidOperationException("El seguimiento está cerrado.");

            var participante = seg.Participantes.FirstOrDefault(p => p.Id == participanteId)
                ?? throw new KeyNotFoundException("Participante no encontrado en este seguimiento.");

            if (participante.UsuarioId == null || participante.Origen != "OMEGA_VINCULADO" || string.IsNullOrWhiteSpace(participante.NombreExcel))
                throw new InvalidOperationException("Este participante no tiene una relación manual con Excel para quitar.");

            var nombreExcel = participante.NombreExcel;
            var nombreOmega = participante.Usuario?.Nombre ?? $"Usuario #{participante.UsuarioId}";

            // Restaurar el registro de Excel como externo sin alterar pagos, deudas, asistencias ni movimientos
            seg.Participantes.Add(new SeguimientoParticipante
            {
                SeguimientoRetiroId = seg.Id,
                NombreExcel = nombreExcel,
                NombreNormalizado = NormalizarNombre(nombreExcel),
                Origen = "EXCEL_EXTERNO",
                EstadoAsistencia = "PENDIENTE",
                FechaRegistro = DateTime.UtcNow
            });

            participante.Origen = "OMEGA";
            participante.NombreExcel = null;
            participante.NombreNormalizado = NormalizarNombre(participante.Usuario?.Nombre);
            participante.FechaVinculacion = null;
            participante.VinculadoPor = null;

            _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
            {
                SeguimientoRetiroId = seg.Id,
                ParticipanteId = participante.Id,
                TipoEvento = "DESVINCULACION_OMEGA",
                Descripcion = $"Se quitó la relación entre '{nombreExcel}' y el usuario Omega '{nombreOmega}' sin alterar pagos ni asistencias.",
                UsuarioNombre = currentUserName,
                FechaEvento = DateTime.UtcNow
            });

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioNombre = currentUserName,
                Accion = "DESVINCULAR_PARTICIPANTE_OMEGA",
                Entidad = "SeguimientoParticipante",
                EntidadId = participante.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"En seguimiento '{seg.Nombre}', desvinculó '{nombreExcel}' de '{nombreOmega}'."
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

    public async Task<SeguimientoDetalleDto> CorregirNombreParticipanteAsync(
        int seguimientoId,
        int participanteId,
        CorregirNombreParticipanteRequest request,
        string currentUserName)
    {
        if (string.IsNullOrWhiteSpace(request.NombreCompleto))
            throw new InvalidOperationException("El nombre completo es obligatorio.");

        var nombreLimpio = Regex.Replace(request.NombreCompleto.Trim(), @"\s+", " ");
        if (EsMarcaTemporalOEncabezado(nombreLimpio))
            throw new InvalidOperationException("El nombre ingresado parece una marca temporal o encabezado. Ingresa el nombre completo real del participante.");

        var seg = await _context.SeguimientosRetiro
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento está cerrado.");

        var participante = seg.Participantes.FirstOrDefault(p => p.Id == participanteId)
            ?? throw new KeyNotFoundException("Participante no encontrado en este seguimiento.");

        var normNuevo = NormalizarNombre(nombreLimpio);
        bool duplicado = seg.Participantes.Any(p =>
            p.Id != participanteId &&
            (NormalizarNombre(p.NombreExcel) == normNuevo ||
             (p.Usuario != null && NormalizarNombre(p.Usuario.Nombre) == normNuevo)));

        if (duplicado)
            throw new InvalidOperationException($"Ya existe un participante llamado '{nombreLimpio}' en este seguimiento. Si corresponde a un usuario Omega, usa la opción 'Relacionar'.");

        var nombreAnterior = participante.NombreExcel ?? participante.Usuario?.Nombre ?? $"#{participante.Id}";
        participante.NombreExcel = nombreLimpio;
        participante.NombreNormalizado = normNuevo;

        _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
        {
            SeguimientoRetiroId = seg.Id,
            ParticipanteId = participante.Id,
            TipoEvento = "CORRECCION_NOMBRE",
            Descripcion = $"Se corrigió el nombre de '{nombreAnterior}' a '{nombreLimpio}' conservando pagos y asistencias.",
            UsuarioNombre = currentUserName,
            FechaEvento = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();
        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    public async Task<List<UsuarioOmegaDisponibleDto>> GetUsuariosOmegaDisponiblesAsync(int seguimientoId)
    {
        var seg = await _context.SeguimientosRetiro
            .AsNoTracking()
            .Include(s => s.Participantes)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        var idsEnSeguimiento = seg.Participantes
            .Where(p => p.UsuarioId != null)
            .Select(p => p.UsuarioId!.Value)
            .ToHashSet();

        var usuarios = await _context.Users
            .AsNoTracking()
            .Where(u => u.Activo)
            .ToListAsync();

        var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("es-MX"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
        return usuarios
            .OrderBy(u => u.Nombre, comparer)
            .ThenBy(u => u.UserName, comparer)
            .Select(u => new UsuarioOmegaDisponibleDto(
                u.Id,
                u.Nombre,
                u.UserName,
                u.Rol,
                idsEnSeguimiento.Contains(u.Id)
            ))
            .ToList();
    }

    public async Task<SeguimientoDetalleDto> AgregarParticipanteManualAsync(
        int seguimientoId,
        AgregarParticipanteManualRequest request,
        string currentUserName)
    {
        var tipo = (request.Tipo ?? string.Empty).Trim().ToUpperInvariant();
        if (tipo != "OMEGA" && tipo != "EXTERNO")
            throw new InvalidOperationException("El tipo de participante debe ser OMEGA o EXTERNO.");

        var seg = await _context.SeguimientosRetiro
            .Include(s => s.ActividadDeuda)
            .Include(s => s.Participantes)
                .ThenInclude(p => p.Usuario)
            .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
            ?? throw new KeyNotFoundException("Seguimiento no encontrado.");

        if (seg.Estado == "CERRADO")
            throw new InvalidOperationException("El seguimiento está cerrado y no admite nuevos participantes.");

        if (tipo == "OMEGA")
        {
            if (!request.UsuarioId.HasValue || request.UsuarioId.Value <= 0)
                throw new InvalidOperationException("Debes seleccionar un usuario Omega.");

            if (seg.Participantes.Any(p => p.UsuarioId == request.UsuarioId.Value))
                throw new InvalidOperationException("Este usuario Omega ya se encuentra registrado en este seguimiento.");

            var usuario = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == request.UsuarioId.Value && u.Activo)
                ?? throw new KeyNotFoundException("El usuario Omega seleccionado no existe o está inactivo.");

            // Usar asignación existente en Deudas (sin crear segunda deuda)
            var asignacion = await _context.AsignacionesActividadDeuda
                .FirstOrDefaultAsync(a => a.ActividadDeudaId == seg.ActividadDeudaId && a.UsuarioId == usuario.Id);

            if (asignacion == null)
            {
                await _deudasService.AsignarUsuariosFaltantesAsync(seg.ActividadDeudaId, currentUserName);
                asignacion = await _context.AsignacionesActividadDeuda
                    .FirstOrDefaultAsync(a => a.ActividadDeudaId == seg.ActividadDeudaId && a.UsuarioId == usuario.Id);

                if (asignacion == null)
                {
                    asignacion = new AsignacionActividadDeuda
                    {
                        ActividadDeudaId = seg.ActividadDeudaId,
                        UsuarioId = usuario.Id,
                        Estado = "PENDIENTE",
                        FechaAsignacion = DateTime.UtcNow,
                        UltimaActualizacion = DateTime.UtcNow,
                        ActualizadoPor = currentUserName
                    };
                    _context.AsignacionesActividadDeuda.Add(asignacion);
                    await _context.SaveChangesAsync();
                }
            }

            var nuevo = new SeguimientoParticipante
            {
                SeguimientoRetiroId = seg.Id,
                UsuarioId = usuario.Id,
                AsignacionActividadDeudaId = asignacion.Id,
                NombreNormalizado = NormalizarNombre(usuario.Nombre),
                Origen = "OMEGA",
                EstadoAsistencia = asignacion.Estado == "NO_ASISTIO" ? "NO_ASISTIO" : "PENDIENTE",
                FechaRegistro = DateTime.UtcNow
            };
            _context.SeguimientoParticipantes.Add(nuevo);

            _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
            {
                SeguimientoRetiroId = seg.Id,
                TipoEvento = "ALTA_MANUAL",
                Descripcion = $"Se agregó manualmente al usuario Omega '{usuario.Nombre}' al seguimiento.",
                UsuarioNombre = currentUserName,
                FechaEvento = DateTime.UtcNow
            });

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioNombre = currentUserName,
                Accion = "AGREGAR_PARTICIPANTE_SEGUIMIENTO",
                Entidad = "SeguimientoParticipante",
                EntidadId = seg.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Agregó manualmente usuario Omega '{usuario.Nombre}' al seguimiento '{seg.Nombre}'."
            });

            await _context.SaveChangesAsync();
            return await GetSeguimientoDetalleAsync(seguimientoId);
        }

        // EXTERNO: solo dentro del seguimiento, sin crear deuda en Deudas
        if (string.IsNullOrWhiteSpace(request.NombreCompleto))
            throw new InvalidOperationException("El nombre completo del participante es obligatorio.");

        var nombreLimpio = Regex.Replace(request.NombreCompleto.Trim(), @"\s+", " ");
        if (EsMarcaTemporalOEncabezado(nombreLimpio))
            throw new InvalidOperationException("Ingresa un nombre completo válido.");

        var norm = NormalizarNombre(nombreLimpio);
        bool yaExiste = seg.Participantes.Any(p =>
            NormalizarNombre(p.NombreExcel) == norm ||
            (p.Usuario != null && NormalizarNombre(p.Usuario.Nombre) == norm));

        if (yaExiste)
            throw new InvalidOperationException($"Ya existe un participante llamado '{nombreLimpio}' en este seguimiento.");

        var externo = new SeguimientoParticipante
        {
            SeguimientoRetiroId = seg.Id,
            NombreExcel = nombreLimpio,
            NombreNormalizado = norm,
            Origen = "EXCEL_EXTERNO",
            EstadoAsistencia = "PENDIENTE",
            FechaRegistro = DateTime.UtcNow
        };
        _context.SeguimientoParticipantes.Add(externo);

        _context.SeguimientoRetiroHistorial.Add(new SeguimientoRetiroHistorial
        {
            SeguimientoRetiroId = seg.Id,
            TipoEvento = "ALTA_MANUAL",
            Descripcion = $"Se agregó manualmente al participante externo '{nombreLimpio}'.",
            UsuarioNombre = currentUserName,
            FechaEvento = DateTime.UtcNow
        });

        _context.Auditoria.Add(new Auditoria
        {
            UsuarioNombre = currentUserName,
            Accion = "AGREGAR_PARTICIPANTE_SEGUIMIENTO",
            Entidad = "SeguimientoParticipante",
            EntidadId = seg.Id.ToString(),
            FechaHora = DateTime.UtcNow,
            Descripcion = $"Agregó manualmente participante externo '{nombreLimpio}' al seguimiento '{seg.Nombre}'."
        });

        await _context.SaveChangesAsync();
        return await GetSeguimientoDetalleAsync(seguimientoId);
    }

    public async Task EliminarSeguimientoAsync(int seguimientoId, string currentUserName)
    {
        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var seg = await _context.SeguimientosRetiro
                .Include(s => s.Pagos)
                .Include(s => s.Participantes)
                .Include(s => s.Historial)
                .FirstOrDefaultAsync(s => s.Id == seguimientoId && !s.Eliminado)
                ?? throw new KeyNotFoundException("Seguimiento de retiro no encontrado.");

            var pagosConfirmados = seg.Pagos.Where(pg => pg.Estado == "CONFIRMADO").ToList();
            int cantidadPagosRevertidos = 0;
            decimal montoTotalRevertido = 0m;

            foreach (var pg in pagosConfirmados)
            {
                if (pg.EsExterno || pg.HistorialPagoDeudaId == null)
                {
                    // Pago externo: revertir saldo de caja y eliminar entrada de caja generada por este seguimiento
                    var caja = await _context.Cajas.FirstOrDefaultAsync(c => c.Id == pg.CajaId);
                    if (caja != null)
                    {
                        caja.SaldoActual -= pg.Importe;
                    }

                    var op = await _context.Operaciones.FirstOrDefaultAsync(o => o.Id == pg.OperacionTesoreriaId);
                    if (op != null && op.Estado == "CONFIRMADA" && op.CajaDestinoId == pg.CajaId)
                    {
                        _context.Operaciones.Remove(op);
                    }

                    cantidadPagosRevertidos++;
                    montoTotalRevertido += pg.Importe;
                }
                else
                {
                    // Pago Omega aplicado desde este retiro: eliminar ese abono de Deudas, ajustar caja y restaurar saldo pendiente
                    var abono = await _context.HistorialPagosDeuda
                        .Include(h => h.Asignacion!)
                            .ThenInclude(a => a.ActividadDeuda)
                        .Include(h => h.Asignacion!)
                            .ThenInclude(a => a.HistorialPagos)
                        .Include(h => h.Asignacion!)
                            .ThenInclude(a => a.Ajustes)
                        .FirstOrDefaultAsync(h => h.Id == pg.HistorialPagoDeudaId.Value);

                    if (abono != null && abono.Estado == "CONFIRMADO")
                    {
                        var caja = await _context.Cajas.FirstOrDefaultAsync(c => c.Id == abono.CajaId);
                        if (caja != null)
                        {
                            caja.SaldoActual -= abono.Importe;
                        }

                        var op = await _context.Operaciones.FirstOrDefaultAsync(o => o.Id == abono.OperacionTesoreriaId);
                        if (op != null && op.Estado == "CONFIRMADA" && op.CajaDestinoId == abono.CajaId)
                        {
                            _context.Operaciones.Remove(op);
                        }

                        var asig = abono.Asignacion;
                        _context.HistorialPagosDeuda.Remove(abono);

                        if (asig != null)
                        {
                            decimal importeOriginal = asig.ActividadDeuda?.Importe ?? 0m;
                            var abonosRestantes = (asig.HistorialPagos ?? Enumerable.Empty<HistorialPagoDeuda>())
                                .Where(h => h.Id != abono.Id && h.Estado == "CONFIRMADO")
                                .OrderByDescending(h => h.FechaPago)
                                .ThenByDescending(h => h.Id)
                                .ToList();

                            decimal totalAbonadoRestante = abonosRestantes.Sum(h => h.Importe);
                            decimal totalAjustes = (asig.Ajustes ?? Enumerable.Empty<AjusteDeuda>())
                                .Where(a => a.Estado == "CONFIRMADO")
                                .Sum(a => a.Importe);

                            if (asig.Estado != "NO_ASISTIO")
                            {
                                bool liquidado = importeOriginal > 0 && (totalAbonadoRestante + totalAjustes) >= importeOriginal;
                                asig.Estado = liquidado ? "PAGADO" : "PENDIENTE";
                            }

                            var ultimoRestante = abonosRestantes.FirstOrDefault();
                            asig.FormaPago = ultimoRestante?.FormaPago;
                            asig.CajaId = ultimoRestante?.CajaId;
                            asig.OperacionTesoreriaId = ultimoRestante?.OperacionTesoreriaId;
                            asig.FechaPago = ultimoRestante?.FechaPago;
                            asig.RegistradoPagoPor = ultimoRestante?.RegistradoPor;
                            asig.UltimaActualizacion = DateTime.UtcNow;
                            asig.ActualizadoPor = currentUserName;
                        }

                        cantidadPagosRevertidos++;
                        montoTotalRevertido += abono.Importe;
                    }
                }
            }

            // Eliminar registros de pagos, participantes e historial propios de este seguimiento
            if (seg.Pagos.Count > 0)
                _context.SeguimientoRetiroPagos.RemoveRange(seg.Pagos);
            if (seg.Participantes.Count > 0)
                _context.SeguimientoParticipantes.RemoveRange(seg.Participantes);
            if (seg.Historial.Count > 0)
                _context.SeguimientoRetiroHistorial.RemoveRange(seg.Historial);

            // Marcar seguimiento como eliminado lógicamente (evita dobles reversiones y conserva auditoría)
            seg.Eliminado = true;
            seg.EliminadoPor = currentUserName;
            seg.FechaEliminacion = DateTime.UtcNow;

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioNombre = currentUserName,
                Accion = "ELIMINAR_SEGUIMIENTO_RETIRO",
                Entidad = "SeguimientoRetiro",
                EntidadId = seg.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Eliminó retiro '{seg.Nombre}' revirtiendo {cantidadPagosRevertidos} pago(s) por ${montoTotalRevertido:N2} MXN. La actividad de Deudas y los usuarios Omega permanecen intactos."
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}
