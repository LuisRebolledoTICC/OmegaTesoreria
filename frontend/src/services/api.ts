import {
  User,
  RolPersonalizado,
  LoginResponse,
  Caja,
  Denominacion,
  TipoBolsa,
  ConteoItem,
  ConteoRegistro,
  Operacion,
  DashboardSummary,
  RespaldoInfo,
  VentaResumen,
  VentaDetalle,
  VentaProducto,
  Pedido,
  RealizarEntradaVentaResult,
  Area,
  UsuarioDisponible,
  MiAreaInfo,
  ProductoInventario,
  InventarioResumen,
  InventarioDetalle,
  ImportarExcelPreview,
  ImportarExcelItem,
  PresupuestoAreaResumen,
  PresupuestoAreaDetalle,
  MovimientoPresupuesto,
  PresupuestoEvidencia,
  EvidenciaMigracionEstado,
  ActividadDeuda,
  AsignacionDeuda,
  UsuarioDeudaDetalle,
  DeudasResumenGlobal,
  HistorialPagoDeuda,
  AjusteDeuda,
  EventoOmega,
  ReporteGeneralPeriodo,
  SeguimientoResumen,
  SeguimientoDetalle,
  SincronizarSeguimientoResult,
  ActividadDeudaSelectorItem,
  UsuarioOmegaDisponible,
  RecordatoriosResumenResponse,
  RecordatorioItem,
  RecordatorioEjecucion,
  NotificacionesBandeja,
  PushEstadoUsuario,
  PushDiagnosticoEnvio
} from '../types';

// Detect host for optional VITE_API_URL, Vite Dev (LAN/Localhost) and Embedded Production mode (Render)
const envApiUrl = (import.meta.env.VITE_API_URL as string | undefined)?.trim();
const isViteDev = window.location.port === '5173';
const host = window.location.hostname || 'localhost';
const API_BASE_URL = envApiUrl
  ? envApiUrl.replace(/\/+$/, '')
  : isViteDev
  ? `http://${host}:5000/api`
  : '/api';

const DEFAULT_REQUEST_TIMEOUT_MS = 30_000;

function getHeaders(isJson = true): HeadersInit {
  const token = localStorage.getItem('omega_token');
  const headers: Record<string, string> = {};
  if (isJson) {
    headers['Content-Type'] = 'application/json';
  }
  if (token) {
    headers['Authorization'] = `Bearer ${token}`;
  }
  return headers;
}

async function apiFetch(input: RequestInfo | URL, init?: RequestInit): Promise<Response> {
  if (typeof navigator !== 'undefined' && !navigator.onLine) {
    throw new Error('Sin conexión a internet. Verifica tu red e intenta nuevamente; la operación no salió del dispositivo.');
  }

  const controller = new AbortController();
  const timeoutId = window.setTimeout(() => controller.abort(), DEFAULT_REQUEST_TIMEOUT_MS);

  try {
    return await window.fetch(input, {
      ...init,
      signal: init?.signal ?? controller.signal,
    });
  } catch (err: unknown) {
    if (err instanceof DOMException && err.name === 'AbortError') {
      throw new Error(
        'Tiempo de espera agotado al conectar con el servidor. Verifica en pantalla si la operación se registró antes de reintentar.'
      );
    }
    throw new Error(
      'No se pudo establecer comunicación con el servidor de Omega (error de red o CORS). Si estabas registrando una operación, verifica primero antes de reintentar.'
    );
  } finally {
    window.clearTimeout(timeoutId);
  }
}

async function handleResponse<T>(res: Response): Promise<T> {
  if (!res.ok) {
    let serverMessage: string | undefined;
    try {
      const err = await res.json();
      if (err && typeof err.message === 'string' && err.message.trim()) {
        serverMessage = err.message.trim();
      }
    } catch {
      // Sin cuerpo JSON válido
    }

    if (res.status === 401) {
      throw new Error(serverMessage || 'Credenciales incorrectas o sesión expirada.');
    }
    if (res.status === 403) {
      throw new Error(serverMessage || 'No tienes permisos suficientes para realizar esta acción.');
    }
    if (res.status >= 500) {
      throw new Error(serverMessage || `Error interno del servidor de Omega (HTTP ${res.status}). Intenta nuevamente más tarde.`);
    }

    throw new Error(serverMessage || `Error en la solicitud (HTTP ${res.status}).`);
  }
  return res.json();
}

export function sortCajasAlfabeticamente<T extends { nombre: string; id?: number }>(cajas: T[]): T[] {
  return [...cajas].sort((a, b) => {
    const baseCmp = (a.nombre || '').trim().localeCompare((b.nombre || '').trim(), 'es', {
      sensitivity: 'base',
      numeric: true,
    });
    if (baseCmp !== 0) return baseCmp;
    const exactCmp = (a.nombre || '').trim().localeCompare((b.nombre || '').trim(), 'es');
    if (exactCmp !== 0) return exactCmp;
    return (a.id ?? 0) - (b.id ?? 0);
  });
}

