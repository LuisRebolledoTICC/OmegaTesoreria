using Microsoft.EntityFrameworkCore;
using OmegaTesoreria.Api.Data;
using OmegaTesoreria.Api.DTOs;
using OmegaTesoreria.Api.Models;

namespace OmegaTesoreria.Api.Services;

public interface IReportesPeriodoService
{
    Task<ReporteGeneralPeriodoDto> GenerarDatosPeriodoAsync(
        DateTime fechaInicio,
        DateTime fechaFin,
        int userId,
        string userName,
        bool isAdmin);
}

public class ReportesPeriodoService : IReportesPeriodoService
{
    private readonly AppDbContext _context;
    private readonly IAuthService _authService;

    public ReportesPeriodoService(AppDbContext context, IAuthService authService)
    {
        _context = context;
        _authService = authService;
    }

    public async Task<ReporteGeneralPeriodoDto> GenerarDatosPeriodoAsync(
        DateTime fechaInicio,
        DateTime fechaFin,
        int userId,
        string userName,
        bool isAdmin)
    {
        var inicioUtc = DateTime.SpecifyKind(fechaInicio.Date, DateTimeKind.Utc);
        var finUtc = DateTime.SpecifyKind(fechaFin.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);

        if (inicioUtc > finUtc)
            throw new ArgumentException("La fecha inicial del periodo no puede ser posterior a la fecha final.");

        // Evaluar permisos por módulo
        bool canTesoreria = isAdmin
            || await _authService.HasPermissionAsync(userName, "reportes")
            || await _authService.HasPermissionAsync(userName, "cajas")
            || await _authService.HasPermissionAsync(userName, "dashboard");

        bool canEventos = isAdmin
            || await _authService.HasPermissionAsync(userName, "eventos_consultar")
            || await _authService.HasPermissionAsync(userName, "eventos_crear")
            || await _authService.HasPermissionAsync(userName, "reportes");

        bool canVentas = isAdmin
            || await _authService.HasPermissionAsync(userName, "ventas")
            || await _authService.HasPermissionAsync(userName, "reportes");

        bool canPresupuestos = isAdmin
            || await _authService.HasPermissionAsync(userName, "presupuestos")
            || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos")
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
            || await _authService.HasPermissionAsync(userName, "presupuestos_consultar_todos")
            || await _authService.HasPermissionAsync(userName, "presupuestos_consultar_mi_area");

        bool canVerTodasAreas = isAdmin
            || await _authService.HasPermissionAsync(userName, "presupuestos_ver_todos")
            || await _authService.HasPermissionAsync(userName, "presupuestos_administrar")
            || await _authService.HasPermissionAsync(userName, "presupuestos_consultar_todos")
            || await _authService.HasPermissionAsync(userName, "reportes");

        bool canDeudas = isAdmin
            || await _authService.HasPermissionAsync(userName, "deudas_consultar_todos")
            || await _authService.HasPermissionAsync(userName, "deudas_pagos_historial")
            || await _authService.HasPermissionAsync(userName, "reportes");

        // ── 1. TESORERÍA Y CAJAS ───────────────────────────────────────────────
        var infoFinanciera = canTesoreria
            ? await BuildInformacionFinancieraAsync(inicioUtc, finUtc)
            : new InformacionFinancieraPeriodoDto(
                false, 0m, 0m, 0m, 0m,
                new List<ConceptoMontoDto>(),
                new List<ConceptoMontoDto>(),
                new List<CajaPeriodoResumenDto>(),
                new CajasTotalesCombinadosDto(0m, 0m, 0m, 0m, 0m, 0m));

        // ── 2. ACTIVIDADES Y EVENTOS ───────────────────────────────────────────
        var eventos = new List<EventoReporteItemDto>();
        if (canEventos)
        {
            eventos = await _context.EventosOmega
                .AsNoTracking()
                .Where(e => e.FechaHora >= inicioUtc && e.FechaHora <= finUtc)
                .OrderBy(e => e.FechaHora)
                .Select(e => new EventoReporteItemDto(
                    e.Id,
                    e.Nombre,
                    e.FechaHora,
                    e.Ubicacion,
                    e.Descripcion,
                    e.Estado))
                .ToListAsync();
        }

        var actividadesPeriodo = new List<ActividadDeudaReporteItemDto>();
        if (canDeudas || canEventos)
        {
            var actsDb = await _context.ActividadesDeuda
                .AsNoTracking()
                .Where(a => a.Activa && a.FechaActividad >= inicioUtc && a.FechaActividad <= finUtc)
                .Include(a => a.Asignaciones)
                    .ThenInclude(asig => asig.HistorialPagos)
                .OrderBy(a => a.FechaActividad)
                .ToListAsync();

            foreach (var act in actsDb)
            {
                var asigsActivas = act.Asignaciones.Where(x => x.Estado != "NO_ASISTIO").ToList();
                decimal totalAsig = asigsActivas.Count * act.Importe;
                decimal totalRec = asigsActivas
                    .SelectMany(x => x.HistorialPagos)
                    .Where(h => h.Estado == "CONFIRMADO")
                    .Sum(h => h.Importe);

                actividadesPeriodo.Add(new ActividadDeudaReporteItemDto(
                    act.Id,
                    act.Nombre,
                    act.FechaActividad,
                    act.Descripcion,
                    act.Importe,
                    asigsActivas.Count,
                    totalAsig,
                    totalRec));
            }
        }

        var actividadesEventosDto = new ActividadesEventosPeriodoDto(
            eventos.Count > 0 || actividadesPeriodo.Count > 0,
            eventos,
            actividadesPeriodo);

        // ── 3. VENTAS DEL PERIODO ──────────────────────────────────────────────
        var ventasDto = canVentas
            ? await BuildVentasPeriodoAsync(inicioUtc, finUtc)
            : new VentasPeriodoDto(
                false, 0, 0, 0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m,
                new List<VentaPeriodoDetalleItemDto>(),
                new List<ProductoMasVendidoItemDto>());

        // ── 4. PRESUPUESTOS Y ÁREAS ────────────────────────────────────────────
        var presupuestosDto = canPresupuestos
            ? await BuildPresupuestosPeriodoAsync(inicioUtc, finUtc, userId, canVerTodasAreas)
            : new PresupuestosAreasPeriodoDto(
                false, 0m, 0m, 0m, 0m,
                new List<AreaPresupuestoReporteItemDto>());

        // ── 5. DEUDAS DEL PERIODO (AGRUPADO, SIN DATOS PERSONALES) ─────────────
        var deudasDto = canDeudas
            ? await BuildDeudasPeriodoAsync(inicioUtc, finUtc)
            : new DeudasPeriodoDto(
                false, 0m, 0m, 0m, 0m, 0, 0, 0,
                new List<DeudaPorActividadReporteItemDto>());

        // ── 6. RESUMEN GENERAL ─────────────────────────────────────────────────
        var resumenGeneral = new ResumenGeneralPeriodoDto(
            actividadesPeriodo.Count,
            eventos.Count(e => e.Estado == "ACTIVO"),
            infoFinanciera.IngresosPeriodo,
            infoFinanciera.EgresosPeriodo,
            infoFinanciera.DiferenciaIngresosEgresos,
            ventasDto.TotalVentas,
            ventasDto.ImporteTotalVendido,
            ventasDto.TotalRecibidoReal,
            ventasDto.SaldoPendienteCobro,
            infoFinanciera.TotalesCajas.SaldoActualCombinado,
            presupuestosDto.TotalAsignadoPeriodo,
            presupuestosDto.TotalGastadoPeriodo,
            deudasDto.ImporteAsignadoPeriodo,
            deudasDto.ImportePagadoPeriodo,
            deudasDto.ImportePendientePeriodo);

        // ── 7. CONCLUSIONES OBJETIVAS BASADAS EN DATOS REALES ──────────────────
        var conclusiones = BuildConclusiones(
            inicioUtc,
            finUtc,
            resumenGeneral,
            infoFinanciera,
            ventasDto,
            presupuestosDto,
            deudasDto,
            actividadesEventosDto);

        return new ReporteGeneralPeriodoDto(
            inicioUtc,
            finUtc,
            DateTime.UtcNow,
            userName,
            resumenGeneral,
            actividadesEventosDto,
            infoFinanciera,
            ventasDto,
            presupuestosDto,
            deudasDto,
            conclusiones);
    }

