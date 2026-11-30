namespace OmegaTesoreria.Api.DTOs;

public record ReporteGeneralPeriodoDto(
    DateTime FechaInicio,
    DateTime FechaFin,
    DateTime FechaGeneracion,
    string GeneradoPor,
    ResumenGeneralPeriodoDto ResumenGeneral,
    ActividadesEventosPeriodoDto ActividadesYEventos,
    InformacionFinancieraPeriodoDto InformacionFinanciera,
    VentasPeriodoDto Ventas,
    PresupuestosAreasPeriodoDto PresupuestosYAreas,
    DeudasPeriodoDto Deudas,
    List<string> Conclusiones
);

public record ResumenGeneralPeriodoDto(
    int ActividadesRealizadas,
    int EventosRealizados,
    decimal IngresosPeriodo,
    decimal EgresosPeriodo,
    decimal BalancePeriodo,
    int TotalVentas,
    decimal TotalVendidoVentas,
    decimal TotalRecibidoVentas,
    decimal SaldoPendienteVentas,
    decimal SaldoActualCombinadoCajas,
    decimal PresupuestosAsignadosPeriodo,
    decimal GastosAreasPeriodo,
    decimal DeudasAsignadasPeriodo,
    decimal DeudasPagadasPeriodo,
    decimal DeudasPendientesPeriodo
);

public record ActividadesEventosPeriodoDto(
    bool TieneDatos,
    List<EventoReporteItemDto> Eventos,
    List<ActividadDeudaReporteItemDto> Actividades
);

public record EventoReporteItemDto(
    int Id,
    string Nombre,
    DateTime FechaHora,
    string? Ubicacion,
    string? Descripcion,
    string Estado
);

public record ActividadDeudaReporteItemDto(
    int Id,
    string Nombre,
    DateTime FechaActividad,
    string? Descripcion,
    decimal ImportePorIntegrante,
    int ParticipantesActivos,
    decimal TotalAsignado,
    decimal TotalRecaudado
);

public record InformacionFinancieraPeriodoDto(
    bool TieneDatos,
    decimal IngresosPeriodo,
    decimal EgresosPeriodo,
    decimal DiferenciaIngresosEgresos,
    decimal TransferenciasInternasPeriodo,
    List<ConceptoMontoDto> DistribucionIngresos,
    List<ConceptoMontoDto> DistribucionEgresos,
    List<CajaPeriodoResumenDto> Cajas,
    CajasTotalesCombinadosDto TotalesCajas
);

public record ConceptoMontoDto(
    string Concepto,
    int CantidadMovimientos,
    decimal ImporteTotal
);

public record CajaPeriodoResumenDto(
    int Id,
    string Nombre,
    string Tipo,
    bool Activa,
    decimal SaldoInicialPeriodo,
    decimal IngresosPeriodo,
    decimal EgresosPeriodo,
    decimal TransferenciasRecibidasPeriodo,
    decimal TransferenciasEnviadasPeriodo,
    decimal SaldoFinalPeriodo,
    decimal SaldoActual
);

public record CajasTotalesCombinadosDto(
    decimal TotalIngresosCajas,
    decimal TotalEgresosCajas,
    decimal TotalTransferenciasInternas,
    decimal SaldoInicialCombinado,
    decimal SaldoFinalCombinado,
    decimal SaldoActualCombinado
);

public record VentasPeriodoDto(
    bool TieneDatos,
    int TotalVentas,
    int VentasPagadasCompletas,
    int VentasConSaldoPendiente,
    decimal ImporteTotalVendido,
    decimal TotalRecibidoEfectivo,
    decimal TotalRecibidoTransferencia,
    decimal TotalRecibidoReal,
    decimal TotalEfectivoIngresadoCajas,
    decimal TotalTransferenciaIngresadaCajas,
    decimal TotalIngresadoCajas,
    decimal SaldoPendienteCobro,
    List<VentaPeriodoDetalleItemDto> DetalleVentas,
    List<ProductoMasVendidoItemDto> ProductosMasVendidos
);

public record VentaPeriodoDetalleItemDto(
    int Id,
    string Nombre,
    DateTime FechaVenta,
    string Estado,
    decimal TotalVendido,
    decimal EfectivoCobrado,
    decimal TransferenciaCobrada,
    decimal ImporteRecibido,
    decimal SaldoPendiente
);

public record ProductoMasVendidoItemDto(
    string ProductoNombre,
    int CantidadVendida,
    decimal ImporteTotalGenerado
);

public record PresupuestosAreasPeriodoDto(
    bool TieneDatos,
    decimal TotalAsignadoPeriodo,
    decimal TotalGastadoPeriodo,
    decimal TotalDevueltoPeriodo,
    decimal SaldoDisponibleCombinado,
    List<AreaPresupuestoReporteItemDto> Areas
);

public record AreaPresupuestoReporteItemDto(
    int AreaId,
    string AreaNombre,
    decimal PresupuestoAsignadoPeriodo,
    decimal GastosPeriodo,
    decimal DevolucionesPeriodo,
    decimal AjustesPeriodo,
    decimal SaldoDisponibleActual,
    int CantidadMovimientosPeriodo
);

public record DeudasPeriodoDto(
    bool TieneDatos,
    decimal ImporteAsignadoPeriodo,
    decimal ImportePagadoPeriodo,
    decimal ImporteAjustadoPeriodo,
    decimal ImportePendientePeriodo,
    int DeudasLiquidadas,
    int DeudasPendientes,
    int ActividadesConPendientes,
    List<DeudaPorActividadReporteItemDto> DetallePorActividad
);

public record DeudaPorActividadReporteItemDto(
    int ActividadId,
    string NombreActividad,
    DateTime FechaActividad,
    decimal ImporteAsignado,
    decimal TotalPagado,
    decimal TotalAjustado,
    decimal SaldoPendiente,
    string EstadoGeneral,
    int IntegrantesPagados,
    int IntegrantesPendientes
);
