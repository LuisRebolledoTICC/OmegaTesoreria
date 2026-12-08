export interface User {
  id: number;
  userName: string;
  nombre: string;
  rol: string;
  roles?: string[];
  activo: boolean;
  fechaCreacion: string;
  ultimoAcceso?: string;
}

export interface RolPersonalizado {
  id: number;
  nombre: string;
  descripcion: string;
  esSistema: boolean;
  modulosPermitidos: string[];
}

export interface LoginResponse {
  id?: number;
  token: string;
  userName: string;
  nombre: string;
  rol: string;
  roles?: string[];
  modulosPermitidos?: string[];
}

export interface CajaEfectivoItem {
  id: number;
  tipoEfectivo: 'Moneda' | 'Billete' | 'Bolsa';
  denominacionId?: number;
  denominacionNombre?: string;
  valorUnitario?: number;
  tipoBolsaId?: number;
  tipoBolsaNombre?: string;
  cantidad: number;
  subtotal: number;
}

export interface Caja {
  id: number;
  nombre: string;
  descripcion: string;
  finalidad: string;
  tipo?: 'EFECTIVO' | 'TRANSFERENCIAS';
  activa: boolean;
  saldoActual: number;
  fechaCreacion: string;
  creadoPor: string;
  ultimoConteoFecha?: string;
  estadoVerificacion: 'Verificado' | 'Pendiente' | 'Diferencia';
  desgloseEfectivo: CajaEfectivoItem[];
}

export interface Denominacion {
  id: number;
  tipo: 'Moneda' | 'Billete';
  valor: number;
  nombre: string;
  activa: boolean;
  ordenVisualizacion: number;
}

export interface TipoBolsa {
  id: number;
  cajaId?: number | null;
  nombre: string;
  descripcion: string;
  denominacionAsociadaId?: number | null;
  valorUnitario: number;
  activa: boolean;
  denominacionAsociada?: Denominacion | null;
}

export interface ConteoItem {
  tipoEfectivo: 'Moneda' | 'Billete' | 'Bolsa';
  denominacionId?: number;
  tipoBolsaId?: number;
  nombre: string;
  valorUnitario: number;
  cantidad: number;
  subtotal: number;
}

export interface DetalleOperacion {
  id: number;
  tipoEfectivo: 'Moneda' | 'Billete' | 'Bolsa';
  denominacionId?: number;
  denominacionNombre?: string;
  tipoBolsaId?: number;
  tipoBolsaNombre?: string;
  valorUnitarioHistorico: number;
  cantidad: number;
  subtotal: number;
}

export interface Operacion {
  id: number;
  tipoOperacion: 'CONTEO' | 'ENTRADA' | 'SALIDA' | 'TRANSFERENCIA' | 'AJUSTE' | 'REVERSA';
  cajaOrigenId?: number;
  cajaOrigenNombre?: string;
  cajaDestinoId?: number;
  cajaDestinoNombre?: string;
  fechaOperacion: string;
  importe: number;
  concepto: string;
  descripcion: string;
  estado: 'CONFIRMADA' | 'ANULADA';
  usuarioId: number;
  usuarioNombre: string;
  fechaRegistro: string;
  operacionRelacionadaId?: number;
  observaciones?: string;
  detalles: DetalleOperacion[];
}

export interface ConteoRegistro {
  id: number;
  cajaId: number;
  cajaNombre: string;
  fechaConteo: string;
  saldoEsperado: number;
  saldoContado: number;
  diferencia: number;
  estado: string;
  usuarioId: number;
  usuarioNombre: string;
  observaciones?: string;
  totalMonedas: number;
  totalBilletes: number;
  totalBolsas: number;
  desgloseJson: string;
}

export interface GraficaDistribucionItem {
  nombre: string;
  saldo: number;
  porcentaje: number;
}

export interface DashboardSummary {
  saldoTotal: number;
  totalCajas: number;
  cajasActivas: number;
  totalEntradas: number;
  totalSalidas: number;
  totalTransferencias: number;
  ultimoConteoGeneral?: string;
  cajasPendientesVerificacion: number;
  cajas: Caja[];
  ultimasOperaciones: Operacion[];
  distribucionCajas: GraficaDistribucionItem[];
}

export interface RespaldoInfo {
  nombreArchivo: string;
  tamanoBytes: number;
  fechaCreacion: string;
}

