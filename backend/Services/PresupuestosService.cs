using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;

namespace OmegaTesoreria.Api.Services;

public sealed class EvidenciaContenidoResult : IDisposable
{
    private readonly IDisposable? _owner;
    public Stream Stream { get; }
    public string ContentType { get; }
    public string NombreArchivo { get; }

    public EvidenciaContenidoResult(Stream stream, string contentType, string nombreArchivo, IDisposable? owner = null)
    {
        Stream = stream;
        ContentType = contentType;
        NombreArchivo = nombreArchivo;
        _owner = owner;
    }

    public void Dispose() => _owner?.Dispose();
}

public interface IPresupuestosService
{
    Task<List<PresupuestoAreaResumenDto>> GetResumenAreasAsync(int userId, string userName, bool isAdmin);
    Task<PresupuestoAreaDetalleDto> GetDetalleAreaAsync(int areaId, int userId, string userName, bool isAdmin);
    Task<MovimientoPresupuestoDto> AsignarPresupuestoAsync(AsignarPresupuestoRequest request, int userId, string userName);
    Task<MovimientoPresupuestoDto> RegistrarEgresoAsync(RegistrarEgresoPresupuestoRequest request, int userId, string userName, bool isAdmin);
    Task<MovimientoPresupuestoDto> EditarEgresoAsync(int movimientoId, EditarEgresoPresupuestoRequest request, int userId, string userName, bool isAdmin);
    Task<MovimientoPresupuestoDto> CancelarEgresoAsync(int movimientoId, CancelarEgresoPresupuestoRequest request, int userId, string userName, bool isAdmin);
    Task<MovimientoPresupuestoDto> DevolverPresupuestoAsync(DevolverPresupuestoRequest request, int userId, string userName);
    Task<MovimientoPresupuestoDto> RegistrarAjusteAsync(AjustePresupuestoRequest request, int userId, string userName);

    // Evidencias en Cloudflare R2
    Task<PresupuestoEvidenciaDto> SubirEvidenciaAsync(int movimientoId, Stream archivoStream, string nombreArchivo, string contentType, long tamanoBytes, int userId, string userName, bool isAdmin);
    Task<EvidenciaContenidoResult> ObtenerEvidenciaContenidoAsync(int evidenciaId, int userId, string userName, bool isAdmin);
    Task EliminarEvidenciaAsync(int movimientoId, int evidenciaId, int userId, string userName, bool isAdmin);
    Task<EvidenciaMigracionEstadoDto> GetEstadoMigracionR2Async();
    Task<EvidenciaMigracionReporteDto> MigrarEvidenciasAR2Async(int batchSize = 25);
    Task<int> ReintentarEliminacionesPendientesR2Async();
}

public class PresupuestosService : IPresupuestosService
{
    private readonly AppDbContext _context;
    private readonly IAuthService _authService;
    private readonly IR2StorageService? _r2Storage;