    private async Task<InformacionFinancieraPeriodoDto> BuildInformacionFinancieraAsync(DateTime inicioUtc, DateTime finUtc)
    {
        var cajasRaw = await _context.Cajas
            .AsNoTracking()
            .ToListAsync();
        var cajas = TesoreriaService.OrdenarCajasPorNombre(cajasRaw, c => c.Nombre, c => c.Id);

        var operacionesConfirmadas = await _context.Operaciones
            .AsNoTracking()
            .Where(o => o.Estado == "CONFIRMADA" &&
                        (o.TipoOperacion == "ENTRADA" || o.TipoOperacion == "SALIDA" || o.TipoOperacion == "TRANSFERENCIA"))
            .ToListAsync();

        var opsPeriodo = operacionesConfirmadas
            .Where(o => o.FechaOperacion >= inicioUtc && o.FechaOperacion <= finUtc)
            .ToList();

        var opsPostFin = operacionesConfirmadas
            .Where(o => o.FechaOperacion > finUtc)
            .ToList();

        decimal ingresosPeriodoGlobal = opsPeriodo
            .Where(o => o.TipoOperacion == "ENTRADA")
            .Sum(o => o.Importe);

        decimal egresosPeriodoGlobal = opsPeriodo
            .Where(o => o.TipoOperacion == "SALIDA")
            .Sum(o => o.Importe);

        decimal transferenciasInternasGlobal = opsPeriodo
            .Where(o => o.TipoOperacion == "TRANSFERENCIA")
            .Sum(o => o.Importe);

        var distribucionIngresos = opsPeriodo
            .Where(o => o.TipoOperacion == "ENTRADA")
            .GroupBy(o => string.IsNullOrWhiteSpace(o.Concepto) ? "Sin concepto" : o.Concepto.Trim())
            .Select(g => new ConceptoMontoDto(g.Key, g.Count(), g.Sum(x => x.Importe)))
            .OrderByDescending(x => x.ImporteTotal)
            .Take(10)
            .ToList();

        var distribucionEgresos = opsPeriodo
            .Where(o => o.TipoOperacion == "SALIDA")
            .GroupBy(o => string.IsNullOrWhiteSpace(o.Concepto) ? "Sin concepto" : o.Concepto.Trim())
            .Select(g => new ConceptoMontoDto(g.Key, g.Count(), g.Sum(x => x.Importe)))
            .OrderByDescending(x => x.ImporteTotal)
            .Take(10)
            .ToList();

        var cajasResumen = new List<CajaPeriodoResumenDto>();
        foreach (var c in cajas)
        {
            decimal ingPer = opsPeriodo
                .Where(o => o.TipoOperacion == "ENTRADA" && o.CajaDestinoId == c.Id)
                .Sum(o => o.Importe);

            decimal egrPer = opsPeriodo
                .Where(o => o.TipoOperacion == "SALIDA" && o.CajaOrigenId == c.Id)
                .Sum(o => o.Importe);

            decimal trRecPer = opsPeriodo
                .Where(o => o.TipoOperacion == "TRANSFERENCIA" && o.CajaDestinoId == c.Id)
                .Sum(o => o.Importe);

            decimal trEnvPer = opsPeriodo
                .Where(o => o.TipoOperacion == "TRANSFERENCIA" && o.CajaOrigenId == c.Id)
                .Sum(o => o.Importe);

            decimal ingPost = opsPostFin
                .Where(o => (o.TipoOperacion == "ENTRADA" || o.TipoOperacion == "TRANSFERENCIA") && o.CajaDestinoId == c.Id)
                .Sum(o => o.Importe);

            decimal egrPost = opsPostFin
                .Where(o => (o.TipoOperacion == "SALIDA" || o.TipoOperacion == "TRANSFERENCIA") && o.CajaOrigenId == c.Id)
                .Sum(o => o.Importe);

            // Saldo al cierre del periodo = Saldo actual - neto posterior al periodo
            decimal saldoFinalPeriodo = c.SaldoActual - (ingPost - egrPost);
            decimal deltaPeriodo = (ingPer + trRecPer) - (egrPer + trEnvPer);
            decimal saldoInicialPeriodo = saldoFinalPeriodo - deltaPeriodo;

            if (!c.Activa && c.SaldoActual == 0m && ingPer == 0m && egrPer == 0m && trRecPer == 0m && trEnvPer == 0m)
                continue;

            cajasResumen.Add(new CajaPeriodoResumenDto(
                c.Id,
                c.Nombre,
                c.Tipo,
                c.Activa,
                saldoInicialPeriodo,
                ingPer,
                egrPer,
                trRecPer,
                trEnvPer,
                saldoFinalPeriodo,
                c.SaldoActual));
        }

        var totalesCombinados = new CajasTotalesCombinadosDto(
            cajasResumen.Sum(x => x.IngresosPeriodo),
            cajasResumen.Sum(x => x.EgresosPeriodo),
            transferenciasInternasGlobal,
            cajasResumen.Sum(x => x.SaldoInicialPeriodo),
            cajasResumen.Sum(x => x.SaldoFinalPeriodo),
            cajasResumen.Sum(x => x.SaldoActual));

        bool tieneDatos = cajasResumen.Count > 0 || opsPeriodo.Count > 0;

        return new InformacionFinancieraPeriodoDto(
            tieneDatos,
            ingresosPeriodoGlobal,
            egresosPeriodoGlobal,
            ingresosPeriodoGlobal - egresosPeriodoGlobal,
            transferenciasInternasGlobal,
            distribucionIngresos,
            distribucionEgresos,
            cajasResumen,
            totalesCombinados);
    }