// --- MÓDULO VENTAS ---
export interface ProductoVendidoResumen {
  productoId?: number | null;
  productoNombre: string;
  cantidadTotal: number;
}

export interface VentaResumen {
  id: number;
  nombre: string;
  fechaVenta: string;
  estado: 'ABIERTA' | 'CERRADA';
  fechaCreacion: string;
  creadoPor: string;
  fechaCierre?: string;
  cerradoPor?: string;
  totalPedidos: number;
  pedidosPendientes: number;
  pedidosEntregados: number;
  pedidosCancelados: number;
  totalVendido: number;
  totalEfectivo: number;
  totalTransferencia: number;
  totalPendientePago: number;
  entradaEfectivoOperacionId?: number;
  entradaTransferenciaOperacionId?: number;
  productosVendidos?: ProductoVendidoResumen[];
}

export interface VentaPresentacion {
  id: number;
  ventaProductoId: number;
  nombre: string;
  precio: number;
  orden: number;
}

export interface VentaProducto {
  id: number;
  ventaId: number;
  nombre: string;
  descripcion?: string;
  orden: number;
  presentaciones: VentaPresentacion[];
}

export interface PedidoDetalle {
  id: number;
  pedidoId: number;
  ventaPresentacionId?: number;
  productoNombre: string;
  presentacionNombre: string;
  cantidad: number;
  precioUnitario: number;
  subtotal: number;
}

export interface PedidoPago {
  id: number;
  pedidoId: number;
  metodoPago: 'EFECTIVO' | 'TRANSFERENCIA' | 'PENDIENTE';
  importe: number;
  referencia?: string;
  fechaPago: string;
}

export interface Pedido {
  id: number;
  ventaId: number;
  folio: number;
  nombreCliente?: string;
  fechaHora: string;
  totalPedido: number;
  estadoEntrega: 'PENDIENTE' | 'ENTREGADO' | 'CANCELADO';
  estadoPago: 'PAGADO' | 'PARCIAL' | 'PENDIENTE';
  observaciones?: string;
  registradoPor: string;
  detalles: PedidoDetalle[];
  pagos: PedidoPago[];
}

export interface VentaMetricas {
  totalPedidos: number;
  pedidosPendientes: number;
  pedidosEntregados: number;
  pedidosCancelados: number;
  totalVendido: number;
  totalEfectivo: number;
  totalTransferencia: number;
  totalPendientePago: number;
  productosVendidos?: ProductoVendidoResumen[];
}

export interface VentaDetalle {
  id: number;
  nombre: string;
  fechaVenta: string;
  estado: 'ABIERTA' | 'CERRADA';
  fechaCreacion: string;
  creadoPor: string;
  fechaCierre?: string;
  cerradoPor?: string;
  entradaEfectivoOperacionId?: number;
  entradaTransferenciaOperacionId?: number;
  totalEfectivoIngresado: number;
  totalTransferenciaIngresado: number;
  metricas: VentaMetricas;
  productos: VentaProducto[];
  pedidos: Pedido[];
}

export interface RealizarEntradaVentaResult {
  exito: boolean;
  mensaje: string;
  operacionEfectivoId?: number;
  importeEfectivo: number;
  operacionTransferenciaId?: number;
  importeTransferencia: number;
}

// --- MÓDULO ÁREAS E INVENTARIOS ---
export interface AreaIntegrante {
  id: number;
  usuarioId: number;
  usuarioNombre: string;
  usuarioUserName: string;
  fechaAsignacion: string;
}

export interface Area {
  id: number;
  nombre: string;
  descripcion?: string;
  activa: boolean;
  coordinadorId?: number | null;
  coordinadorNombre?: string | null;
  fechaCreacion: string;
  integrantes: AreaIntegrante[];
}

export interface UsuarioDisponible {
  id: number;
  nombre: string;
  userName: string;
  rol: string;
  roles?: string[];
  areaActualId?: number | null;
  areaActualNombre?: string | null;
}

export interface MiAreaInfo {
  areaId: number | null;
  areaNombre: string | null;
  esCoordinador?: boolean;
}

export interface ProductoInventario {
  id: number;
  areaId: number;
  nombre: string;
  unidadMedida: string;
  cantidadActual: number;
  activo: boolean;
  fechaCreacion: string;
}

export interface InventarioResumen {
  id: number;
  areaId: number;
  areaNombre: string;
  fechaInventario: string;
  fechaRegistro: string;
  usuarioNombre: string;
  observaciones?: string;
  totalProductos: number;
}