export const api = {
  // Auth
  async login(userName: string, password: string):Promise<LoginResponse> {
    const res = await apiFetch(`${API_BASE_URL}/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ userName, password }),
    });
    return handleResponse<LoginResponse>(res);
  },

  async getUsers(): Promise<User[]> {
    const res = await apiFetch(`${API_BASE_URL}/auth/users`, { headers: getHeaders() });
    return handleResponse<User[]>(res);
  },

  async createUser(data: { userName: string; password: string; nombre: string; rol: string; roles?: string[] }): Promise<User> {
    const res = await apiFetch(`${API_BASE_URL}/auth/users`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<User>(res);
  },

  async updateUser(id: number, data: { nombre: string; rol: string; activo: boolean; newPassword?: string; userName?: string; roles?: string[] }): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/auth/users/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    await handleResponse(res);
  },

  async deleteUser(id: number): Promise<{ message: string }> {
    const res = await apiFetch(`${API_BASE_URL}/auth/users/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    return handleResponse<{ message: string }>(res);
  },

  async getPerfil(): Promise<User> {
    const res = await apiFetch(`${API_BASE_URL}/auth/perfil`, { headers: getHeaders() });
    return handleResponse<User>(res);
  },

  async updatePerfil(data: { nombre: string; userName: string; passwordActual?: string; nuevaPassword?: string }): Promise<LoginResponse> {
    const res = await apiFetch(`${API_BASE_URL}/auth/perfil`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<LoginResponse>(res);
  },

  async toggleUserStatus(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/auth/users/${id}/toggle-status`, {
      method: 'PATCH',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  // Roles
  async getRoles(): Promise<RolPersonalizado[]> {
    const res = await apiFetch(`${API_BASE_URL}/auth/roles`, { headers: getHeaders() });
    return handleResponse<RolPersonalizado[]>(res);
  },

  async createRol(data: { nombre: string; descripcion: string; modulosPermitidos: string[] }): Promise<RolPersonalizado> {
    const res = await apiFetch(`${API_BASE_URL}/auth/roles`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<RolPersonalizado>(res);
  },

  async updateRol(id: number, data: { nombre: string; descripcion: string; modulosPermitidos: string[] }): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/auth/roles/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    await handleResponse(res);
  },

  async deleteRol(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/auth/roles/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  // Dashboard
  async getDashboardSummary(): Promise<DashboardSummary> {
    const res = await apiFetch(`${API_BASE_URL}/dashboard`, { headers: getHeaders() });
    const data = await handleResponse<DashboardSummary>(res);
    return {
      ...data,
      cajas: sortCajasAlfabeticamente(data.cajas || []),
    };
  },

  // Cajas
  async getCajas(includeInactive = false): Promise<Caja[]> {
    const res = await apiFetch(`${API_BASE_URL}/cajas?includeInactive=${includeInactive}`, {
      headers: getHeaders(),
    });
    const list = await handleResponse<Caja[]>(res);
    return sortCajasAlfabeticamente(list);
  },

  async getCajaById(id: number): Promise<Caja> {
    const res = await apiFetch(`${API_BASE_URL}/cajas/${id}`, { headers: getHeaders() });
    return handleResponse<Caja>(res);
  },

  async createCaja(data: { nombre: string; descripcion: string; finalidad: string; saldoInicial: number; tipo?: string }): Promise<Caja> {
    const res = await apiFetch(`${API_BASE_URL}/cajas`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Caja>(res);
  },

  async updateCaja(id: number, data: { nombre: string; descripcion?: string; finalidad?: string }): Promise<{ message: string }> {
    const res = await apiFetch(`${API_BASE_URL}/cajas/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<{ message: string }>(res);
  },

  async toggleCajaStatus(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/cajas/${id}/toggle-status`, {
      method: 'PATCH',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async deleteCaja(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/cajas/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  // Catalogos
  async getDenominaciones(): Promise<Denominacion[]> {
    const res = await apiFetch(`${API_BASE_URL}/catalogos/denominaciones`, { headers: getHeaders() });
    return handleResponse<Denominacion[]>(res);
  },

  async getTiposBolsas(cajaId?: number): Promise<TipoBolsa[]> {
    const url = cajaId ? `${API_BASE_URL}/catalogos/tipos-bolsas?cajaId=${cajaId}` : `${API_BASE_URL}/catalogos/tipos-bolsas`;
    const res = await apiFetch(url, { headers: getHeaders() });
    return handleResponse<TipoBolsa[]>(res);
  },

  async createTipoBolsa(data: { nombre: string; descripcion: string; valorUnitario: number; denominacionAsociadaId?: number | null; cajaId?: number | null }): Promise<TipoBolsa> {
    const res = await apiFetch(`${API_BASE_URL}/catalogos/tipos-bolsas`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<TipoBolsa>(res);
  },

  async updateTipoBolsa(id: number, data: { nombre: string; descripcion: string; valorUnitario: number; denominacionAsociadaId?: number | null; cajaId?: number | null }): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/catalogos/tipos-bolsas/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<void>(res);
  },

  async deleteTipoBolsa(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/catalogos/tipos-bolsas/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    return handleResponse<void>(res);
  },

  // Conteos
  async getConteos(cajaId?: number): Promise<ConteoRegistro[]> {
    const url = cajaId ? `${API_BASE_URL}/conteos?cajaId=${cajaId}` : `${API_BASE_URL}/conteos`;
    const res = await apiFetch(url, { headers: getHeaders() });
    return handleResponse<ConteoRegistro[]>(res);
  },

  async registrarConteo(data: {
    cajaId: number;
    items: ConteoItem[];
    observaciones?: string;
    aplicarAjuste?: boolean;
    motivoAjuste?: string;
    tipoMovimientoDiferencia?: string;
    conceptoDiferencia?: string;
  }): Promise<ConteoRegistro> {
    const res = await apiFetch(`${API_BASE_URL}/conteos`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<ConteoRegistro>(res);
  },

  // Operaciones
  async getHistorial(params?: {
    fechaInicio?: string;
    fechaFin?: string;
    cajaId?: number;
    tipo?: string;
    usuario?: string;
  }): Promise<Operacion[]> {
    const query = new URLSearchParams();
    if (params?.fechaInicio) query.append('fechaInicio', params.fechaInicio);
    if (params?.fechaFin) query.append('fechaFin', params.fechaFin);
    if (params?.cajaId) query.append('cajaId', params.cajaId.toString());
    if (params?.tipo) query.append('tipo', params.tipo);
    if (params?.usuario) query.append('usuario', params.usuario);

    const res = await apiFetch(`${API_BASE_URL}/operaciones?${query.toString()}`, {
      headers: getHeaders(),
    });
    return handleResponse<Operacion[]>(res);
  },

  async registrarEntrada(data: {
    cajaId: number;
    importe: number;
    concepto: string;
    descripcion: string;
    observaciones?: string;
    desglose?: { tipoEfectivo: string; denominacionId?: number; tipoBolsaId?: number; cantidad: number }[];
  }): Promise<Operacion> {
    const res = await apiFetch(`${API_BASE_URL}/operaciones/entrada`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Operacion>(res);
  },

  async registrarSalida(data: {
    cajaId: number;
    importe: number;
    concepto: string;
    descripcion: string;
    observaciones?: string;
    desglose?: { tipoEfectivo: string; denominacionId?: number; tipoBolsaId?: number; cantidad: number }[];
  }): Promise<Operacion> {
    const res = await apiFetch(`${API_BASE_URL}/operaciones/salida`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Operacion>(res);
  },

  async registrarTransferencia(data: {
    cajaOrigenId: number;
    cajaDestinoId: number;
    importe: number;
    observaciones?: string;
    desglose?: { tipoEfectivo: string; denominacionId?: number; tipoBolsaId?: number; cantidad: number }[];
  }): Promise<Operacion> {
    const res = await apiFetch(`${API_BASE_URL}/operaciones/transferencia`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Operacion>(res);
  },

  async anularOperacion(id: number, motivo: string): Promise<Operacion> {
    const res = await apiFetch(`${API_BASE_URL}/operaciones/${id}/anular`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ motivo }),
    });
    return handleResponse<Operacion>(res);
  },

  async editarOperacion(id: number, data: {
    importe: number;
    concepto: string;
    descripcion?: string;
    observaciones?: string;
    fechaOperacion?: string;
  }): Promise<Operacion> {
    const res = await apiFetch(`${API_BASE_URL}/operaciones/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Operacion>(res);
  },

  // Respaldos
  async getRespaldos(): Promise<RespaldoInfo[]> {
    const res = await apiFetch(`${API_BASE_URL}/respaldos`, { headers: getHeaders() });
    return handleResponse<RespaldoInfo[]>(res);
  },

  async crearRespaldo(): Promise<RespaldoInfo> {
    const res = await apiFetch(`${API_BASE_URL}/respaldos/crear`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<RespaldoInfo>(res);
  },

  async restaurarRespaldo(nombreArchivo: string): Promise<{ message: string }> {
    const res = await apiFetch(`${API_BASE_URL}/respaldos/restaurar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ nombreArchivo }),
    });
    return handleResponse<{ message: string }>(res);
  },

  getDownloadBackupUrl(nombreArchivo: string): string {
    return `${API_BASE_URL}/respaldos/descargar/${encodeURIComponent(nombreArchivo)}`;
  },

  async downloadExcelReport(): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/reportes/excel/general`, {
      method: 'GET',
      headers: getHeaders(false),
    });

    if (!res.ok) {
      let errorMsg = 'No se pudo generar el reporte en Excel.';
      try {
        const err = await res.json();
        errorMsg = err.message || errorMsg;
      } catch {
        errorMsg = `Error ${res.status}: ${res.statusText}`;
      }
      throw new Error(errorMsg);
    }

    const blob = await res.blob();
    const contentDisposition = res.headers.get('Content-Disposition');
    let filename = `Omega_Tesoreria_General_${new Date().toISOString().slice(0, 10).replace(/-/g, '')}.xlsx`;
    if (contentDisposition) {
      const match = contentDisposition.match(/filename[^;=\n]*=((['"]).*?\2|[^;\n]*)/);
      if (match && match[1]) {
        filename = match[1].replace(/['"]/g, '');
      }
    }

    const downloadUrl = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = downloadUrl;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    window.URL.revokeObjectURL(downloadUrl);
  },

  // Ventas
  async getVentas(): Promise<VentaResumen[]> {
    const res = await apiFetch(`${API_BASE_URL}/ventas`, { headers: getHeaders() });
    return handleResponse<VentaResumen[]>(res);
  },

  async getVentaById(id: number): Promise<VentaDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${id}`, { headers: getHeaders() });
    return handleResponse<VentaDetalle>(res);
  },

  async createVenta(data: { nombre: string; fechaVenta: string }): Promise<VentaResumen> {
    const res = await apiFetch(`${API_BASE_URL}/ventas`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<VentaResumen>(res);
  },

  async updateVenta(id: number, data: { nombre: string; fechaVenta: string }): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    await handleResponse(res);
  },

  async deleteVenta(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async saveProducto(
    ventaId: number,
    productoId: number | null,
    data: { nombre: string; descripcion?: string; orden: number; presentaciones: { id?: number; nombre: string; precio: number; orden: number }[] }
  ): Promise<VentaProducto> {
    const url = productoId ? `${API_BASE_URL}/ventas/${ventaId}/productos?productoId=${productoId}` : `${API_BASE_URL}/ventas/${ventaId}/productos`;
    const res = await apiFetch(url, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<VentaProducto>(res);
  },

  async deleteProducto(ventaId: number, productoId: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/productos/${productoId}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async createPedido(
    ventaId: number,
    data: {
      nombreCliente?: string;
      observaciones?: string;
      estadoEntrega: string;
      items: { ventaPresentacionId: number; cantidad: number }[];
      pagos: { metodoPago: string; importe: number; referencia?: string }[];
    }
  ): Promise<Pedido> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/pedidos`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Pedido>(res);
  },

  async updatePedido(
    ventaId: number,
    pedidoId: number,
    data: {
      nombreCliente?: string;
      observaciones?: string;
      estadoEntrega: string;
      items: { ventaPresentacionId: number; cantidad: number }[];
      pagos: { metodoPago: string; importe: number; referencia?: string }[];
    }
  ): Promise<Pedido> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/pedidos/${pedidoId}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<Pedido>(res);
  },

  async updateEstadoEntrega(ventaId: number, pedidoId: number, estadoEntrega: string): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/pedidos/${pedidoId}/estado-entrega`, {
      method: 'PATCH',
      headers: getHeaders(),
      body: JSON.stringify({ estadoEntrega }),
    });
    await handleResponse(res);
  },

  async updateMetodoPagoRapido(ventaId: number, pedidoId: number, metodoPago: 'PENDIENTE' | 'EFECTIVO' | 'TRANSFERENCIA'): Promise<Pedido> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/pedidos/${pedidoId}/metodo-pago`, {
      method: 'PATCH',
      headers: getHeaders(),
      body: JSON.stringify({ metodoPago }),
    });
    return handleResponse<Pedido>(res);
  },

  async cancelarPedido(ventaId: number, pedidoId: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/pedidos/${pedidoId}/cancelar`, {
      method: 'POST',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async realizarEntradaVenta(
    ventaId: number,
    data: {
      cajaEfectivoId?: number | null;
      cajaTransferenciaId?: number | null;
      registrarEfectivo: boolean;
      registrarTransferencia: boolean;
    }
  ): Promise<RealizarEntradaVentaResult> {
    const res = await apiFetch(`${API_BASE_URL}/ventas/${ventaId}/realizar-entrada`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<RealizarEntradaVentaResult>(res);
  },

  // --- ÁREAS ---
  async getAreas(): Promise<Area[]> {
    const res = await apiFetch(`${API_BASE_URL}/areas`, { headers: getHeaders() });
    return handleResponse<Area[]>(res);
  },

  async getAreaById(id: number): Promise<Area> {
    const res = await apiFetch(`${API_BASE_URL}/areas/${id}`, { headers: getHeaders() });
    return handleResponse<Area>(res);
  },

  async createArea(data: { nombre: string; descripcion?: string; coordinadorId?: number | null }): Promise<{ message: string; id: number }> {
    const res = await apiFetch(`${API_BASE_URL}/areas`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<{ message: string; id: number }>(res);
  },

  async updateArea(id: number, data: { nombre: string; descripcion?: string; activa: boolean; coordinadorId?: number | null }): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/areas/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    await handleResponse(res);
  },

  async toggleAreaStatus(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/areas/${id}/toggle-status`, {
      method: 'PATCH',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async addIntegranteArea(areaId: number, usuarioId: number, forzarCambio = false): Promise<{ message: string }> {
    const res = await apiFetch(`${API_BASE_URL}/areas/${areaId}/integrantes`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ usuarioId, forzarCambio }),
    });
    if (res.status === 409) {
      const data = await res.json();
      const err: any = new Error(data.message || 'El usuario ya pertenece a otra área.');
      err.status = 409;
      err.requiereForzar = data.requiereForzar;
      err.areaActual = data.areaActual;
      throw err;
    }
    return handleResponse<{ message: string }>(res);
  },

  async removeIntegranteArea(areaId: number, userId: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/areas/${areaId}/integrantes/${userId}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async getMiArea(): Promise<MiAreaInfo> {
    const res = await apiFetch(`${API_BASE_URL}/areas/mi-area`, { headers: getHeaders() });
    return handleResponse<MiAreaInfo>(res);
  },

  async getUsuariosDisponiblesArea(soloSinArea = false, soloOmega = false): Promise<UsuarioDisponible[]> {
    const params = new URLSearchParams();
    if (soloSinArea) params.append('soloSinArea', 'true');
    if (soloOmega) params.append('soloOmega', 'true');
    const qs = params.toString();
    const res = await apiFetch(`${API_BASE_URL}/areas/usuarios-disponibles${qs ? `?${qs}` : ''}`, { headers: getHeaders() });
    return handleResponse<UsuarioDisponible[]>(res);
  },

  async addIntegrantesAreaBatch(areaId: number, usuarioIds: number[]): Promise<{ message: string; count: number }> {
    const res = await apiFetch(`${API_BASE_URL}/areas/${areaId}/integrantes/batch`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ usuarioIds }),
    });
    return handleResponse<{ message: string; count: number }>(res);
  },

  // --- INVENTARIOS ---
  async getAreasActivasInventario(): Promise<{ id: number; nombre: string }[]> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/areas-activas`, { headers: getHeaders() });
    return handleResponse<{ id: number; nombre: string }[]>(res);
  },

  async getProductosInventario(areaId: number, search?: string): Promise<ProductoInventario[]> {
    const query = new URLSearchParams({ areaId: String(areaId) });
    if (search && search.trim()) query.append('search', search.trim());
    const res = await apiFetch(`${API_BASE_URL}/inventarios/productos?${query.toString()}`, { headers: getHeaders() });
    return handleResponse<ProductoInventario[]>(res);
  },

  async createProductoInventario(areaId: number, data: { nombre: string; unidadMedida: string; cantidadActual: number }): Promise<ProductoInventario> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/productos?areaId=${areaId}`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<ProductoInventario>(res);
  },

  async updateProductoInventario(id: number, data: { nombre: string; unidadMedida: string; cantidadActual: number }): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/productos/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    await handleResponse(res);
  },

  async deleteProductoInventario(id: number, areaId?: number): Promise<{ message: string }> {
    const qs = areaId ? `?areaId=${areaId}` : '';
    const res = await apiFetch(`${API_BASE_URL}/inventarios/productos/${id}${qs}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    return handleResponse<{ message: string }>(res);
  },

  async getUltimoInventario(areaId: number): Promise<{ existe: boolean; inventario?: InventarioDetalle; areaNombre?: string }> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/ultimo?areaId=${areaId}`, { headers: getHeaders() });
    return handleResponse<{ existe: boolean; inventario?: InventarioDetalle; areaNombre?: string }>(res);
  },

  async getHistorialInventarios(areaId: number): Promise<InventarioResumen[]> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/historial?areaId=${areaId}`, { headers: getHeaders() });
    return handleResponse<InventarioResumen[]>(res);
  },

  async getInventarioById(id: number): Promise<InventarioDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/${id}`, { headers: getHeaders() });
    return handleResponse<InventarioDetalle>(res);
  },

  async cargarInventario(areaId: number, data: { fechaInventario: string; observaciones?: string; items: ImportarExcelItem[] }): Promise<{ message: string; inventarioId: number }> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/cargar?areaId=${areaId}`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<{ message: string; inventarioId: number }>(res);
  },

  async importarExcelInventario(areaId: number, file: File): Promise<ImportarExcelPreview> {
    const formData = new FormData();
    formData.append('archivo', file);
    const res = await apiFetch(`${API_BASE_URL}/inventarios/importar-excel?areaId=${areaId}`, {
      method: 'POST',
      headers: getHeaders(false),
      body: formData,
    });
    return handleResponse<ImportarExcelPreview>(res);
  },

  async descargarPlantillaInventario(): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/inventarios/plantilla-excel`, {
      method: 'GET',
      headers: getHeaders(false),
    });
    if (!res.ok) throw new Error('No se pudo descargar la plantilla de Excel.');
    const blob = await res.blob();
    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'Plantilla_Inventario_Omega.xlsx';
    document.body.appendChild(link);
    link.click();
    link.remove();
    window.URL.revokeObjectURL(url);
  },

  async exportarInventarioExcel(params: { inventarioId?: number; areaId?: number }): Promise<void> {
    const query = new URLSearchParams();
    if (params.inventarioId) query.append('inventarioId', String(params.inventarioId));
    if (params.areaId) query.append('areaId', String(params.areaId));

    const res = await apiFetch(`${API_BASE_URL}/inventarios/exportar/excel?${query.toString()}`, {
      method: 'GET',
      headers: getHeaders(false),
    });
    if (!res.ok) {
      let msg = 'No se pudo exportar el inventario a Excel.';
      try {
        const err = await res.json();
        msg = err.message || msg;
      } catch {}
      throw new Error(msg);
    }

    const blob = await res.blob();
    const contentDisposition = res.headers.get('Content-Disposition');
    let filename = `Inventario_Omega_${new Date().toISOString().slice(0, 10).replace(/-/g, '')}.xlsx`;
    if (contentDisposition) {
      const match = contentDisposition.match(/filename[^;=\n]*=((['"]).*?\2|[^;\n]*)/);
      if (match && match[1]) filename = match[1].replace(/['"]/g, '');
    }

    const url = window.URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    window.URL.revokeObjectURL(url);
  },

  // --- PRESUPUESTOS ---
  async getPresupuestosResumen(): Promise<PresupuestoAreaResumen[]> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos`, { headers: getHeaders() });
    return handleResponse<PresupuestoAreaResumen[]>(res);
  },

  async getAreasActivasPresupuesto(): Promise<{ id: number; nombre: string }[]> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/areas-activas`, { headers: getHeaders() });
    return handleResponse<{ id: number; nombre: string }[]>(res);
  },

  async getPresupuestoDetalle(areaId: number): Promise<PresupuestoAreaDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/area/${areaId}`, { headers: getHeaders() });
    return handleResponse<PresupuestoAreaDetalle>(res);
  },

  async asignarPresupuesto(data: {
    cajaOrigenId: number;
    areaDestinoId: number;
    importe: number;
    fecha: string;
    descripcion?: string;
  }): Promise<MovimientoPresupuesto> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/asignar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<MovimientoPresupuesto>(res);
  },

  async registrarEgresoPresupuesto(data: {
    areaId: number;
    concepto: string;
    importe: number;
    fecha: string;
    descripcion?: string;
  }): Promise<MovimientoPresupuesto> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/egresos`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<MovimientoPresupuesto>(res);
  },

  async editarEgresoPresupuesto(
    id: number,
    data: {
      concepto: string;
      importe: number;
      fecha: string;
      descripcion?: string;
      conservarEvidenciaIds?: number[];
    }
  ): Promise<MovimientoPresupuesto> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/egresos/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<MovimientoPresupuesto>(res);
  },

  async subirEvidenciasPresupuesto(movimientoId: number, archivos: File[]): Promise<PresupuestoEvidencia[]> {
    const formData = new FormData();
    for (const file of archivos) {
      formData.append('archivos', file, file.name);
    }
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/egresos/${movimientoId}/evidencias`, {
      method: 'POST',
      headers: getHeaders(false),
      body: formData,
    });
    return handleResponse<PresupuestoEvidencia[]>(res);
  },

  async obtenerEvidenciaUrl(evidenciaId: number): Promise<string> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/evidencias/${evidenciaId}`, {
      headers: getHeaders(false),
    });
    if (!res.ok) {
      let msg = 'No se pudo cargar la fotografía de evidencia.';
      try {
        const body = await res.json();
        if (body?.message) msg = body.message;
      } catch { /* ignore */ }
      throw new Error(msg);
    }
    const blob = await res.blob();
    return URL.createObjectURL(blob);
  },

  async eliminarEvidenciaPresupuesto(movimientoId: number, evidenciaId: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/egresos/${movimientoId}/evidencias/${evidenciaId}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async getEstadoMigracionR2(): Promise<EvidenciaMigracionEstado> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/evidencias/estado-migracion-r2`, {
      headers: getHeaders(),
    });
    return handleResponse<EvidenciaMigracionEstado>(res);
  },

  async cancelarEgresoPresupuesto(id: number, motivo?: string): Promise<MovimientoPresupuesto> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/egresos/${id}/cancelar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ motivo }),
    });
    return handleResponse<MovimientoPresupuesto>(res);
  },

  async devolverPresupuesto(data: {
    areaOrigenId: number;
    cajaDestinoId: number;
    importe: number;
    fecha: string;
    descripcion?: string;
  }): Promise<MovimientoPresupuesto> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/devolver`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<MovimientoPresupuesto>(res);
  },

  async registrarAjustePresupuesto(data: {
    areaId: number;
    importe: number;
    fecha: string;
    motivo: string;
  }): Promise<MovimientoPresupuesto> {
    const res = await apiFetch(`${API_BASE_URL}/presupuestos/ajustes`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<MovimientoPresupuesto>(res);
  },

  // ─── Módulo Deudas ──────────────────────────────────────────────────────────
  async getMisDeudas(): Promise<UsuarioDeudaDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/mis-deudas`, { headers: getHeaders() });
    return handleResponse<UsuarioDeudaDetalle>(res);
  },

  async getDeudasResumenGlobal(): Promise<DeudasResumenGlobal> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/usuarios`, { headers: getHeaders() });
    return handleResponse<DeudasResumenGlobal>(res);
  },

  async getDeudaDetalleUsuario(usuarioId: number): Promise<UsuarioDeudaDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/usuarios/${usuarioId}`, { headers: getHeaders() });
    return handleResponse<UsuarioDeudaDetalle>(res);
  },

  async getActividadesDeuda(): Promise<ActividadDeuda[]> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/actividades`, { headers: getHeaders() });
    return handleResponse<ActividadDeuda[]>(res);
  },

  async createActividadDeuda(data: {
    nombre: string;
    importe: number;
    fechaActividad: string;
    descripcion?: string;
  }): Promise<ActividadDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/actividades`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<ActividadDeuda>(res);
  },

  async updateActividadDeuda(id: number, data: {
    nombre: string;
    importe: number;
    fechaActividad: string;
    descripcion?: string;
  }): Promise<ActividadDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/actividades/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<ActividadDeuda>(res);
  },

  async asignarFaltantesActividad(id: number): Promise<{ asignados: number; message: string }> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/actividades/${id}/asignar-faltantes`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<{ asignados: number; message: string }>(res);
  },

  async registrarPagoDeuda(asignacionId: number, data: {
    importe?: number;
    formaPago: 'EFECTIVO' | 'TRANSFERENCIA';
    cajaId: number;
    fechaPago?: string;
  }): Promise<AsignacionDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/asignaciones/${asignacionId}/pagar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<AsignacionDeuda>(res);
  },

  async cambiarEstadoDeuda(asignacionId: number, data: {
    nuevoEstado: 'PENDIENTE' | 'NO_ASISTIO';
    motivo?: string;
  }): Promise<AsignacionDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/asignaciones/${asignacionId}/estado`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<AsignacionDeuda>(res);
  },

  async revertirPagoDeuda(asignacionId: number, motivo: string, historialPagoId?: number): Promise<AsignacionDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/asignaciones/${asignacionId}/revertir-pago`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ motivo, historialPagoId }),
    });
    return handleResponse<AsignacionDeuda>(res);
  },

  async registrarAjusteDeuda(asignacionId: number, data: {
    importe: number;
    tipoAjuste: 'SALDO_PREVIO' | 'PERDONAR_DEUDA' | 'CORRECCION';
    motivo: string;
    fechaAjuste?: string;
  }): Promise<AsignacionDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/asignaciones/${asignacionId}/ajustar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<AsignacionDeuda>(res);
  },

  async revertirAjusteDeuda(ajusteId: number, motivo: string): Promise<AsignacionDeuda> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/ajustes/${ajusteId}/revertir`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ motivo }),
    });
    return handleResponse<AsignacionDeuda>(res);
  },

  async getHistorialAjustesDeuda(usuarioId?: number, actividadId?: number): Promise<AjusteDeuda[]> {
    const params = new URLSearchParams();
    if (usuarioId) params.append('usuarioId', String(usuarioId));
    if (actividadId) params.append('actividadId', String(actividadId));
    const q = params.toString() ? `?${params.toString()}` : '';
    const res = await apiFetch(`${API_BASE_URL}/deudas/ajustes/historial${q}`, { headers: getHeaders() });
    return handleResponse<AjusteDeuda[]>(res);
  },

  async getHistorialPagosDeuda(usuarioId?: number, actividadId?: number): Promise<HistorialPagoDeuda[]> {
    const params = new URLSearchParams();
    if (usuarioId) params.append('usuarioId', String(usuarioId));
    if (actividadId) params.append('actividadId', String(actividadId));
    const q = params.toString() ? `?${params.toString()}` : '';
    const res = await apiFetch(`${API_BASE_URL}/deudas/pagos/historial${q}`, { headers: getHeaders() });
    return handleResponse<HistorialPagoDeuda[]>(res);
  },

  async getMovimientosBancariosDeudas(): Promise<Operacion[]> {
    const res = await apiFetch(`${API_BASE_URL}/deudas/movimientos-bancarios`, { headers: getHeaders() });
    return handleResponse<Operacion[]>(res);
  },

  // ─── Módulo Eventos ─────────────────────────────────────────────────────────
  async getEventos(): Promise<EventoOmega[]> {
    const res = await apiFetch(`${API_BASE_URL}/eventos`, { headers: getHeaders() });
    return handleResponse<EventoOmega[]>(res);
  },

  async getProximosEventos(): Promise<EventoOmega[]> {
    const res = await apiFetch(`${API_BASE_URL}/eventos/proximos`, { headers: getHeaders() });
    return handleResponse<EventoOmega[]>(res);
  },

  async createEvento(data: {
    nombre: string;
    fechaHora: string;
    ubicacion?: string;
    descripcion?: string;
  }): Promise<EventoOmega> {
    const res = await apiFetch(`${API_BASE_URL}/eventos`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<EventoOmega>(res);
  },

  async updateEvento(id: number, data: {
    nombre: string;
    fechaHora: string;
    ubicacion?: string;
    descripcion?: string;
  }): Promise<EventoOmega> {
    const res = await apiFetch(`${API_BASE_URL}/eventos/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<EventoOmega>(res);
  },

  async cancelarEvento(id: number, motivo?: string): Promise<EventoOmega> {
    const res = await apiFetch(`${API_BASE_URL}/eventos/${id}/cancelar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ motivo }),
    });
    return handleResponse<EventoOmega>(res);
  },

  async deleteEvento(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/eventos/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async getReporteGeneralPeriodo(fechaInicio: string, fechaFin: string): Promise<ReporteGeneralPeriodo> {
    const query = new URLSearchParams({ fechaInicio, fechaFin });
    const res = await apiFetch(`${API_BASE_URL}/reportes/general-periodo?${query.toString()}`, {
      headers: getHeaders(),
    });
    return handleResponse<ReporteGeneralPeriodo>(res);
  },

  // Seguimiento de Retiros y Actividades
  async getSeguimientos(): Promise<SeguimientoResumen[]> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos`, { headers: getHeaders() });
    return handleResponse<SeguimientoResumen[]>(res);
  },

  async getActividadesDeudaParaSeguimiento(): Promise<ActividadDeudaSelectorItem[]> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/actividades-deuda`, { headers: getHeaders() });
    return handleResponse<ActividadDeudaSelectorItem[]>(res);
  },

  async getSeguimientoDetalle(id: number): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}`, { headers: getHeaders() });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async createSeguimiento(data: {
    nombre: string;
    actividadDeudaId: number;
    googleSheetsUrl?: string;
  }): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async updateSeguimiento(id: number, data: { nombre: string; googleSheetsUrl?: string }): Promise<SeguimientoResumen> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<SeguimientoResumen>(res);
  },

  async sincronizarSeguimiento(id: number, archivo?: File): Promise<SincronizarSeguimientoResult> {
    if (archivo) {
      const formData = new FormData();
      formData.append('archivo', archivo, archivo.name);
      const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}/sincronizar`, {
        method: 'POST',
        headers: getHeaders(false),
        body: formData,
      });
      return handleResponse<SincronizarSeguimientoResult>(res);
    }
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}/sincronizar`, {
      method: 'POST',
      headers: getHeaders(false),
    });
    return handleResponse<SincronizarSeguimientoResult>(res);
  },

  async relacionarParticipanteOmega(
    seguimientoId: number,
    participanteExternoId: number,
    participanteOmegaId: number
  ): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/relacionar`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ participanteExternoId, participanteOmegaId }),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async desvincularParticipanteOmega(
    seguimientoId: number,
    participanteId: number
  ): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/participantes/${participanteId}/desvincular`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async registrarPagoSeguimiento(
    seguimientoId: number,
    participanteId: number,
    data: {
      importe?: number;
      formaPago: 'EFECTIVO' | 'TRANSFERENCIA';
      cajaId: number;
      fechaPago?: string;
      idempotencyKey?: string;
    }
  ): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/participantes/${participanteId}/pagos`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async cambiarAsistenciaSeguimiento(
    seguimientoId: number,
    participanteId: number,
    estadoAsistencia: 'PENDIENTE' | 'ASISTIO' | 'NO_ASISTIO',
    motivo?: string
  ): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/participantes/${participanteId}/asistencia`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify({ estadoAsistencia, motivo }),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async cerrarSeguimiento(id: number): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}/cerrar`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async reabrirSeguimiento(id: number): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}/reabrir`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async corregirNombreParticipante(
    seguimientoId: number,
    participanteId: number,
    nombreCompleto: string
  ): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/participantes/${participanteId}/nombre`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify({ nombreCompleto }),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async getUsuariosOmegaDisponibles(seguimientoId: number): Promise<UsuarioOmegaDisponible[]> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/usuarios-omega-disponibles`, {
      headers: getHeaders(),
    });
    return handleResponse<UsuarioOmegaDisponible[]>(res);
  },

  async agregarParticipanteManual(
    seguimientoId: number,
    data: { tipo: 'OMEGA' | 'EXTERNO'; nombreCompleto?: string; usuarioId?: number }
  ): Promise<SeguimientoDetalle> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${seguimientoId}/participantes`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<SeguimientoDetalle>(res);
  },

  async eliminarSeguimiento(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/seguimientos/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  // Recordatorios
  async getRecordatorios(): Promise<RecordatoriosResumenResponse> {
    const res = await apiFetch(`${API_BASE_URL}/recordatorios`, { headers: getHeaders() });
    return handleResponse<RecordatoriosResumenResponse>(res);
  },

  async createRecordatorio(data: {
    nombre: string;
    descripcion?: string;
    tipoRecordatorio: string;
    frecuencia: string;
    diaSemana: number;
    horaEnvio: string;
    zonaHoraria: string;
    enviarPush: boolean;
    enviarCampanita: boolean;
    tituloNotificacion: string;
    mensajeNotificacion: string;
    activo?: boolean;
  }): Promise<RecordatorioItem> {
    const res = await apiFetch(`${API_BASE_URL}/recordatorios`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<RecordatorioItem>(res);
  },

  async updateRecordatorio(
    id: number,
    data: {
      nombre: string;
      descripcion?: string;
      tipoRecordatorio: string;
      frecuencia: string;
      diaSemana: number;
      horaEnvio: string;
      zonaHoraria: string;
      enviarPush: boolean;
      enviarCampanita: boolean;
      tituloNotificacion: string;
      mensajeNotificacion: string;
      activo: boolean;
    }
  ): Promise<RecordatorioItem> {
    const res = await apiFetch(`${API_BASE_URL}/recordatorios/${id}`, {
      method: 'PUT',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<RecordatorioItem>(res);
  },

  async toggleRecordatorio(id: number): Promise<RecordatorioItem> {
    const res = await apiFetch(`${API_BASE_URL}/recordatorios/${id}/toggle`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<RecordatorioItem>(res);
  },

  async deleteRecordatorio(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/recordatorios/${id}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async getHistorialRecordatorios(recordatorioId?: number): Promise<RecordatorioEjecucion[]> {
    const qs = recordatorioId ? `?recordatorioId=${recordatorioId}` : '';
    const res = await apiFetch(`${API_BASE_URL}/recordatorios/historial${qs}`, { headers: getHeaders() });
    return handleResponse<RecordatorioEjecucion[]>(res);
  },

  async ejecutarRecordatorioAhora(id: number): Promise<RecordatorioEjecucion> {
    const res = await apiFetch(`${API_BASE_URL}/recordatorios/${id}/ejecutar-ahora`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<RecordatorioEjecucion>(res);
  },

  // Campanita interna & Push
  async getMisNotificaciones(): Promise<NotificacionesBandeja> {
    const res = await apiFetch(`${API_BASE_URL}/notificaciones`, { headers: getHeaders() });
    return handleResponse<NotificacionesBandeja>(res);
  },

  async marcarNotificacionLeida(id: number): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/${id}/leer`, {
      method: 'POST',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async marcarTodasNotificacionesLeidas(): Promise<void> {
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/leer-todas`, {
      method: 'POST',
      headers: getHeaders(),
    });
    await handleResponse(res);
  },

  async getPushEstado(endpoint?: string): Promise<PushEstadoUsuario> {
    const qs = endpoint ? `?endpoint=${encodeURIComponent(endpoint)}` : '';
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/push/estado${qs}`, { headers: getHeaders() });
    return handleResponse<PushEstadoUsuario>(res);
  },

  async suscribirPush(data: { endpoint: string; p256dh: string; auth: string }): Promise<PushEstadoUsuario> {
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/push/suscribir`, {
      method: 'POST',
      headers: getHeaders(),
      body: JSON.stringify(data),
    });
    return handleResponse<PushEstadoUsuario>(res);
  },

  async desuscribirPush(endpoint?: string): Promise<PushEstadoUsuario> {
    const qs = endpoint ? `?endpoint=${encodeURIComponent(endpoint)}` : '';
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/push/desuscribir${qs}`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<PushEstadoUsuario>(res);
  },

  async desuscribirDispositivoPush(dispositivoId: number, endpointActual?: string | null): Promise<PushEstadoUsuario> {
    const qs = endpointActual ? `?endpointActual=${encodeURIComponent(endpointActual)}` : '';
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/push/dispositivos/${dispositivoId}${qs}`, {
      method: 'DELETE',
      headers: getHeaders(),
    });
    return handleResponse<PushEstadoUsuario>(res);
  },

  async enviarPruebaPush(dispositivoId?: number, endpointActual?: string | null): Promise<PushDiagnosticoEnvio> {
    const params = new URLSearchParams();
    if (dispositivoId !== undefined) params.set('dispositivoId', String(dispositivoId));
    if (endpointActual) params.set('endpointActual', endpointActual);
    const qs = params.toString() ? `?${params.toString()}` : '';
    const res = await apiFetch(`${API_BASE_URL}/notificaciones/push/prueba${qs}`, {
      method: 'POST',
      headers: getHeaders(),
    });
    return handleResponse<PushDiagnosticoEnvio>(res);
  }
};