    private async Task<VentasPeriodoDto> BuildVentasPeriodoAsync(DateTime inicioUtc, DateTime finUtc)
    {
        var ventas = await _context.Ventas
            .AsNoTracking()
            .Include(v => v.Productos).ThenInclude(p => p.Presentaciones)
            .Include(v => v.Pedidos).ThenInclude(p => p.Detalles)
            .Include(v => v.Pedidos).ThenInclude(p => p.Pagos)
            .Where(v => v.FechaVenta >= inicioUtc && v.FechaVenta <= finUtc)
            .OrderBy(v => v.FechaVenta)
            .ToListAsync();

        if (ventas.Count == 0)
        {
            return new VentasPeriodoDto(
                false, 0, 0, 0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m,
                new List<VentaPeriodoDetalleItemDto>(),
                new List<ProductoMasVendidoItemDto>());
        }

        var detalleVentas = new List<VentaPeriodoDetalleItemDto>();
        var prodAcum = new Dictionary<string, (string Nombre, int Cantidad, decimal Importe)>();

        decimal totalVendidoGlobal = 0m;
        decimal totalEfCobradoGlobal = 0m;
        decimal totalTrCobradoGlobal = 0m;
        decimal totalEfIngresadoGlobal = 0m;
        decimal totalTrIngresadoGlobal = 0m;
        int ventasPagadas = 0;
        int ventasPendientes = 0;

        foreach (var v in ventas)
        {
            var pedidosValidos = v.Pedidos.Where(p => p.EstadoEntrega != "CANCELADO").ToList();
            decimal vendido = pedidosValidos.Sum(p => p.TotalPedido);
            decimal efCobrado = pedidosValidos.SelectMany(p => p.Pagos).Where(pg => pg.MetodoPago == "EFECTIVO").Sum(pg => pg.Importe);
            decimal trCobrado = pedidosValidos.SelectMany(p => p.Pagos).Where(pg => pg.MetodoPago == "TRANSFERENCIA").Sum(pg => pg.Importe);
            decimal recibido = efCobrado + trCobrado;
            decimal pendiente = Math.Max(0m, vendido - recibido);

            totalVendidoGlobal += vendido;
            totalEfCobradoGlobal += efCobrado;
            totalTrCobradoGlobal += trCobrado;
            totalEfIngresadoGlobal += v.TotalEfectivoIngresado;
            totalTrIngresadoGlobal += v.TotalTransferenciaIngresado;

            if (pendiente == 0m && vendido > 0m) ventasPagadas++;
            else if (pendiente > 0m || v.Estado == "ABIERTA") ventasPendientes++;

            detalleVentas.Add(new VentaPeriodoDetalleItemDto(
                v.Id,
                v.Nombre,
                v.FechaVenta,
                v.Estado,
                vendido,
                efCobrado,
                trCobrado,
                recibido,
                pendiente));

            // Mapear presentaciones -> producto para agrupar correctamente
            var presToProd = new Dictionary<int, string>();
            foreach (var prod in v.Productos)
            {
                foreach (var pres in prod.Presentaciones)
                {
                    presToProd[pres.Id] = prod.Nombre;
                }
            }

            foreach (var det in pedidosValidos.SelectMany(p => p.Detalles))
            {
                if (det.Cantidad <= 0) continue;
                string prodNombre = det.VentaPresentacionId.HasValue && presToProd.TryGetValue(det.VentaPresentacionId.Value, out var nom)
                    ? nom
                    : (string.IsNullOrWhiteSpace(det.ProductoNombre) ? "Producto" : det.ProductoNombre.Trim());

                string key = prodNombre.ToLowerInvariant();
                if (prodAcum.TryGetValue(key, out var cur))
                {
                    prodAcum[key] = (cur.Nombre, cur.Cantidad + det.Cantidad, cur.Importe + det.Subtotal);
                }
                else
                {
                    prodAcum[key] = (prodNombre, det.Cantidad, det.Subtotal);
                }
            }
        }

        var topProductos = prodAcum.Values
            .OrderByDescending(x => x.Cantidad)
            .ThenByDescending(x => x.Importe)
            .Select(x => new ProductoMasVendidoItemDto(x.Nombre, x.Cantidad, x.Importe))
            .ToList();

        decimal totalRecibidoReal = totalEfCobradoGlobal + totalTrCobradoGlobal;
        decimal saldoPendienteGlobal = Math.Max(0m, totalVendidoGlobal - totalRecibidoReal);

        return new VentasPeriodoDto(
            true,
            ventas.Count,
            ventasPagadas,
            ventasPendientes,
            totalVendidoGlobal,
            totalEfCobradoGlobal,
            totalTrCobradoGlobal,
            totalRecibidoReal,
            totalEfIngresadoGlobal,
            totalTrIngresadoGlobal,
            totalEfIngresadoGlobal + totalTrIngresadoGlobal,
            saldoPendienteGlobal,
            detalleVentas,
            topProductos);
    }