export interface InventarioItem {
  id: number;
  productoId?: number | null;
  nombreProducto: string;
  unidadMedida: string;
  cantidad: number;
}

export interface InventarioDetalle {
  id: number;
  areaId: number;
  areaNombre: string;
  fechaInventario: string;
  fechaRegistro: string;
  usuarioNombre: string;
  observaciones?: string;
  detalles: InventarioItem[];
}

export interface ImportarExcelItem {
  producto: string;
  cantidad: number;
  unidadMedida: string;
}

export interface ImportarExcelPreview {
  items: ImportarExcelItem[];
  errores: string[];
  totalValidos: number;
  totalErrores: number;
  areaNombre?: string;
}

// --- MÓDULO PRESUPUESTOS POR ÁREA ---
export interface PresupuestoAreaResumen {
  areaId: number;
  areaNombre: string;
  areaDescripcion?: string | null;
  areaActiva: boolean;
  coordinadorId?: number | null;
  coordinadorNombre?: string | null;
  totalRecibido: number;
  totalGastado: number;
  totalDevuelto: number;
  totalAjustes: number;
  saldoDisponible: number;
  ultimaActualizacion?: string | null;
  totalMovimientos: number;
}

export interface PresupuestoEvidencia {
  id: number;
  nombreArchivo: string;
  contentType: string;
  tamanoBytes?: number | null;
  almacenamiento?: string;
  fechaSubida: string;
}

export interface EvidenciaMigracionEstado {
  totalEvidencias: number;
  almacenadasEnR2: number;
  pendientesDeMigrar: number;
  conBase64AunPresente: number;
  eliminacionesPendientesR2: number;
  espacioAproximadoLiberableBytes: number;
  espacioAproximadoLiberableMb: number;
  r2Configurado: boolean;
}

export interface PresupuestoMovimientoHistorial {
  id: number;
  accion: string;
  usuarioNombre: string;
  fechaCambio: string;
  valoresAnterioresJson?: string | null;
  valoresNuevosJson?: string | null;
  detalle?: string | null;
}

export interface MovimientoPresupuesto {
  id: number;
  areaId: number;
  areaNombre: string;
  tipoMovimiento: 'ENTREGA' | 'EGRESO' | 'DEVOLUCION' | 'AJUSTE';
  estado: 'VIGENTE' | 'CANCELADO';
  importe: number;
  fechaMovimiento: string;
  concepto: string;
  descripcion?: string | null;
  cajaId?: number | null;
  cajaNombre?: string | null;
  operacionTesoreriaId?: number | null;
  usuarioId: number;
  usuarioNombre: string;
  fechaRegistro: string;
  editadoPor?: string | null;
  fechaUltimaEdicion?: string | null;
  canceladoPor?: string | null;
  fechaCancelacion?: string | null;
  motivoCancelacion?: string | null;
  evidencias: PresupuestoEvidencia[];
  historialModificaciones: PresupuestoMovimientoHistorial[];
}

export interface PresupuestoAreaDetalle {
  resumen: PresupuestoAreaResumen;
  movimientos: MovimientoPresupuesto[];
}

// ─── Módulo Deudas y Eventos ──────────────────────────────────────────────────

export interface ActividadDeuda {
  id: number;
  nombre: string;
  importe: number;
  fechaActividad: string;
  descripcion?: string | null;
  activa: boolean;
  creadoPor: string;
  fechaCreacion: string;
  totalAsignados: number;
  totalPendientes: number;
  totalPagados: number;
  totalNoAsistio: number;
  totalRecaudado: number;
  totalPorCobrar: number;
}

export interface UsuarioDeudaResumen {
  usuarioId: number;
  userName: string;
  nombre: string;
  rol: string;
  deudaTotal: number;
  totalPagado: number;
  actividadesPendientes: number;
  actividadesPagadas: number;
  actividadesNoAsistio: number;
  totalActividades: number;
}