    private const long MaxEvidenciaBytes = 5 * 1024 * 1024; // 5 MB
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif"
    };
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/jpg", "image/png", "image/webp", "image/heic", "image/heif"
    };

    public PresupuestosService(AppDbContext context, IAuthService authService, IR2StorageService? r2Storage = null)
    {
        _context = context;
        _authService = authService;
        _r2Storage = r2Storage;
    }

    private async Task<bool> CanViewAllAreasAsync(string userName, bool isAdmin)
    {
        if (isAdmin) return true;
        return await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos")
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar");
    }

    private async Task<bool> UserBelongsToAreaAsync(int areaId, int userId)
    {
        var isCoord = await _context.Areas.AnyAsync(a => a.Id == areaId && a.CoordinadorId == userId);
        if (isCoord) return true;
        return await _context.AreaIntegrantes.AnyAsync(ai => ai.AreaId == areaId && ai.UsuarioId == userId);
    }

    private async Task<PresupuestoArea> GetOrCreatePresupuestoAreaAsync(int areaId)
    {
        var p = await _context.PresupuestosArea.FirstOrDefaultAsync(x => x.AreaId == areaId);
        if (p != null) return p;

        p = new PresupuestoArea
        {
            AreaId = areaId,
            SaldoDisponible = 0.00m,
            TotalRecibido = 0.00m,
            TotalGastado = 0.00m,
            TotalDevuelto = 0.00m,
            TotalAjustes = 0.00m,
            FechaCreacion = DateTime.UtcNow,
            FechaActualizacion = DateTime.UtcNow
        };
        _context.PresupuestosArea.Add(p);
        await _context.SaveChangesAsync();
        return p;
    }

    private static MovimientoPresupuestoDto MapMovimientoDto(MovimientoPresupuesto m, string areaNombre, bool ocultarDetalleEntrega)
    {
        bool hideEntrega = ocultarDetalleEntrega && m.TipoMovimiento == "ENTREGA";
        return new MovimientoPresupuestoDto(
            m.Id,
            m.AreaId,
            areaNombre,
            m.TipoMovimiento,
            m.Estado,
            m.Importe,
            m.FechaMovimiento,
            hideEntrega ? "Entrega de presupuesto" : m.Concepto,
            hideEntrega ? null : m.Descripcion,
            hideEntrega ? null : m.CajaId,
            hideEntrega ? null : m.CajaNombre,
            hideEntrega ? null : m.OperacionTesoreriaId,
            hideEntrega ? 0 : m.UsuarioId,
            hideEntrega ? "" : m.UsuarioNombre,
            m.FechaRegistro,
            m.EditadoPor,
            m.FechaUltimaEdicion,
            m.CanceladoPor,
            m.FechaCancelacion,
            m.MotivoCancelacion,
            m.Evidencias
                .OrderBy(e => e.Id)
                .Select(e => new PresupuestoEvidenciaDto(e.Id, e.NombreArchivo, e.ContentType, e.TamanoBytes, e.Almacenamiento, e.FechaSubida))
                .ToList(),
            m.HistorialModificaciones
                .OrderByDescending(h => h.FechaCambio)
                .Select(h => new PresupuestoMovimientoHistorialDto(h.Id, h.Accion, h.UsuarioNombre, h.FechaCambio, h.ValoresAnterioresJson, h.ValoresNuevosJson, h.Detalle))
                .ToList()
        );
    }

    public async Task<List<PresupuestoAreaResumenDto>> GetResumenAreasAsync(int userId, string userName, bool isAdmin)
    {
        bool canViewAll = await CanViewAllAreasAsync(userName, isAdmin);

        var areasQuery = _context.Areas
            .Include(a => a.Coordinador)
            .Include(a => a.Integrantes)
            .Where(a => a.Activa);

        if (!canViewAll)
        {
            areasQuery = areasQuery.Where(a => a.CoordinadorId == userId || a.Integrantes.Any(i => i.UsuarioId == userId));
        }

        var areas = await areasQuery.OrderBy(a => a.Nombre).ToListAsync();
        var areaIds = areas.Select(a => a.Id).ToList();

        var presupuestos = await _context.PresupuestosArea
            .Where(p => areaIds.Contains(p.AreaId))
            .ToDictionaryAsync(p => p.AreaId);

        var counts = await _context.MovimientosPresupuesto
            .Where(m => areaIds.Contains(m.AreaId))
            .GroupBy(m => m.AreaId)
            .Select(g => new { AreaId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AreaId, x => x.Count);

        return areas.Select(a =>
        {
            presupuestos.TryGetValue(a.Id, out var p);
            counts.TryGetValue(a.Id, out var movCount);
            return new PresupuestoAreaResumenDto(
                a.Id,
                a.Nombre,
                a.Descripcion,
                a.Activa,
                a.CoordinadorId,
                a.Coordinador?.Nombre,
                p?.TotalRecibido ?? 0m,
                p?.TotalGastado ?? 0m,
                p?.TotalDevuelto ?? 0m,
                p?.TotalAjustes ?? 0m,
                p?.SaldoDisponible ?? 0m,
                p?.FechaActualizacion,
                movCount
            );
        }).ToList();
    }

    public async Task<PresupuestoAreaDetalleDto> GetDetalleAreaAsync(int areaId, int userId, string userName, bool isAdmin)
    {
        var area = await _context.Areas
            .Include(a => a.Coordinador)
            .FirstOrDefaultAsync(a => a.Id == areaId)
            ?? throw new KeyNotFoundException("Área no encontrada.");

        bool canViewAll = await CanViewAllAreasAsync(userName, isAdmin);
        if (!canViewAll)
        {
            if (!area.Activa)
                throw new UnauthorizedAccessException("El área no se encuentra activa.");
            bool belongs = await UserBelongsToAreaAsync(areaId, userId);
            if (!belongs)
                throw new UnauthorizedAccessException("No tienes acceso al presupuesto de otra área.");
        }

        var p = await _context.PresupuestosArea.FirstOrDefaultAsync(x => x.AreaId == areaId);

        bool canViewHistorial = isAdmin
            || await _authService.HasPermissionAsync(userName, "presupuestos_historial")
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar");

        var movimientos = new List<MovimientoPresupuesto>();
        if (canViewHistorial)
        {
            movimientos = await _context.MovimientosPresupuesto
                .Where(m => m.AreaId == areaId)
                .Include(m => m.Evidencias)
                .Include(m => m.HistorialModificaciones)
                .OrderByDescending(m => m.FechaMovimiento)
                .ThenByDescending(m => m.Id)
                .ToListAsync();
        }

        // En el historial del área, las entregas realizadas desde Tesorería muestran únicamente fecha e importe para usuarios no administradores
        bool ocultarDetalleEntrega = !isAdmin && !await _authService.HasPermissionAsync(userName, "presupuestos_administrar");

        var resumen = new PresupuestoAreaResumenDto(
            area.Id,
            area.Nombre,
            area.Descripcion,
            area.Activa,
            area.CoordinadorId,
            area.Coordinador?.Nombre,
            p?.TotalRecibido ?? 0m,
            p?.TotalGastado ?? 0m,
            p?.TotalDevuelto ?? 0m,
            p?.TotalAjustes ?? 0m,
            p?.SaldoDisponible ?? 0m,
            p?.FechaActualizacion,
            movimientos.Count
        );

        var movDtos = movimientos.Select(m => MapMovimientoDto(m, area.Nombre, ocultarDetalleEntrega)).ToList();
        return new PresupuestoAreaDetalleDto(resumen, movDtos);
    }

    public async Task<MovimientoPresupuestoDto> AsignarPresupuestoAsync(AsignarPresupuestoRequest request, int userId, string userName)
    {
        if (request.Importe <= 0)
            throw new InvalidOperationException("El importe a asignar debe ser mayor a cero.");

        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var caja = await _context.Cajas.FirstOrDefaultAsync(c => c.Id == request.CajaOrigenId)
                ?? throw new InvalidOperationException("Caja de origen no encontrada.");
            if (!caja.Activa)
                throw new InvalidOperationException("No se puede asignar presupuesto desde una caja inactiva.");
            if (caja.SaldoActual < request.Importe)
                throw new InvalidOperationException($"Saldo insuficiente en '{caja.Nombre}'. Disponible: ${caja.SaldoActual:N2} MXN.");

            var area = await _context.Areas.FirstOrDefaultAsync(a => a.Id == request.AreaDestinoId)
                ?? throw new InvalidOperationException("Área de destino no encontrada.");
            if (!area.Activa)
                throw new InvalidOperationException("No se puede asignar presupuesto a un área desactivada.");

            var fechaUtc = request.Fecha.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.Fecha, DateTimeKind.Utc)
                : request.Fecha.ToUniversalTime();

            // 1. Descontar de la caja
            caja.SaldoActual -= request.Importe;

            // 2. Registrar operación interna en Tesorería (tipo TRANSFERENCIA para no contabilizarse como gasto definitivo)
            var descOperacion = string.IsNullOrWhiteSpace(request.Descripcion)
                ? $"Transferencia interna de Tesorería al presupuesto del área '{area.Nombre}'."
                : request.Descripcion.Trim();

            var opTesoreria = new Operacion
            {
                TipoOperacion = "TRANSFERENCIA",
                CajaOrigenId = caja.Id,
                CajaDestinoId = null,
                FechaOperacion = fechaUtc,
                Importe = request.Importe,
                Concepto = $"Asignación de presupuesto a {area.Nombre}",
                Descripcion = descOperacion,
                Estado = "CONFIRMADA",
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaRegistro = DateTime.UtcNow,
                Observaciones = $"Transferencia interna hacia presupuesto del área '{area.Nombre}'"
            };
            _context.Operaciones.Add(opTesoreria);
            await _context.SaveChangesAsync();

            // 3. Actualizar saldo presupuestal del área
            var presupuesto = await GetOrCreatePresupuestoAreaAsync(area.Id);
            presupuesto.TotalRecibido += request.Importe;
            presupuesto.SaldoDisponible += request.Importe;
            presupuesto.FechaActualizacion = DateTime.UtcNow;

            // 4. Registrar movimiento en el presupuesto del área
            var mov = new MovimientoPresupuesto
            {
                PresupuestoAreaId = presupuesto.Id,
                AreaId = area.Id,
                TipoMovimiento = "ENTREGA",
                Estado = "VIGENTE",
                Importe = request.Importe,
                FechaMovimiento = fechaUtc,
                Concepto = $"Entrega de presupuesto desde {caja.Nombre}",
                Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim(),
                CajaId = caja.Id,
                CajaNombre = caja.Nombre,
                OperacionTesoreriaId = opTesoreria.Id,
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaRegistro = DateTime.UtcNow
            };
            _context.MovimientosPresupuesto.Add(mov);

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "ASIGNAR_PRESUPUESTO",
                Entidad = "PresupuestoArea",
                EntidadId = area.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Asignación de ${request.Importe:N2} MXN desde caja '{caja.Nombre}' al presupuesto del área '{area.Nombre}'"
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return MapMovimientoDto(mov, area.Nombre, ocultarDetalleEntrega: false);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<MovimientoPresupuestoDto> RegistrarEgresoAsync(RegistrarEgresoPresupuestoRequest request, int userId, string userName, bool isAdmin)
    {
        if (string.IsNullOrWhiteSpace(request.Concepto))
            throw new InvalidOperationException("El concepto del egreso es obligatorio.");
        if (request.Importe <= 0)
            throw new InvalidOperationException("El importe del egreso debe ser mayor a cero.");

        var area = await _context.Areas.FirstOrDefaultAsync(a => a.Id == request.AreaId)
            ?? throw new InvalidOperationException("Área no encontrada.");
        if (!area.Activa)
            throw new InvalidOperationException("No se pueden registrar egresos en un área desactivada.");

        bool canOperateAll = isAdmin
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
            || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos");

        if (!canOperateAll && !await UserBelongsToAreaAsync(request.AreaId, userId))
            throw new UnauthorizedAccessException("No tienes permiso para registrar egresos en esta área.");

        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var presupuesto = await GetOrCreatePresupuestoAreaAsync(area.Id);

            var fechaUtc = request.Fecha.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.Fecha, DateTimeKind.Utc)
                : request.Fecha.ToUniversalTime();

            presupuesto.TotalGastado += request.Importe;
            presupuesto.SaldoDisponible -= request.Importe;
            presupuesto.FechaActualizacion = DateTime.UtcNow;

            var mov = new MovimientoPresupuesto
            {
                PresupuestoAreaId = presupuesto.Id,
                AreaId = area.Id,
                TipoMovimiento = "EGRESO",
                Estado = "VIGENTE",
                Importe = request.Importe,
                FechaMovimiento = fechaUtc,
                Concepto = request.Concepto.Trim(),
                Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim(),
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaRegistro = DateTime.UtcNow
            };

            if (request.Evidencias != null && request.Evidencias.Count > 0)
            {
                throw new InvalidOperationException("El almacenamiento de imágenes en Base64 fue deshabilitado. Sube las fotografías mediante el endpoint de evidencias en R2.");
            }

            _context.MovimientosPresupuesto.Add(mov);
            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "EGRESO_PRESUPUESTO",
                Entidad = "MovimientoPresupuesto",
                EntidadId = area.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Egreso de ${request.Importe:N2} MXN en '{area.Nombre}': {mov.Concepto}"
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return MapMovimientoDto(mov, area.Nombre, ocultarDetalleEntrega: false);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<MovimientoPresupuestoDto> EditarEgresoAsync(int movimientoId, EditarEgresoPresupuestoRequest request, int userId, string userName, bool isAdmin)
    {
        if (string.IsNullOrWhiteSpace(request.Concepto))
            throw new InvalidOperationException("El concepto del egreso es obligatorio.");
        if (request.Importe <= 0)
            throw new InvalidOperationException("El importe del egreso debe ser mayor a cero.");

        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var mov = await _context.MovimientosPresupuesto
                .Include(m => m.Area)
                .Include(m => m.PresupuestoArea)
                .Include(m => m.Evidencias)
                .Include(m => m.HistorialModificaciones)
                .FirstOrDefaultAsync(m => m.Id == movimientoId)
                ?? throw new KeyNotFoundException("Movimiento no encontrado.");

            if (mov.TipoMovimiento != "EGRESO")
                throw new InvalidOperationException("Solo se pueden editar movimientos de tipo EGRESO.");
            if (mov.Estado == "CANCELADO")
                throw new InvalidOperationException("No se puede editar un egreso que ya fue cancelado.");

            bool canOperateAll = isAdmin
                || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
                || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos");

            if (!canOperateAll && !await UserBelongsToAreaAsync(mov.AreaId, userId))
                throw new UnauthorizedAccessException("No tienes permiso para editar egresos de esta área.");

            var presupuesto = mov.PresupuestoArea
                ?? throw new InvalidOperationException("Presupuesto del área no encontrado.");

            decimal diferencia = request.Importe - mov.Importe;

            var valoresAnteriores = JsonSerializer.Serialize(new
            {
                fecha = mov.FechaMovimiento,
                concepto = mov.Concepto,
                importe = mov.Importe,
                descripcion = mov.Descripcion,
                evidenciasCount = mov.Evidencias.Count
            });

            var fechaUtc = request.Fecha.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.Fecha, DateTimeKind.Utc)
                : request.Fecha.ToUniversalTime();

            // Recalcular saldo
            presupuesto.TotalGastado += diferencia;
            presupuesto.SaldoDisponible -= diferencia;
            presupuesto.FechaActualizacion = DateTime.UtcNow;

            mov.Concepto = request.Concepto.Trim();
            mov.Importe = request.Importe;
            mov.FechaMovimiento = fechaUtc;
            mov.Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim();
            mov.EditadoPor = userName;
            mov.FechaUltimaEdicion = DateTime.UtcNow;

            // Actualizar evidencias si se especificaron
            var r2KeysToDelete = new List<(int EvidenciaId, int MovId, string ObjectKey)>();
            if (request.ConservarEvidenciaIds != null)
            {
                var toRemove = mov.Evidencias.Where(e => !request.ConservarEvidenciaIds.Contains(e.Id)).ToList();
                foreach (var rem in toRemove)
                {
                    if (!string.IsNullOrWhiteSpace(rem.ObjectKey))
                        r2KeysToDelete.Add((rem.Id, mov.Id, rem.ObjectKey));
                    _context.PresupuestoEvidencias.Remove(rem);
                }
            }

            if (request.NuevasEvidencias != null && request.NuevasEvidencias.Count > 0)
            {
                throw new InvalidOperationException("El almacenamiento de imágenes en Base64 fue deshabilitado. Sube las fotografías mediante el endpoint de evidencias en R2.");
            }

            await _context.SaveChangesAsync();

            foreach (var item in r2KeysToDelete)
            {
                await TryDeleteR2ObjectSafelyAsync(item.EvidenciaId, item.MovId, item.ObjectKey);
            }

            var valoresNuevos = JsonSerializer.Serialize(new
            {
                fecha = mov.FechaMovimiento,
                concepto = mov.Concepto,
                importe = mov.Importe,
                descripcion = mov.Descripcion,
                evidenciasCount = mov.Evidencias.Count
            });

            mov.HistorialModificaciones.Add(new PresupuestoMovimientoHistorial
            {
                Accion = "EDICION",
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaCambio = DateTime.UtcNow,
                ValoresAnterioresJson = valoresAnteriores,
                ValoresNuevosJson = valoresNuevos,
                Detalle = $"Edición de egreso #{mov.Id} (diferencia en saldo: {(diferencia >= 0 ? "-" : "+")}${Math.Abs(diferencia):N2})"
            });

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "EDITAR_EGRESO_PRESUPUESTO",
                Entidad = "MovimientoPresupuesto",
                EntidadId = mov.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                ValoresAnteriores = valoresAnteriores,
                ValoresNuevos = valoresNuevos,
                Descripcion = $"Edición de egreso #{mov.Id} en '{mov.Area?.Nombre}'"
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return MapMovimientoDto(mov, mov.Area?.Nombre ?? "", ocultarDetalleEntrega: false);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<MovimientoPresupuestoDto> CancelarEgresoAsync(int movimientoId, CancelarEgresoPresupuestoRequest request, int userId, string userName, bool isAdmin)
    {
        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var mov = await _context.MovimientosPresupuesto
                .Include(m => m.Area)
                .Include(m => m.PresupuestoArea)
                .Include(m => m.Evidencias)
                .Include(m => m.HistorialModificaciones)
                .FirstOrDefaultAsync(m => m.Id == movimientoId)
                ?? throw new KeyNotFoundException("Movimiento no encontrado.");

            if (mov.TipoMovimiento != "EGRESO")
                throw new InvalidOperationException("Solo se pueden cancelar movimientos de tipo EGRESO.");
            if (mov.Estado == "CANCELADO")
                throw new InvalidOperationException("Este egreso ya se encuentra cancelado.");

            bool canOperateAll = isAdmin
                || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
                || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos");

            if (!canOperateAll && !await UserBelongsToAreaAsync(mov.AreaId, userId))
                throw new UnauthorizedAccessException("No tienes permiso para cancelar egresos de esta área.");

            var presupuesto = mov.PresupuestoArea
                ?? throw new InvalidOperationException("Presupuesto del área no encontrado.");

            var motivo = string.IsNullOrWhiteSpace(request.Motivo) ? "Cancelación de egreso" : request.Motivo.Trim();

            mov.Estado = "CANCELADO";
            mov.CanceladoPor = userName;
            mov.FechaCancelacion = DateTime.UtcNow;
            mov.MotivoCancelacion = motivo;

            presupuesto.TotalGastado -= mov.Importe;
            presupuesto.SaldoDisponible += mov.Importe;
            presupuesto.FechaActualizacion = DateTime.UtcNow;

            mov.HistorialModificaciones.Add(new PresupuestoMovimientoHistorial
            {
                Accion = "CANCELACION",
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaCambio = DateTime.UtcNow,
                ValoresAnterioresJson = JsonSerializer.Serialize(new { estado = "VIGENTE", importe = mov.Importe }),
                ValoresNuevosJson = JsonSerializer.Serialize(new { estado = "CANCELADO", importeDevuelto = mov.Importe }),
                Detalle = motivo
            });

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "CANCELAR_EGRESO_PRESUPUESTO",
                Entidad = "MovimientoPresupuesto",
                EntidadId = mov.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Cancelación de egreso #{mov.Id} por ${mov.Importe:N2} MXN en '{mov.Area?.Nombre}'. Motivo: {motivo}"
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return MapMovimientoDto(mov, mov.Area?.Nombre ?? "", ocultarDetalleEntrega: false);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<MovimientoPresupuestoDto> DevolverPresupuestoAsync(DevolverPresupuestoRequest request, int userId, string userName)
    {
        if (request.Importe <= 0)
            throw new InvalidOperationException("El importe a devolver debe ser mayor a cero.");

        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var area = await _context.Areas.FirstOrDefaultAsync(a => a.Id == request.AreaOrigenId)
                ?? throw new InvalidOperationException("Área de origen no encontrada.");

            var caja = await _context.Cajas.FirstOrDefaultAsync(c => c.Id == request.CajaDestinoId)
                ?? throw new InvalidOperationException("Caja de destino no encontrada.");
            if (!caja.Activa)
                throw new InvalidOperationException("No se puede devolver dinero a una caja inactiva.");

            var presupuesto = await GetOrCreatePresupuestoAreaAsync(area.Id);
            if (presupuesto.SaldoDisponible < request.Importe)
                throw new InvalidOperationException($"El área '{area.Nombre}' no cuenta con saldo disponible suficiente para devolver. Disponible: ${presupuesto.SaldoDisponible:N2} MXN.");

            var fechaUtc = request.Fecha.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.Fecha, DateTimeKind.Utc)
                : request.Fecha.ToUniversalTime();

            // 1. Descontar del saldo del área y sumar a la caja
            presupuesto.TotalDevuelto += request.Importe;
            presupuesto.SaldoDisponible -= request.Importe;
            presupuesto.FechaActualizacion = DateTime.UtcNow;

            caja.SaldoActual += request.Importe;

            // 2. Registrar en historial de Operaciones de Tesorería (como transferencia interna, no ingreso/gasto ordinario)
            var descOperacion = string.IsNullOrWhiteSpace(request.Descripcion)
                ? $"Devolución de presupuesto del área '{area.Nombre}' a caja '{caja.Nombre}'."
                : request.Descripcion.Trim();

            var opTesoreria = new Operacion
            {
                TipoOperacion = "TRANSFERENCIA",
                CajaOrigenId = null,
                CajaDestinoId = caja.Id,
                FechaOperacion = fechaUtc,
                Importe = request.Importe,
                Concepto = $"Devolución de presupuesto desde {area.Nombre}",
                Descripcion = descOperacion,
                Estado = "CONFIRMADA",
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaRegistro = DateTime.UtcNow,
                Observaciones = $"Devolución interna desde presupuesto del área '{area.Nombre}'"
            };
            _context.Operaciones.Add(opTesoreria);
            await _context.SaveChangesAsync();

            // 3. Registrar en historial del presupuesto del área
            var mov = new MovimientoPresupuesto
            {
                PresupuestoAreaId = presupuesto.Id,
                AreaId = area.Id,
                TipoMovimiento = "DEVOLUCION",
                Estado = "VIGENTE",
                Importe = request.Importe,
                FechaMovimiento = fechaUtc,
                Concepto = $"Devolución de presupuesto a {caja.Nombre}",
                Descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim(),
                CajaId = caja.Id,
                CajaNombre = caja.Nombre,
                OperacionTesoreriaId = opTesoreria.Id,
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaRegistro = DateTime.UtcNow
            };
            _context.MovimientosPresupuesto.Add(mov);

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "DEVOLVER_PRESUPUESTO",
                Entidad = "PresupuestoArea",
                EntidadId = area.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Devolución de ${request.Importe:N2} MXN desde área '{area.Nombre}' hacia caja '{caja.Nombre}'"
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return MapMovimientoDto(mov, area.Nombre, ocultarDetalleEntrega: false);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<MovimientoPresupuestoDto> RegistrarAjusteAsync(AjustePresupuestoRequest request, int userId, string userName)
    {
        if (request.Importe == 0)
            throw new InvalidOperationException("El importe del ajuste debe ser distinto de cero.");
        if (string.IsNullOrWhiteSpace(request.Motivo))
            throw new InvalidOperationException("El motivo del ajuste es obligatorio.");

        using var tx = await _context.Database.BeginTransactionAsync();
        try
        {
            var area = await _context.Areas.FirstOrDefaultAsync(a => a.Id == request.AreaId)
                ?? throw new InvalidOperationException("Área no encontrada.");
            if (!area.Activa)
                throw new InvalidOperationException("No se pueden registrar ajustes en un área desactivada.");

            var presupuesto = await GetOrCreatePresupuestoAreaAsync(area.Id);
            if (presupuesto.SaldoDisponible + request.Importe < 0)
            {
                throw new InvalidOperationException(
                    $"El ajuste negativo (${request.Importe:N2} MXN) dejaría el saldo disponible por debajo de $0.00 MXN. Saldo actual: ${presupuesto.SaldoDisponible:N2} MXN."
                );
            }

            var fechaUtc = request.Fecha.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(request.Fecha, DateTimeKind.Utc)
                : request.Fecha.ToUniversalTime();

            presupuesto.TotalAjustes += request.Importe;
            presupuesto.SaldoDisponible += request.Importe;
            presupuesto.FechaActualizacion = DateTime.UtcNow;

            var mov = new MovimientoPresupuesto
            {
                PresupuestoAreaId = presupuesto.Id,
                AreaId = area.Id,
                TipoMovimiento = "AJUSTE",
                Estado = "VIGENTE",
                Importe = request.Importe,
                FechaMovimiento = fechaUtc,
                Concepto = request.Importe > 0 ? "Ajuste positivo de saldo" : "Ajuste negativo de saldo",
                Descripcion = request.Motivo.Trim(),
                UsuarioId = userId,
                UsuarioNombre = userName,
                FechaRegistro = DateTime.UtcNow
            };
            _context.MovimientosPresupuesto.Add(mov);

            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "AJUSTE_PRESUPUESTO",
                Entidad = "PresupuestoArea",
                EntidadId = area.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Ajuste de saldo ({(request.Importe > 0 ? "+" : "")}${request.Importe:N2} MXN) en área '{area.Nombre}'. Motivo: {request.Motivo.Trim()}"
            });

            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return MapMovimientoDto(mov, area.Nombre, ocultarDetalleEntrega: false);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ==================== EVIDENCIAS EN CLOUDFLARE R2 ====================

    private static string SanitizarNombreArchivo(string? nombreOriginal, string contentType)
    {
        var baseName = Path.GetFileName(nombreOriginal ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(baseName))
            baseName = contentType.Contains("webp", StringComparison.OrdinalIgnoreCase) ? "evidencia.webp"
                : contentType.Contains("png", StringComparison.OrdinalIgnoreCase) ? "evidencia.png"
                : "evidencia.jpg";

        var cleanChars = baseName.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_').ToArray();
        var clean = new string(cleanChars);
        if (clean.Length > 80)
        {
            var ext = Path.GetExtension(clean);
            clean = clean[..Math.Max(1, 80 - ext.Length)] + ext;
        }
        return clean;
    }

    private static bool EsImagenValidaPorMagicBytes(ReadOnlySpan<byte> header, string contentType)
    {
        if (header.Length < 4) return false;

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return true;

        // PNG: 89 50 4E 47
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
            return true;

        // WEBP: RIFF....WEBP
        if (header.Length >= 12 &&
            header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F' &&
            header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P')
            return true;

        // HEIC/HEIF: ....ftyp
        if (header.Length >= 8 &&
            header[4] == 'f' && header[5] == 't' && header[6] == 'y' && header[7] == 'p' &&
            (contentType.Contains("heic", StringComparison.OrdinalIgnoreCase) || contentType.Contains("heif", StringComparison.OrdinalIgnoreCase)))
            return true;

        return false;
    }

    private async Task TryDeleteR2ObjectSafelyAsync(int evidenciaId, int movimientoId, string objectKey)
    {
        if (_r2Storage == null || !_r2Storage.IsConfigured || string.IsNullOrWhiteSpace(objectKey))
            return;

        // Evitar borrar objetos que pertenezcan a otra evidencia/movimiento
        bool compartido = await _context.PresupuestoEvidencias.AnyAsync(e => e.ObjectKey == objectKey && e.Id != evidenciaId);
        if (compartido)
            return;

        try
        {
            await _r2Storage.DeleteAsync(objectKey);
        }
        catch (Exception ex)
        {
            var pendiente = await _context.PresupuestoEvidenciasPendientesR2
                .FirstOrDefaultAsync(p => p.ObjectKey == objectKey);

            if (pendiente == null)
            {
                _context.PresupuestoEvidenciasPendientesR2.Add(new PresupuestoEvidenciaEliminacionPendiente
                {
                    EvidenciaIdOriginal = evidenciaId,
                    MovimientoPresupuestoId = movimientoId,
                    ObjectKey = objectKey,
                    UltimoError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message,
                    Intentos = 1,
                    FechaRegistro = DateTime.UtcNow,
                    FechaUltimoIntento = DateTime.UtcNow
                });
            }
            else
            {
                pendiente.Intentos++;
                pendiente.UltimoError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                pendiente.FechaUltimoIntento = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();
        }
    }

    public async Task<PresupuestoEvidenciaDto> SubirEvidenciaAsync(
        int movimientoId,
        Stream archivoStream,
        string nombreArchivo,
        string contentType,
        long tamanoBytes,
        int userId,
        string userName,
        bool isAdmin)
    {
        if (_r2Storage == null || !_r2Storage.IsConfigured)
            throw new InvalidOperationException("El almacenamiento en Cloudflare R2 no está configurado en el servidor.");

        if (tamanoBytes <= 0)
            throw new InvalidOperationException("El archivo de evidencia está vacío.");
        if (tamanoBytes > MaxEvidenciaBytes)
            throw new InvalidOperationException($"La imagen '{nombreArchivo}' supera el límite permitido de 5 MB.");

        var normalizedType = string.IsNullOrWhiteSpace(contentType) ? string.Empty : contentType.Trim().ToLowerInvariant();
        if (normalizedType == "image/jpg") normalizedType = "image/jpeg";

        var ext = Path.GetExtension(nombreArchivo ?? string.Empty);
        if (!AllowedContentTypes.Contains(normalizedType) || (!string.IsNullOrWhiteSpace(ext) && !AllowedExtensions.Contains(ext)))
            throw new InvalidOperationException($"Formato no permitido para '{nombreArchivo}'. Solo se aceptan imágenes JPG, PNG, WEBP o HEIC.");

        var mov = await _context.MovimientosPresupuesto
            .FirstOrDefaultAsync(m => m.Id == movimientoId)
            ?? throw new KeyNotFoundException("Movimiento de presupuesto no encontrado.");

        if (mov.TipoMovimiento != "EGRESO")
            throw new InvalidOperationException("Solo se pueden adjuntar evidencias a movimientos de tipo EGRESO.");
        if (mov.Estado == "CANCELADO")
            throw new InvalidOperationException("No se pueden adjuntar evidencias a un egreso cancelado.");

        bool canOperateAll = isAdmin
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
            || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos");

        if (!canOperateAll && !await UserBelongsToAreaAsync(mov.AreaId, userId))
            throw new UnauthorizedAccessException("No tienes permiso para adjuntar evidencias en esta área.");

        using var buffer = new MemoryStream();
        await archivoStream.CopyToAsync(buffer);
        var bytes = buffer.ToArray();

        if (bytes.Length == 0 || bytes.Length > MaxEvidenciaBytes)
            throw new InvalidOperationException($"La imagen '{nombreArchivo}' excede el tamaño máximo permitido de 5 MB.");

        if (!EsImagenValidaPorMagicBytes(bytes.AsSpan(0, Math.Min(16, bytes.Length)), normalizedType))
            throw new InvalidOperationException($"El contenido de '{nombreArchivo}' no corresponde a una imagen válida.");

        var safeName = SanitizarNombreArchivo(nombreArchivo, normalizedType);
        var objectKey = $"presupuestos/area-{mov.AreaId}/mov-{mov.Id}/{Guid.NewGuid():N}-{safeName}";

        buffer.Position = 0;
        await _r2Storage.UploadAsync(objectKey, buffer, normalizedType);

        var evidencia = new PresupuestoEvidencia
        {
            MovimientoPresupuestoId = mov.Id,
            NombreArchivo = safeName,
            ContentType = normalizedType,
            DatosBase64 = null,
            ObjectKey = objectKey,
            TamanoBytes = bytes.LongLength,
            Almacenamiento = "R2",
            FechaSubida = DateTime.UtcNow
        };

        try
        {
            _context.PresupuestoEvidencias.Add(evidencia);
            _context.Auditoria.Add(new Auditoria
            {
                UsuarioId = userId,
                UsuarioNombre = userName,
                Accion = "SUBIR_EVIDENCIA_PRESUPUESTO",
                Entidad = "PresupuestoEvidencia",
                EntidadId = mov.Id.ToString(),
                FechaHora = DateTime.UtcNow,
                Descripcion = $"Evidencia '{safeName}' ({bytes.LongLength} bytes) subida a R2 para egreso #{mov.Id}"
            });
            await _context.SaveChangesAsync();
        }
        catch
        {
            try { await _r2Storage.DeleteAsync(objectKey); } catch { }
            throw;
        }

        return new PresupuestoEvidenciaDto(
            evidencia.Id,
            evidencia.NombreArchivo,
            evidencia.ContentType,
            evidencia.TamanoBytes,
            evidencia.Almacenamiento,
            evidencia.FechaSubida);
    }

    public async Task<EvidenciaContenidoResult> ObtenerEvidenciaContenidoAsync(int evidenciaId, int userId, string userName, bool isAdmin)
    {
        var ev = await _context.PresupuestoEvidencias
            .AsNoTracking()
            .Include(e => e.MovimientoPresupuesto)
            .FirstOrDefaultAsync(e => e.Id == evidenciaId)
            ?? throw new KeyNotFoundException("Evidencia no encontrada.");

        if (ev.MovimientoPresupuesto == null)
            throw new KeyNotFoundException("Movimiento asociado no encontrado.");

        bool canViewAll = await CanViewAllAreasAsync(userName, isAdmin)
            || await _authService.HasPermissionAsync(userName, Constants.Permissions.PresupuestosConsultarTodos);

        if (!canViewAll && !await UserBelongsToAreaAsync(ev.MovimientoPresupuesto.AreaId, userId))
            throw new UnauthorizedAccessException("No tienes permiso para consultar evidencias de esta área.");

        if (!string.IsNullOrWhiteSpace(ev.ObjectKey))
        {
            if (_r2Storage != null && _r2Storage.IsConfigured)
            {
                var r2Obj = await _r2Storage.GetObjectAsync(ev.ObjectKey);
                if (r2Obj != null)
                {
                    var ct = string.IsNullOrWhiteSpace(ev.ContentType) ? r2Obj.ContentType : ev.ContentType;
                    return new EvidenciaContenidoResult(r2Obj.Content, ct, ev.NombreArchivo, r2Obj);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(ev.DatosBase64))
        {
            var bytes = DecodeBase64Image(ev.DatosBase64);
            var ms = new MemoryStream(bytes);
            var ct = string.IsNullOrWhiteSpace(ev.ContentType) ? "image/jpeg" : ev.ContentType;
            return new EvidenciaContenidoResult(ms, ct, ev.NombreArchivo, ms);
        }

        throw new KeyNotFoundException("El archivo de la evidencia no se encuentra disponible.");
    }

    public async Task EliminarEvidenciaAsync(int movimientoId, int evidenciaId, int userId, string userName, bool isAdmin)
    {
        var mov = await _context.MovimientosPresupuesto
            .FirstOrDefaultAsync(m => m.Id == movimientoId)
            ?? throw new KeyNotFoundException("Movimiento de presupuesto no encontrado.");

        if (mov.TipoMovimiento != "EGRESO")
            throw new InvalidOperationException("Solo se pueden eliminar evidencias de movimientos de tipo EGRESO.");
        if (mov.Estado == "CANCELADO")
            throw new InvalidOperationException("No se pueden eliminar evidencias de un egreso cancelado.");

        bool canOperateAll = isAdmin
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
            || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos");

        if (!canOperateAll && !await UserBelongsToAreaAsync(mov.AreaId, userId))
            throw new UnauthorizedAccessException("No tienes permiso para eliminar evidencias de esta área.");

        var ev = await _context.PresupuestoEvidencias
            .FirstOrDefaultAsync(e => e.Id == evidenciaId && e.MovimientoPresupuestoId == movimientoId)
            ?? throw new KeyNotFoundException("Evidencia no encontrada en este movimiento.");

        var objectKey = ev.ObjectKey;
        var nombreArchivo = ev.NombreArchivo;

        _context.PresupuestoEvidencias.Remove(ev);
        _context.Auditoria.Add(new Auditoria
        {
            UsuarioId = userId,
            UsuarioNombre = userName,
            Accion = "ELIMINAR_EVIDENCIA_PRESUPUESTO",
            Entidad = "PresupuestoEvidencia",
            EntidadId = evidenciaId.ToString(),
            FechaHora = DateTime.UtcNow,
            Descripcion = $"Evidencia '{nombreArchivo}' eliminada del egreso #{movimientoId}"
        });

        await _context.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(objectKey))
        {
            await TryDeleteR2ObjectSafelyAsync(evidenciaId, movimientoId, objectKey);
        }
    }

    private static byte[] DecodeBase64Image(string datosBase64)
    {
        var raw = datosBase64.Trim();
        var commaIdx = raw.IndexOf(',');
        if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && commaIdx >= 0)
            raw = raw[(commaIdx + 1)..];
        return Convert.FromBase64String(raw);
    }

    public async Task<EvidenciaMigracionEstadoDto> GetEstadoMigracionR2Async()
    {
        var all = await _context.PresupuestoEvidencias
            .AsNoTracking()
            .Select(e => new
            {
                e.Id,
                HasKey = e.ObjectKey != null && e.ObjectKey != "",
                HasBase64 = e.DatosBase64 != null && e.DatosBase64 != "",
                Base64Len = e.DatosBase64 != null ? (long)e.DatosBase64.Length : 0L,
                e.Almacenamiento
            })
            .ToListAsync();

        int total = all.Count;
        int enR2 = all.Count(x => x.HasKey && x.Almacenamiento == "R2");
        int pendientes = all.Count(x => !x.HasKey && x.HasBase64);
        int conBase64 = all.Count(x => x.HasBase64);
        long liberableBytes = all.Where(x => x.HasKey && x.HasBase64).Sum(x => x.Base64Len);
        int pendientesEliminar = await _context.PresupuestoEvidenciasPendientesR2.CountAsync();

        return new EvidenciaMigracionEstadoDto(
            total,
            enR2,
            pendientes,
            conBase64,
            pendientesEliminar,
            liberableBytes,
            Math.Round(liberableBytes / (1024.0 * 1024.0), 2),
            _r2Storage?.IsConfigured ?? false);
    }

    public async Task<EvidenciaMigracionReporteDto> MigrarEvidenciasAR2Async(int batchSize = 25)
    {
        if (_r2Storage == null || !_r2Storage.IsConfigured)
            throw new InvalidOperationException("El almacenamiento en Cloudflare R2 no está configurado en las variables de entorno.");

        if (batchSize <= 0) batchSize = 25;
        if (batchSize > 200) batchSize = 200;

        int totalEncontradas = await _context.PresupuestoEvidencias
            .CountAsync(e => (e.ObjectKey == null || e.ObjectKey == "") && e.DatosBase64 != null && e.DatosBase64 != "");

        var lote = await _context.PresupuestoEvidencias
            .Include(e => e.MovimientoPresupuesto)
            .Where(e => (e.ObjectKey == null || e.ObjectKey == "") && e.DatosBase64 != null && e.DatosBase64 != "")
            .OrderBy(e => e.Id)
            .Take(batchSize)
            .ToListAsync();

        int migradas = 0;
        var errores = new List<EvidenciaMigracionErrorDto>();

        foreach (var ev in lote)
        {
            try
            {
                var bytes = DecodeBase64Image(ev.DatosBase64!);
                var areaId = ev.MovimientoPresupuesto?.AreaId ?? 0;
                var ct = string.IsNullOrWhiteSpace(ev.ContentType) ? "image/jpeg" : ev.ContentType.Trim();
                var safeName = SanitizarNombreArchivo(ev.NombreArchivo, ct);
                // Clave determinística por Id de evidencia para evitar duplicados si se reejecuta
                var objectKey = $"presupuestos/area-{areaId}/mov-{ev.MovimientoPresupuestoId}/ev-{ev.Id}-{safeName}";

                if (!await _r2Storage.ExistsAsync(objectKey))
                {
                    using var ms = new MemoryStream(bytes);
                    await _r2Storage.UploadAsync(objectKey, ms, ct);
                }

                if (!await _r2Storage.ExistsAsync(objectKey))
                    throw new IOException("No se pudo verificar la existencia del archivo subido en Cloudflare R2.");

                ev.ObjectKey = objectKey;
                ev.TamanoBytes = bytes.LongLength;
                ev.Almacenamiento = "R2";
                // No se elimina DatosBase64 hasta verificar y autorizar limpieza posterior
                await _context.SaveChangesAsync();
                migradas++;
            }
            catch (Exception ex)
            {
                errores.Add(new EvidenciaMigracionErrorDto(
                    ev.Id,
                    ev.MovimientoPresupuestoId,
                    ev.NombreArchivo,
                    ex.Message));
            }
        }

        int pendientesRestantes = await _context.PresupuestoEvidencias
            .CountAsync(e => (e.ObjectKey == null || e.ObjectKey == "") && e.DatosBase64 != null && e.DatosBase64 != "");

        var liberableBytesList = await _context.PresupuestoEvidencias
            .AsNoTracking()
            .Where(e => e.ObjectKey != null && e.ObjectKey != "" && e.DatosBase64 != null && e.DatosBase64 != "")
            .Select(e => (long)e.DatosBase64!.Length)
            .ToListAsync();
        long liberableBytes = liberableBytesList.Sum();

        return new EvidenciaMigracionReporteDto(
            totalEncontradas,
            lote.Count,
            migradas,
            errores.Count,
            pendientesRestantes,
            liberableBytes,
            Math.Round(liberableBytes / (1024.0 * 1024.0), 2),
            errores);
    }

    public async Task<int> ReintentarEliminacionesPendientesR2Async()
    {
        if (_r2Storage == null || !_r2Storage.IsConfigured)
            throw new InvalidOperationException("El almacenamiento en Cloudflare R2 no está configurado.");

        var pendientes = await _context.PresupuestoEvidenciasPendientesR2.ToListAsync();
        int eliminados = 0;

        foreach (var item in pendientes)
        {
            bool aunReferenciado = await _context.PresupuestoEvidencias.AnyAsync(e => e.ObjectKey == item.ObjectKey);
            if (aunReferenciado)
            {
                _context.PresupuestoEvidenciasPendientesR2.Remove(item);
                continue;
            }

            try
            {
                await _r2Storage.DeleteAsync(item.ObjectKey);
                _context.PresupuestoEvidenciasPendientesR2.Remove(item);
                eliminados++;
            }
            catch (Exception ex)
            {
                item.Intentos++;
                item.UltimoError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                item.FechaUltimoIntento = DateTime.UtcNow;
            }
        }

        await _context.SaveChangesAsync();
        return eliminados;
    }
}