    private async Task<PresupuestosAreasPeriodoDto> BuildPresupuestosPeriodoAsync(
        DateTime inicioUtc,
        DateTime finUtc,
        int userId,
        bool canVerTodasAreas)
    {
        var areasQuery = _context.Areas
            .AsNoTracking()
            .Include(a => a.Integrantes)
            .Where(a => a.Activa);

        if (!canVerTodasAreas)
        {
            areasQuery = areasQuery.Where(a => a.CoordinadorId == userId || a.Integrantes.Any(i => i.UsuarioId == userId));
        }

        var areas = await areasQuery.OrderBy(a => a.Nombre).ToListAsync();
        if (areas.Count == 0)
        {
            return new PresupuestosAreasPeriodoDto(false, 0m, 0m, 0m, 0m, new List<AreaPresupuestoReporteItemDto>());
        }

        var areaIds = areas.Select(a => a.Id).ToList();

        var presupuestos = await _context.PresupuestosArea
            .AsNoTracking()
            .Where(p => areaIds.Contains(p.AreaId))
            .ToDictionaryAsync(p => p.AreaId);

        var movsPeriodo = await _context.MovimientosPresupuesto
            .AsNoTracking()
            .Where(m => areaIds.Contains(m.AreaId) &&
                        m.Estado == "VIGENTE" &&
                        m.FechaMovimiento >= inicioUtc &&
                        m.FechaMovimiento <= finUtc)
            .ToListAsync();

        var items = new List<AreaPresupuestoReporteItemDto>();
        foreach (var a in areas)
        {
            presupuestos.TryGetValue(a.Id, out var pres);
            var movsArea = movsPeriodo.Where(m => m.AreaId == a.Id).ToList();

            decimal asignado = movsArea.Where(m => m.TipoMovimiento == "ENTREGA").Sum(m => m.Importe);
            decimal gastado = movsArea.Where(m => m.TipoMovimiento == "EGRESO").Sum(m => m.Importe);
            decimal devuelto = movsArea.Where(m => m.TipoMovimiento == "DEVOLUCION").Sum(m => m.Importe);
            decimal ajustes = movsArea.Where(m => m.TipoMovimiento == "AJUSTE").Sum(m => m.Importe);
            decimal saldoActual = pres?.SaldoDisponible ?? 0m;

            items.Add(new AreaPresupuestoReporteItemDto(
                a.Id,
                a.Nombre,
                asignado,
                gastado,
                devuelto,
                ajustes,
                saldoActual,
                movsArea.Count));
        }

        var ordenadas = items
            .OrderByDescending(x => x.CantidadMovimientosPeriodo)
            .ThenByDescending(x => x.GastosPeriodo)
            .ToList();

        bool tieneDatos = ordenadas.Any(x =>
            x.CantidadMovimientosPeriodo > 0 || x.SaldoDisponibleActual != 0m);

        return new PresupuestosAreasPeriodoDto(
            tieneDatos,
            ordenadas.Sum(x => x.PresupuestoAsignadoPeriodo),
            ordenadas.Sum(x => x.GastosPeriodo),
            ordenadas.Sum(x => x.DevolucionesPeriodo),
            ordenadas.Sum(x => x.SaldoDisponibleActual),
            ordenadas);
    }