export interface AsignacionDeuda {
  id: number;
  actividadDeudaId: number;
  actividadNombre: string;
  fechaActividad: string;
  actividadDescripcion?: string | null;
  importeOriginal: number;
  usuarioId: number;
  usuarioNombre: string;
  estado: 'PENDIENTE' | 'PAGADO' | 'NO_ASISTIO';
  totalAbonado: number;
  totalAjustes: number;
  saldoPendiente: number;
  deudaCorrespondiente: number;
  formaPago?: 'EFECTIVO' | 'TRANSFERENCIA' | null;
  cajaId?: number | null;
  cajaNombre?: string | null;
  operacionTesoreriaId?: number | null;
  fechaPago?: string | null;
  registradoPagoPor?: string | null;
  fechaAsignacion: string;
  abonos?: HistorialPagoDeuda[];
  ajustes?: AjusteDeuda[];
}

export interface AjusteDeuda {
  id: number;
  asignacionActividadDeudaId: number;
  actividadDeudaId: number;
  actividadNombre: string;
  usuarioId: number;
  usuarioNombre: string;
  importe: number;
  tipoAjuste: 'SALDO_PREVIO' | 'PERDONAR_DEUDA' | 'CORRECCION';
  motivo: string;
  estado: 'CONFIRMADO' | 'REVERTIDO';
  fechaAjuste: string;
  registradoPor: string;
  fechaReversion?: string | null;
  revertidoPor?: string | null;
  motivoReversion?: string | null;
}

export interface UsuarioDeudaDetalle {
  resumen: UsuarioDeudaResumen;
  actividades: AsignacionDeuda[];
}

export interface DeudasResumenGlobal {
  totalDeudaPendiente: number;
  totalRecaudado: number;
  usuariosConDeuda: number;
  usuarios: UsuarioDeudaResumen[];
}

export interface HistorialPagoDeuda {
  id: number;
  asignacionActividadDeudaId: number;
  actividadDeudaId: number;
  actividadNombre: string;
  usuarioId: number;
  usuarioNombre: string;
  importe: number;
  formaPago: 'EFECTIVO' | 'TRANSFERENCIA';
  cajaId: number;
  cajaNombre: string;
  operacionTesoreriaId: number;
  operacionReversaId?: number | null;
  estado: 'CONFIRMADO' | 'REVERTIDO';
  fechaPago: string;
  registradoPor: string;
  fechaReversion?: string | null;
  revertidoPor?: string | null;
  motivoReversion?: string | null;
}

export interface EventoOmega {
  id: number;
  nombre: string;
  fechaHora: string;
  ubicacion?: string | null;
  descripcion?: string | null;
  estado: 'ACTIVO' | 'CANCELADO';
  creadoPor: string;
  fechaCreacion: string;
  canceladoPor?: string | null;
  fechaCancelacion?: string | null;
  motivoCancelacion?: string | null;
}

// ─── Reporte General por Periodo (.docx / .pptx) ─────────────────────────────

export interface ReporteGeneralPeriodo {
  fechaInicio: string;
  fechaFin: string;
  fechaGeneracion: string;
  generadoPor: string;
  resumenGeneral: {
    actividadesRealizadas: number;
    eventosRealizados: number;
    ingresosPeriodo: number;
    egresosPeriodo: number;
    balancePeriodo: number;
    totalVentas: number;
    totalVendidoVentas: number;
    totalRecibidoVentas: number;
    saldoPendienteVentas: number;
    saldoActualCombinadoCajas: number;
    presupuestosAsignadosPeriodo: number;
    gastosAreasPeriodo: number;
    deudasAsignadasPeriodo: number;
    deudasPagadasPeriodo: number;
    deudasPendientesPeriodo: number;
  };
  actividadesYEventos: {
    tieneDatos: boolean;
    eventos: {
      id: number;
      nombre: string;
      fechaHora: string;
      ubicacion?: string | null;
      descripcion?: string | null;
      estado: string;
    }[];
    actividades: {
      id: number;
      nombre: string;
      fechaActividad: string;
      descripcion?: string | null;
      importePorIntegrante: number;
      participantesActivos: number;
      totalAsignado: number;
      totalRecaudado: number;
    }[];
  };
  informacionFinanciera: {
    tieneDatos: boolean;
    ingresosPeriodo: number;
    egresosPeriodo: number;
    diferenciaIngresosEgresos: number;
    transferenciasInternasPeriodo: number;
    distribucionIngresos: { concepto: string; cantidadMovimientos: number; importeTotal: number }[];
    distribucionEgresos: { concepto: string; cantidadMovimientos: number; importeTotal: number }[];
    cajas: {
      id: number;
      nombre: string;
      tipo: string;
      activa: boolean;
      saldoInicialPeriodo: number;
      ingresosPeriodo: number;
      egresosPeriodo: number;
      transferenciasRecibidasPeriodo: number;
      transferenciasEnviadasPeriodo: number;
      saldoFinalPeriodo: number;
      saldoActual: number;
    }[];
    totalesCajas: {
      totalIngresosCajas: number;
      totalEgresosCajas: number;
      totalTransferenciasInternas: number;
      saldoInicialCombinado: number;
      saldoFinalCombinado: number;
      saldoActualCombinado: number;
    };
  };
  ventas: {
    tieneDatos: boolean;
    totalVentas: number;
    ventasPagadasCompletas: number;
    ventasConSaldoPendiente: number;
    importeTotalVendido: number;
    totalRecibidoEfectivo: number;
    totalRecibidoTransferencia: number;
    totalRecibidoReal: number;
    totalEfectivoIngresadoCajas: number;
    totalTransferenciaIngresadaCajas: number;
    totalIngresadoCajas: number;
    saldoPendienteCobro: number;
    detalleVentas: {
      id: number;
      nombre: string;
      fechaVenta: string;
      estado: string;
      totalVendido: number;
      efectivoCobrado: number;
      transferenciaCobrada: number;
      importeRecibido: number;
      saldoPendiente: number;
    }[];
    productosMasVendidos: {
      productoNombre: string;
      cantidadVendida: number;
      importeTotalGenerado: number;
    }[];
  };
  presupuestosYAreas: {
    tieneDatos: boolean;
    totalAsignadoPeriodo: number;
    totalGastadoPeriodo: number;
    totalDevueltoPeriodo: number;
    saldoDisponibleCombinado: number;
    areas: {
      areaId: number;
      areaNombre: string;
      presupuestoAsignadoPeriodo: number;
      gastosPeriodo: number;
      devolucionesPeriodo: number;
      ajustesPeriodo: number;
      saldoDisponibleActual: number;
      cantidadMovimientosPeriodo: number;
    }[];
  };
  deudas: {
    tieneDatos: boolean;
    importeAsignadoPeriodo: number;
    importePagadoPeriodo: number;
    importeAjustadoPeriodo: number;
    importePendientePeriodo: number;
    deudasLiquidadas: number;
    deudasPendientes: number;
    actividadesConPendientes: number;
    detallePorActividad: {
      actividadId: number;
      nombreActividad: string;
      fechaActividad: string;
      importeAsignado: number;
      totalPagado: number;
      totalAjustado: number;
      saldoPendiente: number;
      estadoGeneral: string;
      integrantesPagados: number;
      integrantesPendientes: number;
    }[];
  };
  conclusiones: string[];
}

// ─── Módulo Seguimiento de Retiros y Actividades ──────────────────────────────

export interface SeguimientoResumen {
  id: number;
  nombre: string;
  actividadDeudaId: number;
  actividadDeudaNombre: string;
  cuota: number;
  googleSheetsUrl?: string | null;
  estado: 'ABIERTO' | 'CERRADO';
  creadoPor: string;
  fechaCreacion: string;
  ultimaSincronizacion?: string | null;
  cerradoPor?: string | null;
  fechaCierre?: string | null;
  totalParticipantes: number;
  participantesOmega: number;
  participantesExternos: number;
  cantidadPagosSeguimiento: number;
  montoPagosSeguimiento: number;
  totalPagosRegistrados: number;
  totalPendientePago: number;
  asistentes: number;
  noAsistentes: number;
  asistenciasPendientes: number;
}

export interface SeguimientoParticipante {
  id: number;
  seguimientoRetiroId: number;
  nombreCompleto: string;
  nombreExcel?: string | null;
  usuarioId?: number | null;
  usuarioNombre?: string | null;
  usuarioUserName?: string | null;
  asignacionActividadDeudaId?: number | null;
  origen: 'OMEGA' | 'EXCEL_EXTERNO' | 'OMEGA_VINCULADO';
  esOmega: boolean;
  cuota: number;
  totalPagado: number;
  totalAjustado: number;
  saldoPendiente: number;
  estadoPago: 'PAGADO' | 'PARCIAL' | 'PENDIENTE' | 'NO_APLICA' | 'PAGADO_NO_ASISTIO';
  estadoAsistencia: 'PENDIENTE' | 'ASISTIO' | 'NO_ASISTIO';
  fechaAsistencia?: string | null;
  asistenciaRegistradaPor?: string | null;
  posibleCoincidenciaParticipanteId?: number | null;
  posibleCoincidenciaNombre?: string | null;
  esPosibleMarcaTemporal?: boolean;
}