    private async Task<DeudasPeriodoDto> BuildDeudasPeriodoAsync(DateTime inicioUtc, DateTime finUtc)
    {
        var actividadesPeriodo = await _context.ActividadesDeuda
            .AsNoTracking()
            .Where(a => a.Activa && a.FechaActividad >= inicioUtc && a.FechaActividad <= finUtc)
            .Include(a => a.Asignaciones)
                .ThenInclude(asig => asig.HistorialPagos)
            .Include(a => a.Asignaciones)
                .ThenInclude(asig => asig.Ajustes)
            .OrderBy(a => a.FechaActividad)
            .ToListAsync();

        // Pagos confirmados realizados específicamente dentro de las fechas del periodo (de cualquier actividad)
        decimal pagosRealizadosEnPeriodo = await _context.HistorialPagosDeuda
            .AsNoTracking()
            .Where(h => h.Estado == "CONFIRMADO" && h.FechaPago >= inicioUtc && h.FechaPago <= finUtc)
            .SumAsync(h => (decimal?)h.Importe) ?? 0m;

        if (actividadesPeriodo.Count == 0 && pagosRealizadosEnPeriodo == 0m)
        {
            return new DeudasPeriodoDto(
                false, 0m, 0m, 0m, 0m, 0, 0, 0,
                new List<DeudaPorActividadReporteItemDto>());
        }

        decimal asignadoPeriodo = 0m;
        decimal ajustadoPeriodo = 0m;
        decimal pendientePeriodo = 0m;
        int deudasLiquidadas = 0;
        int deudasPendientes = 0;
        int actividadesConPendientes = 0;
        var detalleActividades = new List<DeudaPorActividadReporteItemDto>();

        foreach (var act in actividadesPeriodo)
        {
            var asigsActivas = act.Asignaciones.Where(x => x.Estado != "NO_ASISTIO").ToList();
            decimal actAsignado = asigsActivas.Count * act.Importe;
            decimal actPagado = 0m;
            decimal actAjustado = 0m;
            decimal actPendiente = 0m;
            int countPagados = 0;
            int countPendientes = 0;

            foreach (var asig in asigsActivas)
            {
                decimal pag = asig.HistorialPagos.Where(h => h.Estado == "CONFIRMADO").Sum(h => h.Importe);
                decimal aj = asig.Ajustes.Where(j => j.Estado == "CONFIRMADO").Sum(j => j.Importe);
                decimal pend = Math.Max(0m, act.Importe - (pag + aj));

                actPagado += pag;
                actAjustado += aj;
                actPendiente += pend;

                if (pend == 0m || asig.Estado == "PAGADO")
                {
                    countPagados++;
                    deudasLiquidadas++;
                }
                else
                {
                    countPendientes++;
                    deudasPendientes++;
                }
            }

            if (actPendiente > 0m) actividadesConPendientes++;

            asignadoPeriodo += actAsignado;
            ajustadoPeriodo += actAjustado;
            pendientePeriodo += actPendiente;

            detalleActividades.Add(new DeudaPorActividadReporteItemDto(
                act.Id,
                act.Nombre,
                act.FechaActividad,
                actAsignado,
                actPagado,
                actAjustado,
                actPendiente,
                actPendiente == 0m ? "LIQUIDADA" : "PENDIENTE",
                countPagados,
                countPendientes));
        }

        return new DeudasPeriodoDto(
            true,
            asignadoPeriodo,
            pagosRealizadosEnPeriodo,
            ajustadoPeriodo,
            pendientePeriodo,
            deudasLiquidadas,
            deudasPendientes,
            actividadesConPendientes,
            detalleActividades);
    }