export interface SeguimientoPago {
  id: number;
  participanteId: number;
  participanteNombre: string;
  esExterno: boolean;
  importe: number;
  formaPago: 'EFECTIVO' | 'TRANSFERENCIA';
  cajaId: number;
  cajaNombre: string;
  fechaPago: string;
  registradoPor: string;
  operacionTesoreriaId: number;
  historialPagoDeudaId?: number | null;
  estado: string;
}

export interface SeguimientoHistorial {
  id: number;
  participanteId?: number | null;
  tipoEvento: string;
  descripcion: string;
  usuarioNombre: string;
  fechaEvento: string;
}

export interface SeguimientoDetalle {
  resumen: SeguimientoResumen;
  participantes: SeguimientoParticipante[];
  pagos: SeguimientoPago[];
  historial: SeguimientoHistorial[];
}

export interface SincronizarSeguimientoResult {
  totalLeidosExcel: number;
  agregadosNuevos: number;
  yaExistentesOmitidos: number;
  posiblesCoincidenciasDetectadas: number;
  fechaSincronizacion: string;
  mensaje: string;
}

export interface ActividadDeudaSelectorItem {
  id: number;
  nombre: string;
  importe: number;
  fechaActividad: string;
  descripcion?: string | null;
}

export interface UsuarioOmegaDisponible {
  usuarioId: number;
  nombreCompleto: string;
  userName: string;
  rol: string;
  yaEnSeguimiento: boolean;
}

// ─── Módulo Recordatorios, Campanita y Push ───────────────────────────────────

export interface RecordatorioItem {
  id: number;
  nombre: string;
  descripcion?: string | null;
  tipoRecordatorio: string;
  frecuencia: string;
  diaSemana: number;
  diaSemanaNombre: string;
  horaEnvio: string;
  zonaHoraria: string;
  enviarPush: boolean;
  enviarCampanita: boolean;
  tituloNotificacion: string;
  mensajeNotificacion: string;
  activo: boolean;
  ultimoEnvioUtc?: string | null;
  proximoEnvioUtc?: string | null;
  proximoEnvioLocalTexto: string;
  creadoPor: string;
  fechaCreacion: string;
}

export interface RecordatoriosResumenResponse {
  total: number;
  activos: number;
  pausados: number;
  recordatorios: RecordatorioItem[];
}

export interface RecordatorioDestinatarioLog {
  usuarioId: number;
  nombre: string;
  campanitaEnviada: boolean;
  pushEnviado: boolean;
  error?: string | null;
}

export interface RecordatorioEjecucion {
  id: number;
  recordatorioId: number;
  recordatorioNombre: string;
  claveEjecucion: string;
  fechaEjecucionUtc: string;
  fechaProgramadaLocal: string;
  totalDestinatarios: number;
  enviadasCorrectamente: number;
  fallidas: number;
  canalesUtilizados: string;
  estado: 'COMPLETADO' | 'CON_ERRORES' | 'SIN_DESTINATARIOS';
  destinatarios: RecordatorioDestinatarioLog[];
  errores: string[];
}

export interface NotificacionUsuario {
  id: number;
  titulo: string;
  mensaje: string;
  tipo: string;
  rutaDestino: string;
  leida: boolean;
  fechaCreacion: string;
  fechaLectura?: string | null;
}

export interface NotificacionesBandeja {
  noLeidas: number;
  notificaciones: NotificacionUsuario[];
}

export interface PushDispositivo {
  id: number;
  plataforma: string;
  navegador: string;
  proveedorPush: string;
  esDispositivoActual: boolean;
  activa: boolean;
  fechaCreacion: string;
  ultimoEnvioUtc?: string | null;
  ultimoError?: string | null;
}

export interface PushEstadoUsuario {
  suscritoEnEsteDispositivo: boolean;
  dispositivosActivos: number;
  publicKey: string;
  dispositivos?: PushDispositivo[];
}

export interface PushDiagnosticoEnvio {
  dispositivoId: number;
  proveedorPush: string;
  diagnosticId: string;
  aceptadaPorServicioPush: boolean;
  httpStatusCode?: number | null;
  detalleError?: string | null;
  fechaEnvioUtc: string;
}