    private static List<string> BuildConclusiones(
        DateTime inicio,
        DateTime fin,
        ResumenGeneralPeriodoDto resumen,
        InformacionFinancieraPeriodoDto finInfo,
        VentasPeriodoDto ventas,
        PresupuestosAreasPeriodoDto presupuestos,
        DeudasPeriodoDto deudas,
        ActividadesEventosPeriodoDto actEv)
    {
        var list = new List<string>();
        string periodoTxt = $"{inicio:dd/MM/yyyy} al {fin:dd/MM/yyyy}";

        if (finInfo.TieneDatos)
        {
            if (finInfo.DiferenciaIngresosEgresos > 0)
            {
                list.Add($"Durante el periodo {periodoTxt}, los ingresos (${finInfo.IngresosPeriodo:N2}) superaron a los egresos (${finInfo.EgresosPeriodo:N2}), dejando un balance positivo de ${finInfo.DiferenciaIngresosEgresos:N2} MXN.");
            }
            else if (finInfo.DiferenciaIngresosEgresos < 0)
            {
                list.Add($"Durante el periodo {periodoTxt}, los egresos (${finInfo.EgresosPeriodo:N2}) fueron mayores que los ingresos (${finInfo.IngresosPeriodo:N2}), registrando una diferencia neta de -${Math.Abs(finInfo.DiferenciaIngresosEgresos):N2} MXN.");
            }
            else
            {
                list.Add($"Durante el periodo {periodoTxt}, los ingresos y egresos estuvieron equilibrados en ${finInfo.IngresosPeriodo:N2} MXN.");
            }

            var topCajas = finInfo.Cajas
                .OrderByDescending(c => c.SaldoActual)
                .Take(2)
                .Where(c => c.SaldoActual > 0)
                .Select(c => $"{c.Nombre} (${c.SaldoActual:N2})")
                .ToList();

            string detalleTop = topCajas.Count > 0 ? $" Las cajas con mayor saldo actual son: {string.Join(" y ", topCajas)}." : string.Empty;
            list.Add($"El saldo actual combinado de todas las cajas del grupo es de ${finInfo.TotalesCajas.SaldoActualCombinado:N2} MXN.{detalleTop}");
        }

        if (ventas.TieneDatos)
        {
            list.Add($"Se realizaron {ventas.TotalVentas} venta(s) por un importe total de ${ventas.ImporteTotalVendido:N2} MXN, de los cuales se han recibido ${ventas.TotalRecibidoReal:N2} MXN (Efectivo: ${ventas.TotalRecibidoEfectivo:N2}, Transferencia: ${ventas.TotalRecibidoTransferencia:N2}) y quedan ${ventas.SaldoPendienteCobro:N2} MXN pendientes de cobro.");
            if (ventas.ProductosMasVendidos.Count > 0)
            {
                var topProd = ventas.ProductosMasVendidos.First();
                list.Add($"El producto más vendido en el periodo fue '{topProd.ProductoNombre}' con {topProd.CantidadVendida} unidades (${topProd.ImporteTotalGenerado:N2} MXN).");
            }
        }

        if (deudas.TieneDatos)
        {
            list.Add($"En deudas de actividades del periodo, se asignaron ${deudas.ImporteAsignadoPeriodo:N2} MXN; se recibieron ${deudas.ImportePagadoPeriodo:N2} MXN en pagos confirmados durante el periodo y permanecen ${deudas.ImportePendientePeriodo:N2} MXN pendientes de pago ({deudas.DeudasPendientes} registro(s) pendiente(s) y {deudas.DeudasLiquidadas} liquidado(s)).");
        }

        if (presupuestos.TieneDatos)
        {
            var areaTop = presupuestos.Areas.FirstOrDefault(a => a.CantidadMovimientosPeriodo > 0);
            string topMsg = areaTop != null
                ? $" El área con mayor actividad financiera fue '{areaTop.AreaNombre}' ({areaTop.CantidadMovimientosPeriodo} movimiento(s) y ${areaTop.GastosPeriodo:N2} en gastos)."
                : string.Empty;
            list.Add($"En presupuestos por área se asignaron ${presupuestos.TotalAsignadoPeriodo:N2} MXN y se ejercieron gastos por ${presupuestos.TotalGastadoPeriodo:N2} MXN.{topMsg}");
        }

        if (actEv.TieneDatos)
        {
            list.Add($"Se registraron {actEv.Eventos.Count} evento(s) y {actEv.Actividades.Count} actividad(es) dentro del periodo seleccionado.");
        }

        if (list.Count == 0)
        {
            list.Add($"No se encontraron movimientos ni registros financieros en el periodo del {periodoTxt}.");
        }

        return list;
    }
}
