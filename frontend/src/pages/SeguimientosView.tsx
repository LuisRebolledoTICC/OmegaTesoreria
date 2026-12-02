import React, { useEffect, useMemo, useState } from 'react';
import {
  ClipboardCheck,
  Plus,
  RefreshCw,
  Link2,
  CreditCard,
  CheckCircle2,
  XCircle,
  Clock,
  Users,
  Search,
  Lock,
  Unlock,
  ArrowLeft,
  AlertCircle,
  FileSpreadsheet,
  History,
  X,
  UserCheck,
  UserPlus,
  Upload,
  Trash2,
  Pencil
} from 'lucide-react';
import {
  ActividadDeudaSelectorItem,
  Caja,
  SeguimientoDetalle,
  SeguimientoParticipante,
  SeguimientoResumen,
  UsuarioOmegaDisponible
} from '../types';
import { api } from '../services/api';
import { useAuth } from '../context/AuthContext';

interface SeguimientosViewProps {
  cajas: Caja[];
  onBalanceChanged: () => void;
}

export const SeguimientosView: React.FC<SeguimientosViewProps> = ({ cajas, onBalanceChanged }) => {
  const { isAdmin, canAccessModule } = useAuth();

  const canCrear = isAdmin || canAccessModule('seguimientos_crear');
  const canSincronizar = isAdmin || canAccessModule('seguimientos_sincronizar') || canCrear;
  const canVincular = isAdmin || canAccessModule('seguimientos_vincular');
  const canPagar = isAdmin || canAccessModule('seguimientos_pagos_registrar');
  const canAsistencia = isAdmin || canAccessModule('seguimientos_asistencia_editar');
  const canCerrar = isAdmin || canAccessModule('seguimientos_cerrar');
  const canEliminar = isAdmin || canAccessModule('seguimientos_eliminar');

  const [seguimientos, setSeguimientos] = useState<SeguimientoResumen[]>([]);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [detalle, setDetalle] = useState<SeguimientoDetalle | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadingDetalle, setLoadingDetalle] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  // Filtros detalle
  const [innerTab, setInnerTab] = useState<'participantes' | 'pagos' | 'historial'>('participantes');
  const [search, setSearch] = useState('');
  const [filterTipo, setFilterTipo] = useState<'TODOS' | 'OMEGA' | 'EXTERNO' | 'COINCIDENCIAS'>('TODOS');
  const [filterEstado, setFilterEstado] = useState<'TODOS' | 'PENDIENTE_PAGO' | 'PENDIENTE_ASIST' | 'ASISTIO' | 'NO_ASISTIO'>('TODOS');

  // Modal Crear / Editar seguimiento
  const [showCreateModal, setShowCreateModal] = useState(false);
  const [editingResumen, setEditingResumen] = useState<SeguimientoResumen | null>(null);
  const [actividadesDeuda, setActividadesDeuda] = useState<ActividadDeudaSelectorItem[]>([]);
  const [formNombre, setFormNombre] = useState('');
  const [formActividadId, setFormActividadId] = useState<number>(0);
  const [formSheetsUrl, setFormSheetsUrl] = useState('');
  const [savingForm, setSavingForm] = useState(false);

  // Modal Sincronizar Excel / Sheets
  const [showSyncModal, setShowSyncModal] = useState(false);
  const [syncFile, setSyncFile] = useState<File | null>(null);
  const [syncing, setSyncing] = useState(false);

  // Modal Relacionar con Omega (tabla con búsqueda, selección única y paginación)
  const [linkTarget, setLinkTarget] = useState<SeguimientoParticipante | null>(null);
  const [linkOmegaId, setLinkOmegaId] = useState<number>(0);
  const [omegaSearch, setOmegaSearch] = useState('');
  const [omegaPage, setOmegaPage] = useState(1);
  const [linking, setLinking] = useState(false);

  // Modal Registrar Pago
  const [payTarget, setPayTarget] = useState<SeguimientoParticipante | null>(null);
  const [payForma, setPayForma] = useState<'EFECTIVO' | 'TRANSFERENCIA'>('EFECTIVO');
  const [payCajaId, setPayCajaId] = useState<number>(0);
  const [payImporte, setPayImporte] = useState('');
  const [payFecha, setPayFecha] = useState(() => new Date().toISOString().slice(0, 10));
  const [payIdempotencyKey, setPayIdempotencyKey] = useState('');
  const [paying, setPaying] = useState(false);

  // Busy state asistencia / cierre / eliminar / corregir nombre
  const [busyParticipanteId, setBusyParticipanteId] = useState<number | null>(null);
  const [closingOrOpening, setClosingOrOpening] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState<SeguimientoResumen | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [editNameTarget, setEditNameTarget] = useState<SeguimientoParticipante | null>(null);
  const [editNameValue, setEditNameValue] = useState('');
  const [savingName, setSavingName] = useState(false);

  // Modal Agregar Participante Manual
  const [showAddPartModal, setShowAddPartModal] = useState(false);
  const [addPartTipo, setAddPartTipo] = useState<'EXTERNO' | 'OMEGA'>('EXTERNO');
  const [addPartNombre, setAddPartNombre] = useState('');
  const [addPartUsuarios, setAddPartUsuarios] = useState<UsuarioOmegaDisponible[]>([]);
  const [addPartSearch, setAddPartSearch] = useState('');
  const [addPartPage, setAddPartPage] = useState(1);
  const [addPartUsuarioId, setAddPartUsuarioId] = useState<number>(0);
  const [addingPart, setAddingPart] = useState(false);

  const showToast = (msg: string) => {
    setToast(msg);
    window.setTimeout(() => setToast(null), 4500);
  };

  const formatMoney = (val: number) =>
    new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' }).format(val);

  const loadSeguimientos = async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await api.getSeguimientos();
      setSeguimientos(data);
    } catch (err: any) {
      setError(err.message || 'Error al cargar los seguimientos.');
    } finally {
      setLoading(false);
    }
  };

  const loadDetalle = async (id: number) => {
    setLoadingDetalle(true);
    setError(null);
    try {
      const data = await api.getSeguimientoDetalle(id);
      setDetalle(data);
    } catch (err: any) {
      setError(err.message || 'Error al cargar el detalle del seguimiento.');
    } finally {
      setLoadingDetalle(false);
    }
  };

  useEffect(() => {
    loadSeguimientos();
  }, []);

  useEffect(() => {
    if (selectedId !== null) {
      loadDetalle(selectedId);
    } else {
      setDetalle(null);
    }
  }, [selectedId]);

  const cajasCompatibles = useMemo(() => {
    return cajas.filter((c) =>
      c.activa &&
      (payForma === 'EFECTIVO' ? c.tipo !== 'TRANSFERENCIAS' : c.tipo === 'TRANSFERENCIAS')
    );
  }, [cajas, payForma]);

  useEffect(() => {
    if (cajasCompatibles.length > 0 && !cajasCompatibles.some((c) => c.id === payCajaId)) {
      setPayCajaId(cajasCompatibles[0].id);
    } else if (cajasCompatibles.length === 0) {
      setPayCajaId(0);
    }
  }, [cajasCompatibles, payCajaId]);

  const openCreateModal = async () => {
    setEditingResumen(null);
    setFormNombre('');
    setFormSheetsUrl('');
    setError(null);
    try {
      const acts = await api.getActividadesDeudaParaSeguimiento();
      setActividadesDeuda(acts);
      setFormActividadId(acts[0]?.id ?? 0);
      setShowCreateModal(true);
    } catch (err: any) {
      setError(err.message || 'No se pudieron cargar las actividades de Deudas.');
    }
  };

  const openEditModal = (res: SeguimientoResumen) => {
    setEditingResumen(res);
    setFormNombre(res.nombre);
    setFormActividadId(res.actividadDeudaId);
    setFormSheetsUrl(res.googleSheetsUrl || '');
    setShowCreateModal(true);
  };

  const handleSaveSeguimiento = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!formNombre.trim()) {
      setError('El nombre del retiro o actividad es obligatorio.');
      return;
    }
    setSavingForm(true);
    setError(null);
    try {
      if (editingResumen) {
        await api.updateSeguimiento(editingResumen.id, {
          nombre: formNombre.trim(),
          googleSheetsUrl: formSheetsUrl.trim() || undefined,
        });
        showToast('Seguimiento actualizado.');
        setShowCreateModal(false);
        await loadSeguimientos();
        if (selectedId === editingResumen.id) await loadDetalle(editingResumen.id);
      } else {
        if (!formActividadId) {
          setError('Debes seleccionar una actividad existente del módulo Deudas.');
          setSavingForm(false);
          return;
        }
        const created = await api.createSeguimiento({
          nombre: formNombre.trim(),
          actividadDeudaId: formActividadId,
          googleSheetsUrl: formSheetsUrl.trim() || undefined,
        });
        showToast('Seguimiento creado con los participantes Omega.');
        setShowCreateModal(false);
        await loadSeguimientos();
        setSelectedId(created.resumen.id);
      }
    } catch (err: any) {
      setError(err.message || 'Error al guardar el seguimiento.');
    } finally {
      setSavingForm(false);
    }
  };

  const handleSync = async (useFile: boolean) => {
    if (!detalle) return;
    if (useFile && !syncFile) {
      setError('Selecciona un archivo .xlsx para sincronizar.');
      return;
    }
    setSyncing(true);
    setError(null);
    try {
      const res = await api.sincronizarSeguimiento(detalle.resumen.id, useFile ? syncFile || undefined : undefined);
      showToast(res.mensaje);
      setShowSyncModal(false);
      setSyncFile(null);
      await loadDetalle(detalle.resumen.id);
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo sincronizar el archivo.');
    } finally {
      setSyncing(false);
    }
  };

  const handleOpenLinkModal = (p: SeguimientoParticipante) => {
    setLinkTarget(p);
    setOmegaSearch('');
    setOmegaPage(1);
    setLinkOmegaId(p.origen === 'OMEGA_VINCULADO' ? p.id : (p.posibleCoincidenciaParticipanteId || 0));
    setError(null);
  };

  const handleConfirmLink = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detalle || !linkTarget || !linkOmegaId) return;
    if (linkTarget.origen === 'OMEGA_VINCULADO' && linkOmegaId === linkTarget.id) {
      setLinkTarget(null);
      return;
    }
    setLinking(true);
    setError(null);
    try {
      const updated = await api.relacionarParticipanteOmega(detalle.resumen.id, linkTarget.id, linkOmegaId);
      setDetalle(updated);
      setLinkTarget(null);
      showToast('Participante relacionado correctamente con su cuenta Omega.');
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'Error al relacionar participante.');
    } finally {
      setLinking(false);
    }
  };

  const handleQuitarRelacion = async () => {
    if (!detalle || !linkTarget || linkTarget.origen !== 'OMEGA_VINCULADO') return;
    setLinking(true);
    setError(null);
    try {
      const updated = await api.desvincularParticipanteOmega(detalle.resumen.id, linkTarget.id);
      setDetalle(updated);
      setLinkTarget(null);
      showToast('Relación quitada sin modificar pagos, deudas ni asistencias.');
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo quitar la relación.');
    } finally {
      setLinking(false);
    }
  };

  const handleOpenPayModal = (p: SeguimientoParticipante) => {
    setPayTarget(p);
    setPayForma('EFECTIVO');
    setPayImporte(p.saldoPendiente.toFixed(2));
    setPayFecha(new Date().toISOString().slice(0, 10));
    setPayIdempotencyKey(`${p.id}-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`);
    setError(null);
  };

  const handleConfirmPay = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detalle || !payTarget) return;
    if (!payCajaId) {
      setError(`Selecciona una caja de ${payForma === 'EFECTIVO' ? 'efectivo' : 'transferencias'}.`);
      return;
    }
    const imp = parseFloat(payImporte);
    if (isNaN(imp) || imp <= 0) {
      setError('El importe debe ser mayor a cero.');
      return;
    }
    setPaying(true);
    setError(null);
    try {
      const updated = await api.registrarPagoSeguimiento(detalle.resumen.id, payTarget.id, {
        importe: imp,
        formaPago: payForma,
        cajaId: payCajaId,
        fechaPago: new Date(`${payFecha}T12:00:00Z`).toISOString(),
        idempotencyKey: payIdempotencyKey,
      });
      setDetalle(updated);
      setPayTarget(null);
      showToast(`Pago de ${formatMoney(imp)} registrado correctamente.`);
      onBalanceChanged();
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo registrar el pago.');
    } finally {
      setPaying(false);
    }
  };

  const handleChangeAsistencia = async (p: SeguimientoParticipante, estado: 'PENDIENTE' | 'ASISTIO' | 'NO_ASISTIO') => {
    if (!detalle || p.estadoAsistencia === estado) return;
    setBusyParticipanteId(p.id);
    setError(null);
    try {
      const updated = await api.cambiarAsistenciaSeguimiento(detalle.resumen.id, p.id, estado);
      setDetalle(updated);
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo actualizar la asistencia.');
    } finally {
      setBusyParticipanteId(null);
    }
  };

  const handleCerrarSeguimiento = async () => {
    if (!detalle) return;
    setClosingOrOpening(true);
    setError(null);
    try {
      const updated = await api.cerrarSeguimiento(detalle.resumen.id);
      setDetalle(updated);
      showToast('Seguimiento cerrado correctamente.');
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo cerrar el seguimiento.');
    } finally {
      setClosingOrOpening(false);
    }
  };

  const handleReabrirSeguimiento = async () => {
    if (!detalle) return;
    setClosingOrOpening(true);
    setError(null);
    try {
      const updated = await api.reabrirSeguimiento(detalle.resumen.id);
      setDetalle(updated);
      showToast('Seguimiento reabierto.');
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo reabrir el seguimiento.');
    } finally {
      setClosingOrOpening(false);
    }
  };

  const handleConfirmDeleteRetiro = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    setError(null);
    try {
      await api.eliminarSeguimiento(deleteTarget.id);
      showToast(`Retiro "${deleteTarget.nombre}" eliminado y pagos asociados revertidos.`);
      if (selectedId === deleteTarget.id) {
        setSelectedId(null);
        setDetalle(null);
      }
      setDeleteTarget(null);
      onBalanceChanged();
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo eliminar el retiro.');
    } finally {
      setDeleting(false);
    }
  };

  const handleOpenEditName = (p: SeguimientoParticipante) => {
    setEditNameTarget(p);
    setEditNameValue(p.nombreExcel || p.nombreCompleto);
    setError(null);
  };

  const handleConfirmEditName = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detalle || !editNameTarget) return;
    setSavingName(true);
    setError(null);
    try {
      const updated = await api.corregirNombreParticipante(
        detalle.resumen.id,
        editNameTarget.id,
        editNameValue.trim()
      );
      setDetalle(updated);
      setEditNameTarget(null);
      showToast('Nombre del participante corregido correctamente.');
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo corregir el nombre.');
    } finally {
      setSavingName(false);
    }
  };

  const handleOpenAddParticipant = async () => {
    if (!detalle) return;
    setAddPartTipo('EXTERNO');
    setAddPartNombre('');
    setAddPartSearch('');
    setAddPartPage(1);
    setAddPartUsuarioId(0);
    setError(null);
    setShowAddPartModal(true);
    try {
      const lista = await api.getUsuariosOmegaDisponibles(detalle.resumen.id);
      setAddPartUsuarios(lista);
    } catch (err: any) {
      setError(err.message || 'No se pudieron cargar los usuarios Omega.');
    }
  };

  const handleConfirmAddParticipant = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!detalle) return;
    setAddingPart(true);
    setError(null);
    try {
      const updated = await api.agregarParticipanteManual(detalle.resumen.id, {
        tipo: addPartTipo,
        nombreCompleto: addPartTipo === 'EXTERNO' ? addPartNombre.trim() : undefined,
        usuarioId: addPartTipo === 'OMEGA' ? addPartUsuarioId : undefined,
      });
      setDetalle(updated);
      setShowAddPartModal(false);
      showToast('Participante agregado correctamente al seguimiento.');
      await loadSeguimientos();
    } catch (err: any) {
      setError(err.message || 'No se pudo agregar al participante.');
    } finally {
      setAddingPart(false);
    }
  };

  const addPartFiltrados = useMemo(() => {
    const term = addPartSearch.trim().toLowerCase();
    if (!term) return addPartUsuarios;
    return addPartUsuarios.filter(
      (u) => u.nombreCompleto.toLowerCase().includes(term) || u.userName.toLowerCase().includes(term)
    );
  }, [addPartUsuarios, addPartSearch]);

  const addPartTotalPages = Math.max(1, Math.ceil(addPartFiltrados.length / 8));
  const safeAddPartPage = Math.min(addPartPage, addPartTotalPages);
  const addPartPaginados = useMemo(() => {
    const start = (safeAddPartPage - 1) * 8;
    return addPartFiltrados.slice(start, start + 8);
  }, [addPartFiltrados, safeAddPartPage]);

  const OMEGA_SELECTOR_PAGE_SIZE = 8;

  const omegaCandidatos = useMemo(() => {
    if (!detalle) return [];
    return [...detalle.participantes]
      .filter((p) => p.esOmega)
      .sort((a, b) => a.nombreCompleto.localeCompare(b.nombreCompleto, 'es', { sensitivity: 'base' }));
  }, [detalle]);

  const omegaCandidatosFiltrados = useMemo(() => {
    const term = omegaSearch.trim().toLowerCase();
    if (!term) return omegaCandidatos;
    return omegaCandidatos.filter(
      (om) =>
        om.nombreCompleto.toLowerCase().includes(term) ||
        (om.usuarioUserName || '').toLowerCase().includes(term)
    );
  }, [omegaCandidatos, omegaSearch]);

  const omegaTotalPages = Math.max(1, Math.ceil(omegaCandidatosFiltrados.length / OMEGA_SELECTOR_PAGE_SIZE));
  const safeOmegaPage = Math.min(omegaPage, omegaTotalPages);
  const omegaPaginados = useMemo(() => {
    const start = (safeOmegaPage - 1) * OMEGA_SELECTOR_PAGE_SIZE;
    return omegaCandidatosFiltrados.slice(start, start + OMEGA_SELECTOR_PAGE_SIZE);
  }, [omegaCandidatosFiltrados, safeOmegaPage]);

  const selectedOmegaUser = useMemo(
    () => omegaCandidatos.find((om) => om.id === linkOmegaId) || null,
    [omegaCandidatos, linkOmegaId]
  );

  const participantesFiltrados = useMemo(() => {
    if (!detalle) return [];
    const term = search.trim().toLowerCase();
    return detalle.participantes.filter((p) => {
      if (term) {
        const matchNombre = p.nombreCompleto.toLowerCase().includes(term);
        const matchExcel = (p.nombreExcel || '').toLowerCase().includes(term);
        if (!matchNombre && !matchExcel) return false;
      }
      if (filterTipo === 'OMEGA' && !p.esOmega) return false;
      if (filterTipo === 'EXTERNO' && p.esOmega) return false;
      if (filterTipo === 'COINCIDENCIAS' && !p.posibleCoincidenciaParticipanteId) return false;

      if (filterEstado === 'PENDIENTE_PAGO' && p.saldoPendiente <= 0) return false;
      if (filterEstado === 'PENDIENTE_ASIST' && p.estadoAsistencia !== 'PENDIENTE') return false;
      if (filterEstado === 'ASISTIO' && p.estadoAsistencia !== 'ASISTIO') return false;
      if (filterEstado === 'NO_ASISTIO' && p.estadoAsistencia !== 'NO_ASISTIO') return false;

      return true;
    });
  }, [detalle, search, filterTipo, filterEstado]);

  const renderPagoBadge = (p: SeguimientoParticipante) => {
    switch (p.estadoPago) {
      case 'PAGADO':
        return <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-emerald-100 text-emerald-800">Pagado</span>;
      case 'PARCIAL':
        return <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-amber-100 text-amber-800">Parcial ({formatMoney(p.totalPagado)})</span>;
      case 'NO_APLICA':
        return <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-slate-200 text-slate-700">No asistió ($0)</span>;
      case 'PAGADO_NO_ASISTIO':
        return <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-purple-100 text-purple-800">Pagó previo / No asistió</span>;
      default:
        return <span className="px-2 py-0.5 rounded-full text-[11px] font-bold bg-rose-100 text-rose-800">Pendiente ({formatMoney(p.saldoPendiente)})</span>;
    }
  };

  return (
    <div className="space-y-6">
      {toast && (
        <div className="p-3.5 rounded-xl bg-emerald-50 border border-emerald-200 text-emerald-800 text-sm font-medium flex items-center justify-between shadow-xs">
          <div className="flex items-center space-x-2">
            <CheckCircle2 className="w-4 h-4 text-emerald-600 shrink-0" />
            <span>{toast}</span>
          </div>
          <button type="button" onClick={() => setToast(null)} className="text-emerald-600 hover:text-emerald-900">
            <X className="w-4 h-4" />
          </button>
        </div>
      )}

      {error && (
        <div className="p-3.5 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 text-sm font-medium flex items-center justify-between shadow-xs">
          <div className="flex items-center space-x-2">
            <AlertCircle className="w-4 h-4 text-rose-600 shrink-0" />
            <span>{error}</span>
          </div>
          <button type="button" onClick={() => setError(null)} className="text-rose-600 hover:text-rose-900">
            <X className="w-4 h-4" />
          </button>
        </div>
      )}

      {/* ==================== VISTA LISTA DE SEGUIMIENTOS ==================== */}
      {selectedId === null ? (
        <div className="space-y-5">
          <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3 bg-white p-5 rounded-2xl border border-slate-200 shadow-xs">
            <div>
              <h2 className="text-lg font-bold text-slate-900 flex items-center space-x-2">
                <ClipboardCheck className="w-5 h-5 text-amber-600" />
                <span>Seguimiento de Retiros y Actividades</span>
              </h2>
              <p className="text-xs text-slate-500 mt-1">
                Control unificado de participantes Omega y externos, pagos vinculados a Deudas/Cajas y pase de lista.
              </p>
            </div>
            {canCrear && (
              <button
                type="button"
                onClick={openCreateModal}
                className="px-4 py-2.5 bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs rounded-xl shadow-sm transition flex items-center justify-center space-x-2 shrink-0"
              >
                <Plus className="w-4 h-4" />
                <span>Nuevo Seguimiento</span>
              </button>
            )}
          </div>

          {loading ? (
            <div className="bg-white rounded-2xl p-10 text-center border border-slate-200 text-sm text-slate-500">
              Cargando seguimientos...
            </div>
          ) : seguimientos.length === 0 ? (
            <div className="bg-white rounded-2xl p-10 text-center border border-slate-200">
              <ClipboardCheck className="w-10 h-10 text-slate-300 mx-auto mb-3" />
              <p className="text-sm font-semibold text-slate-700">Aún no hay seguimientos registrados</p>
              <p className="text-xs text-slate-500 mt-1">
                Crea uno relacionándolo con una actividad existente del módulo Deudas.
              </p>
            </div>
          ) : (
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
              {seguimientos.map((s) => (
                <div
                  key={s.id}
                  onClick={() => {
                    setSelectedId(s.id);
                    setInnerTab('participantes');
                  }}
                  className="bg-white rounded-2xl border border-slate-200 p-5 shadow-xs hover:border-amber-400 hover:shadow-md transition cursor-pointer flex flex-col justify-between"
                >
                  <div>
                    <div className="flex items-start justify-between gap-2">
                      <h3 className="font-bold text-slate-900 text-base leading-snug">{s.nombre}</h3>
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-bold shrink-0 ${
                          s.estado === 'CERRADO'
                            ? 'bg-slate-200 text-slate-700'
                            : 'bg-emerald-100 text-emerald-800'
                        }`}
                      >
                        {s.estado}
                      </span>
                    </div>
                    <p className="text-xs text-slate-500 mt-1">
                      Actividad Deudas: <span className="font-semibold text-slate-700">{s.actividadDeudaNombre}</span>
                    </p>
                    <p className="text-xs text-slate-500 mt-0.5">
                      Cuota: <span className="font-bold text-slate-900">{formatMoney(s.cuota)}</span>
                    </p>
                  </div>

                  <div className="mt-4 pt-3 border-t border-slate-100 grid grid-cols-3 gap-2 text-center text-xs">
                    <div className="bg-slate-50 rounded-lg p-2">
                      <p className="text-[10px] text-slate-500">Participantes</p>
                      <p className="font-bold text-slate-900">{s.totalParticipantes}</p>
                    </div>
                    <div className="bg-emerald-50 rounded-lg p-2">
                      <p className="text-[10px] text-emerald-700">Recaudado</p>
                      <p className="font-bold text-emerald-800 truncate">{formatMoney(s.totalPagosRegistrados)}</p>
                    </div>
                    <div className="bg-amber-50 rounded-lg p-2">
                      <p className="text-[10px] text-amber-800">Asist. Pend.</p>
                      <p className="font-bold text-amber-900">{s.asistenciasPendientes}</p>
                    </div>
                  </div>
                  {canEliminar && (
                    <div className="mt-3 pt-2.5 border-t border-slate-100 flex justify-end">
                      <button
                        type="button"
                        onClick={(e) => {
                          e.stopPropagation();
                          setDeleteTarget(s);
                        }}
                        className="px-2.5 py-1.5 rounded-lg text-[11px] font-bold text-rose-700 bg-rose-50 hover:bg-rose-100 inline-flex items-center space-x-1 transition"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                        <span>Eliminar retiro</span>
                      </button>
                    </div>
                  )}
                </div>
              ))}
            </div>
          )}
        </div>
      ) : (
        /* ==================== VISTA DETALLE DE SEGUIMIENTO ==================== */
        <div className="space-y-5">
          {/* Header */}
          <div className="bg-white rounded-2xl border border-slate-200 p-4 sm:p-5 shadow-xs space-y-4">
            <div className="flex flex-col lg:flex-row lg:items-center lg:justify-between gap-3">
              <div className="flex items-start space-x-3">
                <button
                  type="button"
                  onClick={() => setSelectedId(null)}
                  className="p-2 rounded-xl border border-slate-200 text-slate-600 hover:bg-slate-100 shrink-0"
                  title="Volver al listado"
                >
                  <ArrowLeft className="w-4 h-4" />
                </button>
                <div>
                  <div className="flex items-center flex-wrap gap-2">
                    <h2 className="text-lg font-bold text-slate-900">
                      {detalle?.resumen.nombre || 'Cargando...'}
                    </h2>
                    {detalle && (
                      <span
                        className={`px-2.5 py-0.5 rounded-full text-[11px] font-bold ${
                          detalle.resumen.estado === 'CERRADO'
                            ? 'bg-slate-200 text-slate-700'
                            : 'bg-emerald-100 text-emerald-800'
                        }`}
                      >
                        {detalle.resumen.estado}
                      </span>
                    )}
                  </div>
                  {detalle && (
                    <p className="text-xs text-slate-500 mt-0.5">
                      Actividad en Deudas: <span className="font-semibold text-slate-700">{detalle.resumen.actividadDeudaNombre}</span> · Cuota: <span className="font-bold text-slate-900">{formatMoney(detalle.resumen.cuota)}</span>
                    </p>
                  )}
                </div>
              </div>

              {detalle && (
                <div className="flex flex-wrap items-center gap-2">
                  {canCrear && (
                    <button
                      type="button"
                      onClick={() => openEditModal(detalle.resumen)}
                      className="px-3 py-2 rounded-xl border border-slate-200 text-xs font-semibold text-slate-700 hover:bg-slate-50"
                    >
                      Editar enlace
                    </button>
                  )}
                  {canSincronizar && detalle.resumen.estado === 'ABIERTO' && (
                    <button
                      type="button"
                      onClick={() => {
                        setSyncFile(null);
                        setShowSyncModal(true);
                      }}
                      className="px-3.5 py-2 rounded-xl bg-indigo-600 hover:bg-indigo-700 text-white text-xs font-bold flex items-center space-x-1.5 shadow-xs"
                    >
                      <RefreshCw className="w-3.5 h-3.5" />
                      <span>Actualizar</span>
                    </button>
                  )}
                  {(canCrear || canSincronizar || canVincular) && detalle.resumen.estado === 'ABIERTO' && (
                    <button
                      type="button"
                      onClick={handleOpenAddParticipant}
                      className="px-3.5 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-bold flex items-center space-x-1.5 shadow-xs"
                    >
                      <UserPlus className="w-3.5 h-3.5" />
                      <span>Agregar participante</span>
                    </button>
                  )}
                  {canCerrar && detalle.resumen.estado === 'ABIERTO' && (
                    <button
                      type="button"
                      disabled={closingOrOpening}
                      onClick={handleCerrarSeguimiento}
                      className="px-3.5 py-2 rounded-xl bg-slate-900 hover:bg-slate-800 text-white text-xs font-bold flex items-center space-x-1.5 disabled:opacity-50"
                    >
                      <Lock className="w-3.5 h-3.5" />
                      <span>Cerrar Seguimiento</span>
                    </button>
                  )}
                  {canCerrar && detalle.resumen.estado === 'CERRADO' && (
                    <button
                      type="button"
                      disabled={closingOrOpening}
                      onClick={handleReabrirSeguimiento}
                      className="px-3.5 py-2 rounded-xl bg-amber-100 hover:bg-amber-200 text-amber-900 text-xs font-bold flex items-center space-x-1.5 disabled:opacity-50"
                    >
                      <Unlock className="w-3.5 h-3.5" />
                      <span>Reabrir</span>
                    </button>
                  )}
                  {canEliminar && (
                    <button
                      type="button"
                      onClick={() => setDeleteTarget(detalle.resumen)}
                      className="px-3.5 py-2 rounded-xl bg-rose-50 hover:bg-rose-100 text-rose-700 border border-rose-200 text-xs font-bold flex items-center space-x-1.5"
                    >
                      <Trash2 className="w-3.5 h-3.5" />
                      <span>Eliminar retiro</span>
                    </button>
                  )}
                </div>
              )}
            </div>

            {/* KPIs */}
            {detalle && (
              <div className="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-8 gap-2.5 pt-2 border-t border-slate-100">
                <div className="p-2.5 rounded-xl bg-slate-50 border border-slate-200/60">
                  <p className="text-[10px] text-slate-500 font-semibold">Total</p>
                  <p className="text-base font-extrabold text-slate-900">{detalle.resumen.totalParticipantes}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-indigo-50 border border-indigo-200/60">
                  <p className="text-[10px] text-indigo-700 font-semibold">Omega</p>
                  <p className="text-base font-extrabold text-indigo-900">{detalle.resumen.participantesOmega}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-sky-50 border border-sky-200/60">
                  <p className="text-[10px] text-sky-700 font-semibold">Externos</p>
                  <p className="text-base font-extrabold text-sky-900">{detalle.resumen.participantesExternos}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-emerald-50 border border-emerald-200/60">
                  <p className="text-[10px] text-emerald-700 font-semibold">Pagos Reg.</p>
                  <p className="text-sm font-extrabold text-emerald-900 truncate">{formatMoney(detalle.resumen.totalPagosRegistrados)}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-rose-50 border border-rose-200/60">
                  <p className="text-[10px] text-rose-700 font-semibold">Pend. Pago</p>
                  <p className="text-sm font-extrabold text-rose-900 truncate">{formatMoney(detalle.resumen.totalPendientePago)}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-emerald-50 border border-emerald-200/60">
                  <p className="text-[10px] text-emerald-700 font-semibold">Asistieron</p>
                  <p className="text-base font-extrabold text-emerald-900">{detalle.resumen.asistentes}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-slate-100 border border-slate-200">
                  <p className="text-[10px] text-slate-600 font-semibold">No Asist.</p>
                  <p className="text-base font-extrabold text-slate-800">{detalle.resumen.noAsistentes}</p>
                </div>
                <div className="p-2.5 rounded-xl bg-amber-50 border border-amber-200/60">
                  <p className="text-[10px] text-amber-800 font-semibold">Asist. Pend.</p>
                  <p className="text-base font-extrabold text-amber-900">{detalle.resumen.asistenciasPendientes}</p>
                </div>
              </div>
            )}
          </div>

          {/* Tabs internas */}
          <div className="flex space-x-2 border-b border-slate-200">
            <button
              type="button"
              onClick={() => setInnerTab('participantes')}
              className={`px-4 py-2.5 text-xs font-bold border-b-2 transition flex items-center space-x-1.5 ${
                innerTab === 'participantes'
                  ? 'border-amber-500 text-slate-900'
                  : 'border-transparent text-slate-500 hover:text-slate-700'
              }`}
            >
              <Users className="w-4 h-4" />
              <span>Participantes ({detalle?.participantes.length ?? 0})</span>
            </button>
            <button
              type="button"
              onClick={() => setInnerTab('pagos')}
              className={`px-4 py-2.5 text-xs font-bold border-b-2 transition flex items-center space-x-1.5 ${
                innerTab === 'pagos'
                  ? 'border-amber-500 text-slate-900'
                  : 'border-transparent text-slate-500 hover:text-slate-700'
              }`}
            >
              <CreditCard className="w-4 h-4" />
              <span>Pagos ({detalle?.pagos.length ?? 0})</span>
            </button>
            <button
              type="button"
              onClick={() => setInnerTab('historial')}
              className={`px-4 py-2.5 text-xs font-bold border-b-2 transition flex items-center space-x-1.5 ${
                innerTab === 'historial'
                  ? 'border-amber-500 text-slate-900'
                  : 'border-transparent text-slate-500 hover:text-slate-700'
              }`}
            >
              <History className="w-4 h-4" />
              <span>Historial ({detalle?.historial.length ?? 0})</span>
            </button>
          </div>

          {loadingDetalle && !detalle ? (
            <div className="bg-white rounded-2xl p-10 text-center border border-slate-200 text-sm text-slate-500">
              Cargando detalle del seguimiento...
            </div>
          ) : detalle && innerTab === 'participantes' ? (
            <div className="space-y-4">
              {/* Barra de filtros */}
              <div className="bg-white p-3.5 rounded-2xl border border-slate-200 flex flex-col sm:flex-row gap-2.5">
                <div className="relative flex-1">
                  <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={search}
                    onChange={(e) => setSearch(e.target.value)}
                    placeholder="Buscar participante por nombre..."
                    className="w-full pl-9 pr-3 py-2 text-xs border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                  />
                </div>
                <select
                  value={filterTipo}
                  onChange={(e) => setFilterTipo(e.target.value as any)}
                  className="px-3 py-2 text-xs border border-slate-300 rounded-xl bg-white"
                >
                  <option value="TODOS">Todos los tipos</option>
                  <option value="OMEGA">Solo Omega</option>
                  <option value="EXTERNO">Solo Externos</option>
                  <option value="COINCIDENCIAS">Posibles duplicados</option>
                </select>
                <select
                  value={filterEstado}
                  onChange={(e) => setFilterEstado(e.target.value as any)}
                  className="px-3 py-2 text-xs border border-slate-300 rounded-xl bg-white"
                >
                  <option value="TODOS">Todos los estados</option>
                  <option value="PENDIENTE_PAGO">Con saldo pendiente</option>
                  <option value="PENDIENTE_ASIST">Asistencia pendiente</option>
                  <option value="ASISTIO">Asistió</option>
                  <option value="NO_ASISTIO">No asistió</option>
                </select>
              </div>

              {/* Tabla Desktop */}
              <div className="hidden md:block bg-white rounded-2xl border border-slate-200 shadow-xs overflow-x-auto">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="bg-slate-50 border-b border-slate-200 text-[11px] font-bold text-slate-600 uppercase">
                      <th className="py-3 px-4">Nombre completo</th>
                      <th className="py-3 px-4">Tipo</th>
                      <th className="py-3 px-4">Estado de pago</th>
                      <th className="py-3 px-4">Asistencia</th>
                      <th className="py-3 px-4 text-right">Acciones</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 text-xs">
                    {participantesFiltrados.map((p) => {
                      const isBusy = busyParticipanteId === p.id;
                      const isCerrado = detalle.resumen.estado === 'CERRADO';
                      return (
                        <tr key={p.id} className="hover:bg-slate-50/70">
                          <td className="py-3 px-4">
                            <p className="font-bold text-slate-900">{p.nombreCompleto}</p>
                            {p.nombreExcel && p.esOmega && (
                              <p className="text-[11px] text-slate-500">Excel: {p.nombreExcel}</p>
                            )}
                            {p.posibleCoincidenciaNombre && (
                              <p className="text-[11px] text-amber-700 font-semibold mt-0.5">
                                Posible coincidencia con Omega: {p.posibleCoincidenciaNombre}
                              </p>
                            )}
                            {p.esPosibleMarcaTemporal && (
                              <p className="text-[11px] text-rose-700 font-semibold mt-0.5">
                                Registro con marca temporal / encabezado — corrige el nombre manualmente
                              </p>
                            )}
                          </td>
                          <td className="py-3 px-4">
                            <span
                              className={`px-2 py-0.5 rounded-full text-[11px] font-bold ${
                                p.esOmega
                                  ? 'bg-indigo-100 text-indigo-800'
                                  : 'bg-sky-100 text-sky-800'
                              }`}
                            >
                              {p.origen === 'OMEGA_VINCULADO' ? 'Omega + Excel' : p.esOmega ? 'Omega' : 'Externo'}
                            </span>
                          </td>
                          <td className="py-3 px-4">{renderPagoBadge(p)}</td>
                          <td className="py-3 px-4">
                            <div className="inline-flex rounded-lg border border-slate-200 overflow-hidden bg-white">
                              {(['PENDIENTE', 'ASISTIO', 'NO_ASISTIO'] as const).map((est) => {
                                const active = p.estadoAsistencia === est;
                                const label = est === 'PENDIENTE' ? 'Pendiente' : est === 'ASISTIO' ? 'Asistió' : 'No asistió';
                                const activeCls =
                                  est === 'ASISTIO'
                                    ? 'bg-emerald-600 text-white'
                                    : est === 'NO_ASISTIO'
                                    ? 'bg-slate-700 text-white'
                                    : 'bg-amber-500 text-slate-950';
                                return (
                                  <button
                                    key={est}
                                    type="button"
                                    disabled={!canAsistencia || isCerrado || isBusy}
                                    onClick={() => handleChangeAsistencia(p, est)}
                                    className={`px-2.5 py-1 text-[11px] font-semibold transition ${
                                      active ? activeCls : 'text-slate-600 hover:bg-slate-100'
                                    } disabled:opacity-60`}
                                  >
                                    {label}
                                  </button>
                                );
                              })}
                            </div>
                          </td>
                          <td className="py-3 px-4 text-right space-x-1.5 whitespace-nowrap">
                            {!p.esOmega && (canCrear || canSincronizar || canVincular) && !isCerrado && (
                              <button
                                type="button"
                                onClick={() => handleOpenEditName(p)}
                                className="px-2.5 py-1.5 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-700 font-bold text-[11px] inline-flex items-center space-x-1"
                                title="Corregir nombre del participante"
                              >
                                <Pencil className="w-3.5 h-3.5" />
                                <span>{p.esPosibleMarcaTemporal ? 'Corregir nombre' : 'Editar'}</span>
                              </button>
                            )}
                            {(!p.esOmega || p.origen === 'OMEGA_VINCULADO') && canVincular && !isCerrado && (
                              <button
                                type="button"
                                onClick={() => handleOpenLinkModal(p)}
                                className="px-2.5 py-1.5 rounded-lg bg-amber-100 hover:bg-amber-200 text-amber-900 font-bold text-[11px] inline-flex items-center space-x-1"
                              >
                                <Link2 className="w-3.5 h-3.5" />
                                <span>{p.origen === 'OMEGA_VINCULADO' ? 'Cambiar relación' : 'Relacionar'}</span>
                              </button>
                            )}
                            {canPagar && !isCerrado && p.saldoPendiente > 0 && p.estadoAsistencia !== 'NO_ASISTIO' && (
                              <button
                                type="button"
                                onClick={() => handleOpenPayModal(p)}
                                className="px-2.5 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-700 text-white font-bold text-[11px] inline-flex items-center space-x-1"
                              >
                                <CreditCard className="w-3.5 h-3.5" />
                                <span>Registrar pago</span>
                              </button>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              {/* Tarjetas Móvil / Tablet */}
              <div className="md:hidden space-y-3">
                {participantesFiltrados.map((p) => {
                  const isBusy = busyParticipanteId === p.id;
                  const isCerrado = detalle.resumen.estado === 'CERRADO';
                  return (
                    <div key={p.id} className="bg-white rounded-2xl border border-slate-200 p-4 shadow-xs space-y-3">
                      <div className="flex items-start justify-between gap-2">
                        <div>
                          <p className="font-bold text-slate-900 text-sm">{p.nombreCompleto}</p>
                          {p.nombreExcel && p.esOmega && (
                            <p className="text-[11px] text-slate-500">Excel: {p.nombreExcel}</p>
                          )}
                          {p.posibleCoincidenciaNombre && (
                            <p className="text-[11px] text-amber-700 font-semibold mt-0.5">
                              Posible coincidencia: {p.posibleCoincidenciaNombre}
                            </p>
                          )}
                        </div>
                        <span
                          className={`px-2 py-0.5 rounded-full text-[10px] font-bold shrink-0 ${
                            p.esOmega ? 'bg-indigo-100 text-indigo-800' : 'bg-sky-100 text-sky-800'
                          }`}
                        >
                          {p.origen === 'OMEGA_VINCULADO' ? 'Omega + Excel' : p.esOmega ? 'Omega' : 'Externo'}
                        </span>
                      </div>

                      <div className="flex items-center justify-between text-xs">
                        <span className="text-slate-500">Pago:</span>
                        {renderPagoBadge(p)}
                      </div>

                      <div className="space-y-1">
                        <span className="text-[11px] text-slate-500 font-semibold block">Asistencia:</span>
                        <div className="grid grid-cols-3 gap-1.5">
                          {(['PENDIENTE', 'ASISTIO', 'NO_ASISTIO'] as const).map((est) => {
                            const active = p.estadoAsistencia === est;
                            const label = est === 'PENDIENTE' ? 'Pendiente' : est === 'ASISTIO' ? 'Asistió' : 'No asistió';
                            const activeCls =
                              est === 'ASISTIO'
                                ? 'bg-emerald-600 text-white border-emerald-600'
                                : est === 'NO_ASISTIO'
                                ? 'bg-slate-700 text-white border-slate-700'
                                : 'bg-amber-500 text-slate-950 border-amber-500';
                            return (
                              <button
                                key={est}
                                type="button"
                                disabled={!canAsistencia || isCerrado || isBusy}
                                onClick={() => handleChangeAsistencia(p, est)}
                                className={`py-2 px-2 rounded-xl border text-xs font-bold transition ${
                                  active ? activeCls : 'bg-slate-50 text-slate-700 border-slate-200'
                                } disabled:opacity-60`}
                              >
                                {label}
                              </button>
                            );
                          })}
                        </div>
                      </div>

                      {(((!p.esOmega || p.origen === 'OMEGA_VINCULADO') && canVincular) || (!p.esOmega && (canCrear || canSincronizar)) || (canPagar && p.saldoPendiente > 0 && p.estadoAsistencia !== 'NO_ASISTIO')) && !isCerrado && (
                        <div className="flex flex-wrap gap-2 pt-2 border-t border-slate-100">
                          {!p.esOmega && (canCrear || canSincronizar || canVincular) && (
                            <button
                              type="button"
                              onClick={() => handleOpenEditName(p)}
                              className="py-2 px-3 rounded-xl bg-slate-100 text-slate-700 font-bold text-xs flex items-center justify-center space-x-1"
                            >
                              <Pencil className="w-3.5 h-3.5" />
                              <span>{p.esPosibleMarcaTemporal ? 'Corregir nombre' : 'Editar'}</span>
                            </button>
                          )}
                          {(!p.esOmega || p.origen === 'OMEGA_VINCULADO') && canVincular && (
                            <button
                              type="button"
                              onClick={() => handleOpenLinkModal(p)}
                              className="flex-1 py-2 px-3 rounded-xl bg-amber-100 text-amber-900 font-bold text-xs flex items-center justify-center space-x-1"
                            >
                              <Link2 className="w-3.5 h-3.5" />
                              <span>{p.origen === 'OMEGA_VINCULADO' ? 'Cambiar relación' : 'Relacionar'}</span>
                            </button>
                          )}
                          {canPagar && p.saldoPendiente > 0 && p.estadoAsistencia !== 'NO_ASISTIO' && (
                            <button
                              type="button"
                              onClick={() => handleOpenPayModal(p)}
                              className="flex-1 py-2 px-3 rounded-xl bg-emerald-600 text-white font-bold text-xs flex items-center justify-center space-x-1"
                            >
                              <CreditCard className="w-3.5 h-3.5" />
                              <span>Pagar</span>
                            </button>
                          )}
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          ) : detalle && innerTab === 'pagos' ? (
            <div className="bg-white rounded-2xl border border-slate-200 shadow-xs overflow-x-auto">
              {detalle.pagos.length === 0 ? (
                <div className="p-8 text-center text-xs text-slate-500">No hay pagos registrados todavía en este seguimiento.</div>
              ) : (
                <table className="w-full text-left border-collapse text-xs">
                  <thead>
                    <tr className="bg-slate-50 border-b border-slate-200 text-[11px] font-bold text-slate-600 uppercase">
                      <th className="py-3 px-4">Fecha</th>
                      <th className="py-3 px-4">Participante</th>
                      <th className="py-3 px-4">Tipo</th>
                      <th className="py-3 px-4">Método / Caja</th>
                      <th className="py-3 px-4 text-right">Importe</th>
                      <th className="py-3 px-4">Registró</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {detalle.pagos.map((pg) => (
                      <tr key={pg.id}>
                        <td className="py-2.5 px-4 text-slate-600">{new Date(pg.fechaPago).toLocaleDateString('es-MX')}</td>
                        <td className="py-2.5 px-4 font-bold text-slate-900">{pg.participanteNombre}</td>
                        <td className="py-2.5 px-4">
                          <span className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${pg.esExterno ? 'bg-sky-100 text-sky-800' : 'bg-indigo-100 text-indigo-800'}`}>
                            {pg.esExterno ? 'Externo' : 'Omega (Deudas)'}
                          </span>
                        </td>
                        <td className="py-2.5 px-4 text-slate-700">{pg.formaPago} · {pg.cajaNombre}</td>
                        <td className="py-2.5 px-4 text-right font-bold text-emerald-700">{formatMoney(pg.importe)}</td>
                        <td className="py-2.5 px-4 text-slate-500">{pg.registradoPor}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          ) : detalle ? (
            <div className="bg-white rounded-2xl border border-slate-200 p-4 space-y-2.5">
              {detalle.historial.map((h) => (
                <div key={h.id} className="p-3 rounded-xl bg-slate-50 border border-slate-200/70 flex flex-col sm:flex-row sm:items-center sm:justify-between gap-1 text-xs">
                  <div>
                    <span className="inline-block px-2 py-0.5 rounded bg-slate-200 text-slate-800 font-bold text-[10px] mr-2">
                      {h.tipoEvento}
                    </span>
                    <span className="text-slate-800 font-medium">{h.descripcion}</span>
                  </div>
                  <span className="text-[11px] text-slate-500 shrink-0">
                    {h.usuarioNombre} · {new Date(h.fechaEvento).toLocaleString('es-MX')}
                  </span>
                </div>
              ))}
            </div>
          ) : null}
        </div>
      )}

      {/* ==================== MODAL: CREAR / EDITAR SEGUIMIENTO ==================== */}
      {showCreateModal && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <form onSubmit={handleSaveSeguimiento} className="bg-white rounded-2xl max-w-md w-full p-5 shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="font-bold text-slate-900 text-base">
                {editingResumen ? 'Editar Seguimiento' : 'Nuevo Seguimiento de Retiro'}
              </h3>
              <button type="button" onClick={() => setShowCreateModal(false)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <div className="space-y-3 text-xs">
              <div>
                <label className="block font-bold text-slate-700 mb-1">Nombre del retiro o actividad *</label>
                <input
                  type="text"
                  required
                  value={formNombre}
                  onChange={(e) => setFormNombre(e.target.value)}
                  placeholder="Ej. Retiro de Pascua 2026"
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
              </div>
              {!editingResumen && (
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Actividad existente en Deudas *</label>
                  <select
                    value={formActividadId}
                    onChange={(e) => setFormActividadId(Number(e.target.value))}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl bg-white"
                  >
                    {actividadesDeuda.map((a) => (
                      <option key={a.id} value={a.id}>
                        {a.nombre} ({formatMoney(a.importe)})
                      </option>
                    ))}
                  </select>
                </div>
              )}
              <div>
                <label className="block font-bold text-slate-700 mb-1">Enlace de Google Sheets (opcional)</label>
                <input
                  type="url"
                  value={formSheetsUrl}
                  onChange={(e) => setFormSheetsUrl(e.target.value)}
                  placeholder="https://docs.google.com/spreadsheets/d/..."
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
                <p className="text-[11px] text-slate-500 mt-1">
                  Únicamente se leerá el nombre completo de cada participante. También podrás subir archivos .xlsx manualmente.
                </p>
              </div>
            </div>
            <div className="flex justify-end space-x-2 pt-2 border-t border-slate-100">
              <button type="button" onClick={() => setShowCreateModal(false)} className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-xl">
                Cancelar
              </button>
              <button type="submit" disabled={savingForm} className="px-4 py-2 bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs rounded-xl disabled:opacity-50">
                {savingForm ? 'Guardando...' : 'Guardar'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* ==================== MODAL: SINCRONIZAR EXCEL / SHEETS ==================== */}
      {showSyncModal && detalle && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl max-w-md w-full p-5 shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="font-bold text-slate-900 text-base flex items-center space-x-2">
                <FileSpreadsheet className="w-4 h-4 text-indigo-600" />
                <span>Actualizar Participantes</span>
              </h3>
              <button type="button" onClick={() => setShowSyncModal(false)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <p className="text-xs text-slate-600">
              Se leerán únicamente las columnas <strong>D (Nombre(s))</strong>, <strong>E (Apellido Paterno)</strong> y <strong>F (Apellido Materno)</strong> desde la <strong>fila 2</strong> en adelante (ignorando la fila 1 de encabezados y la columna A de Marca temporal). No se importará teléfono, correo ni pagos, ni se eliminarán registros previos.
            </p>
            {detalle.resumen.googleSheetsUrl && (
              <button
                type="button"
                disabled={syncing}
                onClick={() => handleSync(false)}
                className="w-full py-2.5 px-4 bg-indigo-600 hover:bg-indigo-700 text-white font-bold text-xs rounded-xl flex items-center justify-center space-x-2 disabled:opacity-50"
              >
                <RefreshCw className={`w-4 h-4 ${syncing ? 'animate-spin' : ''}`} />
                <span>Sincronizar desde Google Sheets enlazado</span>
              </button>
            )}
            <div className="pt-2 border-t border-slate-100 space-y-2">
              <label className="block text-xs font-bold text-slate-700">O subir archivo Excel (.xlsx):</label>
              <input
                type="file"
                accept=".xlsx"
                onChange={(e) => setSyncFile(e.target.files?.[0] || null)}
                className="block w-full text-xs text-slate-600 file:mr-3 file:py-1.5 file:px-3 file:rounded-lg file:border-0 file:bg-slate-100 file:font-semibold"
              />
              <button
                type="button"
                disabled={syncing || !syncFile}
                onClick={() => handleSync(true)}
                className="w-full py-2.5 px-4 bg-slate-900 hover:bg-slate-800 text-white font-bold text-xs rounded-xl flex items-center justify-center space-x-2 disabled:opacity-50"
              >
                <Upload className="w-4 h-4" />
                <span>{syncing ? 'Sincronizando...' : 'Importar nombres desde archivo .xlsx'}</span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* ==================== MODAL: RELACIONAR CON USUARIO OMEGA ==================== */}
      {linkTarget && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-3 sm:p-4">
          <form
            onSubmit={handleConfirmLink}
            className="bg-white rounded-2xl max-w-3xl w-full shadow-2xl border border-slate-200 overflow-hidden flex flex-col max-h-[90dvh]"
          >
            <div className="px-5 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50 shrink-0">
              <div>
                <h3 className="font-bold text-slate-900 text-base flex items-center space-x-2">
                  <UserCheck className="w-4 h-4 text-amber-600" />
                  <span>
                    {linkTarget.origen === 'OMEGA_VINCULADO'
                      ? 'Administrar relación con Usuario Omega'
                      : 'Relacionar con Usuario Omega'}
                  </span>
                </h3>
                <p className="text-xs text-slate-500 mt-0.5">
                  Registro Excel: <strong className="text-slate-800">{linkTarget.nombreExcel || linkTarget.nombreCompleto}</strong>
                </p>
              </div>
              <button
                type="button"
                onClick={() => setLinkTarget(null)}
                aria-label="Cerrar selector"
                className="p-1.5 text-slate-400 hover:text-slate-700 rounded-lg"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            <div className="p-4 sm:p-5 space-y-4 overflow-y-auto flex-1">
              {linkTarget.origen === 'OMEGA_VINCULADO' && (
                <div className="p-3 rounded-xl bg-indigo-50 border border-indigo-200 flex flex-col sm:flex-row sm:items-center justify-between gap-2 text-xs">
                  <div>
                    <p className="text-indigo-700 font-semibold">Relación actual:</p>
                    <p className="font-bold text-indigo-950">
                      {linkTarget.usuarioNombre || linkTarget.nombreCompleto}
                      {linkTarget.usuarioUserName ? ` (@${linkTarget.usuarioUserName})` : ''}
                    </p>
                  </div>
                  <button
                    type="button"
                    disabled={linking}
                    onClick={handleQuitarRelacion}
                    className="px-3 py-1.5 rounded-lg bg-white border border-rose-300 text-rose-700 hover:bg-rose-50 font-bold text-xs shrink-0 disabled:opacity-50"
                  >
                    Quitar relación
                  </button>
                </div>
              )}

              {/* Buscador + Selección actual */}
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
                <div className="relative flex-1">
                  <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                  <input
                    type="text"
                    value={omegaSearch}
                    onChange={(e) => {
                      setOmegaSearch(e.target.value);
                      setOmegaPage(1);
                    }}
                    placeholder="Buscar por nombre completo o usuario..."
                    className="w-full pl-9 pr-8 py-2.5 bg-slate-50 border border-slate-300 rounded-xl text-sm focus:ring-2 focus:ring-amber-500 focus:outline-none"
                  />
                  {omegaSearch && (
                    <button
                      type="button"
                      onClick={() => {
                        setOmegaSearch('');
                        setOmegaPage(1);
                      }}
                      aria-label="Limpiar búsqueda"
                      className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600"
                    >
                      <X className="w-4 h-4" />
                    </button>
                  )}
                </div>

                <div className="px-3 py-2 rounded-xl bg-amber-50 border border-amber-200 text-xs shrink-0">
                  {selectedOmegaUser ? (
                    <span className="font-bold text-amber-950">
                      Seleccionado: {selectedOmegaUser.nombreCompleto}
                    </span>
                  ) : (
                    <span className="text-amber-800 font-medium">Selecciona 1 usuario de la tabla</span>
                  )}
                </div>
              </div>

              {/* Tabla de usuarios Omega (Desktop/Tablet) + Tarjetas (Móvil) */}
              {omegaCandidatosFiltrados.length === 0 ? (
                <div className="p-8 text-center bg-slate-50 rounded-xl border border-dashed border-slate-200 text-xs text-slate-500">
                  No se encontraron usuarios Omega que coincidan con "{omegaSearch}".
                </div>
              ) : (
                <>
                  <div className="hidden sm:block overflow-x-auto rounded-xl border border-slate-200">
                    <table className="w-full text-left border-collapse text-xs">
                      <thead>
                        <tr className="bg-slate-100 border-b border-slate-200 text-[11px] uppercase tracking-wider text-slate-600 font-bold">
                          <th className="py-2.5 px-3 w-10">Sel.</th>
                          <th className="py-2.5 px-3">Nombre completo</th>
                          <th className="py-2.5 px-3">Usuario</th>
                          <th className="py-2.5 px-3">Estado</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100">
                        {omegaPaginados.map((om) => {
                          const isSelected = linkOmegaId === om.id;
                          const alreadyLinkedOther = om.origen === 'OMEGA_VINCULADO' && om.id !== linkTarget.id;
                          return (
                            <tr
                              key={om.id}
                              onClick={() => {
                                if (!alreadyLinkedOther) setLinkOmegaId(om.id);
                              }}
                              className={`transition ${
                                alreadyLinkedOther
                                  ? 'opacity-55 bg-slate-50 cursor-not-allowed'
                                  : isSelected
                                  ? 'bg-amber-50 hover:bg-amber-100/70 cursor-pointer'
                                  : 'hover:bg-slate-50 cursor-pointer'
                              }`}
                            >
                              <td className="py-2.5 px-3">
                                <input
                                  type="radio"
                                  name="usuarioOmegaSeleccionado"
                                  checked={isSelected}
                                  disabled={alreadyLinkedOther}
                                  onChange={() => setLinkOmegaId(om.id)}
                                  aria-label={`Seleccionar a ${om.nombreCompleto}`}
                                  className="text-amber-600 focus:ring-amber-500 cursor-pointer"
                                />
                              </td>
                              <td className="py-2.5 px-3 font-bold text-slate-900">{om.nombreCompleto}</td>
                              <td className="py-2.5 px-3 text-slate-600">
                                {om.usuarioUserName ? `@${om.usuarioUserName}` : '—'}
                              </td>
                              <td className="py-2.5 px-3">
                                {alreadyLinkedOther ? (
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-200 text-slate-700">
                                    Vinculado ({om.nombreExcel})
                                  </span>
                                ) : isSelected ? (
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-amber-200 text-amber-950">
                                    Seleccionado
                                  </span>
                                ) : (
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-emerald-50 text-emerald-700">
                                    Disponible
                                  </span>
                                )}
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>

                  {/* Tarjetas Móvil */}
                  <div className="sm:hidden space-y-2">
                    {omegaPaginados.map((om) => {
                      const isSelected = linkOmegaId === om.id;
                      const alreadyLinkedOther = om.origen === 'OMEGA_VINCULADO' && om.id !== linkTarget.id;
                      return (
                        <button
                          key={om.id}
                          type="button"
                          disabled={alreadyLinkedOther}
                          onClick={() => setLinkOmegaId(om.id)}
                          className={`w-full text-left p-3 rounded-xl border transition flex items-center justify-between gap-2 ${
                            alreadyLinkedOther
                              ? 'opacity-55 bg-slate-50 border-slate-200'
                              : isSelected
                              ? 'bg-amber-50 border-amber-400 ring-1 ring-amber-400'
                              : 'bg-white border-slate-200'
                          }`}
                        >
                          <div className="min-w-0">
                            <p className="font-bold text-slate-900 text-xs truncate">{om.nombreCompleto}</p>
                            <p className="text-[11px] text-slate-500">
                              {om.usuarioUserName ? `@${om.usuarioUserName}` : 'Usuario Omega'}
                            </p>
                          </div>
                          {alreadyLinkedOther ? (
                            <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-200 text-slate-700 shrink-0">
                              Vinculado
                            </span>
                          ) : isSelected ? (
                            <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-amber-500 text-slate-950 shrink-0">
                              Seleccionado
                            </span>
                          ) : null}
                        </button>
                      );
                    })}
                  </div>

                  {/* Paginación */}
                  {omegaTotalPages > 1 && (
                    <div className="flex items-center justify-between pt-1 text-xs text-slate-600">
                      <span>
                        Mostrando {(safeOmegaPage - 1) * OMEGA_SELECTOR_PAGE_SIZE + 1}–
                        {Math.min(safeOmegaPage * OMEGA_SELECTOR_PAGE_SIZE, omegaCandidatosFiltrados.length)} de{' '}
                        {omegaCandidatosFiltrados.length}
                      </span>
                      <div className="flex items-center space-x-1.5">
                        <button
                          type="button"
                          disabled={safeOmegaPage <= 1}
                          onClick={() => setOmegaPage((p) => Math.max(1, p - 1))}
                          className="px-2.5 py-1 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 disabled:opacity-40 font-semibold"
                        >
                          Anterior
                        </button>
                        <span className="px-2 font-bold">
                          {safeOmegaPage} / {omegaTotalPages}
                        </span>
                        <button
                          type="button"
                          disabled={safeOmegaPage >= omegaTotalPages}
                          onClick={() => setOmegaPage((p) => Math.min(omegaTotalPages, p + 1))}
                          className="px-2.5 py-1 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 disabled:opacity-40 font-semibold"
                        >
                          Siguiente
                        </button>
                      </div>
                    </div>
                  )}
                </>
              )}
            </div>

            <div className="px-5 py-3.5 border-t border-slate-100 bg-slate-50 flex flex-wrap justify-end gap-2 shrink-0">
              <button
                type="button"
                onClick={() => setLinkTarget(null)}
                className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-200 rounded-xl"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={linking || !linkOmegaId || (linkTarget.origen === 'OMEGA_VINCULADO' && linkOmegaId === linkTarget.id)}
                className="px-4 py-2 bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs rounded-xl disabled:opacity-50"
              >
                {linking ? 'Guardando...' : 'Confirmar selección'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* ==================== MODAL: REGISTRAR PAGO ==================== */}
      {payTarget && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <form onSubmit={handleConfirmPay} className="bg-white rounded-2xl max-w-md w-full p-5 shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="font-bold text-slate-900 text-base">Registrar Pago de Retiro</h3>
              <button type="button" onClick={() => setPayTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <div className="text-xs space-y-3">
              <div className="p-3 rounded-xl bg-slate-50 border border-slate-200 flex items-center justify-between">
                <div>
                  <p className="font-bold text-slate-900 text-sm">{payTarget.nombreCompleto}</p>
                  <p className="text-[11px] text-slate-500">
                    {payTarget.esOmega ? 'Se aplicará a su deuda existente en Deudas' : 'Participante externo (entrada directa a Caja)'}
                  </p>
                </div>
                <div className="text-right">
                  <p className="text-[10px] text-slate-500">Pendiente</p>
                  <p className="font-extrabold text-rose-700">{formatMoney(payTarget.saldoPendiente)}</p>
                </div>
              </div>

              <div className="grid grid-cols-2 gap-2">
                {(['EFECTIVO', 'TRANSFERENCIA'] as const).map((m) => (
                  <button
                    key={m}
                    type="button"
                    onClick={() => setPayForma(m)}
                    className={`py-2 px-3 rounded-xl border font-bold text-xs ${
                      payForma === m
                        ? 'bg-slate-900 text-white border-slate-900'
                        : 'bg-white text-slate-700 border-slate-300'
                    }`}
                  >
                    {m === 'EFECTIVO' ? 'Efectivo' : 'Transferencia'}
                  </button>
                ))}
              </div>

              <div>
                <label className="block font-bold text-slate-700 mb-1">Caja destino *</label>
                <select
                  required
                  value={payCajaId}
                  onChange={(e) => setPayCajaId(Number(e.target.value))}
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl bg-white"
                >
                  {cajasCompatibles.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.nombre} ({formatMoney(c.saldoActual)})
                    </option>
                  ))}
                </select>
              </div>

              <div className="grid grid-cols-2 gap-2">
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Importe *</label>
                  <input
                    type="number"
                    step="0.01"
                    min="0.01"
                    max={payTarget.saldoPendiente}
                    required
                    value={payImporte}
                    onChange={(e) => setPayImporte(e.target.value)}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl"
                  />
                </div>
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Fecha *</label>
                  <input
                    type="date"
                    required
                    value={payFecha}
                    onChange={(e) => setPayFecha(e.target.value)}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl"
                  />
                </div>
              </div>
            </div>
            <div className="flex justify-end space-x-2 pt-2 border-t border-slate-100">
              <button type="button" onClick={() => setPayTarget(null)} className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-xl">
                Cancelar
              </button>
              <button type="submit" disabled={paying || !payCajaId} className="px-4 py-2 bg-emerald-600 hover:bg-emerald-700 text-white font-bold text-xs rounded-xl disabled:opacity-50">
                {paying ? 'Registrando...' : 'Confirmar Pago'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* ==================== MODAL: CORREGIR NOMBRE DE PARTICIPANTE ==================== */}
      {editNameTarget && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <form onSubmit={handleConfirmEditName} className="bg-white rounded-2xl max-w-md w-full p-5 shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="font-bold text-slate-900 text-base">Corregir Nombre del Participante</h3>
              <button type="button" onClick={() => setEditNameTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <div className="text-xs space-y-3">
              <div className="p-3 rounded-xl bg-slate-50 border border-slate-200">
                <p className="text-slate-500">Valor actual:</p>
                <p className="font-bold text-slate-900">{editNameTarget.nombreCompleto}</p>
              </div>
              <div>
                <label className="block font-bold text-slate-700 mb-1">Nombre completo correcto *</label>
                <input
                  type="text"
                  required
                  value={editNameValue}
                  onChange={(e) => setEditNameValue(e.target.value)}
                  placeholder="Nombre(s) Apellido Paterno Apellido Materno"
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
                <p className="text-[11px] text-slate-500 mt-1">
                  Se conservarán todos los pagos y asistencias ya registrados para este participante.
                </p>
              </div>
            </div>
            <div className="flex justify-end space-x-2 pt-2 border-t border-slate-100">
              <button type="button" onClick={() => setEditNameTarget(null)} className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-xl">
                Cancelar
              </button>
              <button type="submit" disabled={savingName} className="px-4 py-2 bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs rounded-xl disabled:opacity-50">
                {savingName ? 'Guardando...' : 'Guardar Nombre'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* ==================== MODAL: CONFIRMAR ELIMINAR RETIRO ==================== */}
      {deleteTarget && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl max-w-md w-full p-5 shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="font-bold text-rose-700 text-base flex items-center space-x-2">
                <Trash2 className="w-4 h-4" />
                <span>Eliminar Retiro</span>
              </h3>
              <button type="button" onClick={() => setDeleteTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <div className="text-xs text-slate-700 space-y-3">
              <p>
                ¿Estás seguro de que deseas eliminar el seguimiento del retiro{' '}
                <strong className="text-slate-900">"{deleteTarget.nombre}"</strong>?
              </p>
              <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-900 space-y-1">
                <p>
                  Pagos registrados en este seguimiento que serán eliminados y revertidos:{' '}
                  <strong>{deleteTarget.cantidadPagosSeguimiento}</strong>
                </p>
                <p>
                  Importe total a revertir en Cajas/Deudas:{' '}
                  <strong>{formatMoney(deleteTarget.montoPagosSeguimiento)}</strong>
                </p>
              </div>
              <div className="p-3 rounded-xl bg-amber-50 border border-amber-200 text-amber-900 text-[11px] leading-relaxed">
                Esta acción eliminará el seguimiento y revertirá únicamente los pagos registrados desde este retiro (ajustando saldos de Cajas y restaurando el saldo pendiente en Deudas si aplica).{' '}
                <strong>No se eliminarán</strong> la actividad de Deudas, los usuarios Omega ni movimientos ajenos a este retiro.
              </div>
            </div>
            <div className="flex justify-end space-x-2 pt-2 border-t border-slate-100">
              <button type="button" onClick={() => setDeleteTarget(null)} className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-xl">
                Cancelar
              </button>
              <button
                type="button"
                disabled={deleting}
                onClick={handleConfirmDeleteRetiro}
                className="px-4 py-2 bg-rose-600 hover:bg-rose-700 text-white font-bold text-xs rounded-xl disabled:opacity-50"
              >
                {deleting ? 'Eliminando...' : 'Sí, eliminar retiro'}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* ==================== MODAL: AGREGAR PARTICIPANTE MANUAL ==================== */}
      {showAddPartModal && detalle && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-3 sm:p-4">
          <form
            onSubmit={handleConfirmAddParticipant}
            className="bg-white rounded-2xl max-w-3xl w-full shadow-2xl border border-slate-200 overflow-hidden flex flex-col max-h-[90dvh]"
          >
            <div className="px-5 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50 shrink-0">
              <div>
                <h3 className="font-bold text-slate-900 text-base flex items-center space-x-2">
                  <UserPlus className="w-4 h-4 text-emerald-600" />
                  <span>Agregar Participante</span>
                </h3>
                <p className="text-xs text-slate-500 mt-0.5">
                  Seguimiento: <strong className="text-slate-800">{detalle.resumen.nombre}</strong>
                </p>
              </div>
              <button
                type="button"
                onClick={() => setShowAddPartModal(false)}
                aria-label="Cerrar modal"
                className="p-1.5 text-slate-400 hover:text-slate-700 rounded-lg"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            <div className="p-4 sm:p-5 space-y-4 overflow-y-auto flex-1 text-xs">
              <div>
                <label className="block font-bold text-slate-700 mb-1.5">Tipo de participante *</label>
                <div className="grid grid-cols-2 gap-2">
                  <button
                    type="button"
                    onClick={() => setAddPartTipo('EXTERNO')}
                    className={`py-2.5 px-3 rounded-xl border font-bold text-xs transition ${
                      addPartTipo === 'EXTERNO'
                        ? 'bg-slate-900 text-white border-slate-900'
                        : 'bg-white text-slate-700 border-slate-300 hover:bg-slate-50'
                    }`}
                  >
                    Participante externo
                  </button>
                  <button
                    type="button"
                    onClick={() => setAddPartTipo('OMEGA')}
                    className={`py-2.5 px-3 rounded-xl border font-bold text-xs transition ${
                      addPartTipo === 'OMEGA'
                        ? 'bg-slate-900 text-white border-slate-900'
                        : 'bg-white text-slate-700 border-slate-300 hover:bg-slate-50'
                    }`}
                  >
                    Usuario Omega
                  </button>
                </div>
              </div>

              {addPartTipo === 'EXTERNO' ? (
                <div className="space-y-2">
                  <label className="block font-bold text-slate-700">Nombre completo *</label>
                  <input
                    type="text"
                    required
                    value={addPartNombre}
                    onChange={(e) => setAddPartNombre(e.target.value)}
                    placeholder="Nombre(s) Apellido Paterno Apellido Materno"
                    className="w-full px-3 py-2.5 border border-slate-300 rounded-xl focus:ring-2 focus:ring-emerald-500 outline-none text-sm"
                  />
                  <p className="text-[11px] text-slate-500">
                    El participante externo existirá únicamente dentro de este seguimiento, no generará deuda en Deudas y se conservará al sincronizar Excel.
                  </p>
                </div>
              ) : (
                <div className="space-y-3">
                  <div className="relative">
                    <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                    <input
                      type="text"
                      value={addPartSearch}
                      onChange={(e) => {
                        setAddPartSearch(e.target.value);
                        setAddPartPage(1);
                      }}
                      placeholder="Buscar usuario Omega por nombre completo o usuario..."
                      className="w-full pl-9 pr-8 py-2.5 bg-slate-50 border border-slate-300 rounded-xl text-sm focus:ring-2 focus:ring-emerald-500 focus:outline-none"
                    />
                    {addPartSearch && (
                      <button
                        type="button"
                        onClick={() => {
                          setAddPartSearch('');
                          setAddPartPage(1);
                        }}
                        aria-label="Limpiar búsqueda"
                        className="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-slate-600"
                      >
                        <X className="w-4 h-4" />
                      </button>
                    )}
                  </div>

                  <div className="hidden sm:block overflow-x-auto rounded-xl border border-slate-200">
                    <table className="w-full text-left border-collapse text-xs">
                      <thead>
                        <tr className="bg-slate-100 border-b border-slate-200 text-[11px] uppercase tracking-wider text-slate-600 font-bold">
                          <th className="py-2.5 px-3 w-10">Sel.</th>
                          <th className="py-2.5 px-3">Nombre completo</th>
                          <th className="py-2.5 px-3">Usuario</th>
                          <th className="py-2.5 px-3">Estado</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-100">
                        {addPartPaginados.map((u) => {
                          const selected = addPartUsuarioId === u.usuarioId;
                          return (
                            <tr
                              key={u.usuarioId}
                              onClick={() => {
                                if (!u.yaEnSeguimiento) setAddPartUsuarioId(u.usuarioId);
                              }}
                              className={`transition ${
                                u.yaEnSeguimiento
                                  ? 'opacity-55 bg-slate-50 cursor-not-allowed'
                                  : selected
                                  ? 'bg-emerald-50 hover:bg-emerald-100/70 cursor-pointer'
                                  : 'hover:bg-slate-50 cursor-pointer'
                              }`}
                            >
                              <td className="py-2.5 px-3">
                                <input
                                  type="radio"
                                  name="nuevoParticipanteOmega"
                                  checked={selected}
                                  disabled={u.yaEnSeguimiento}
                                  onChange={() => setAddPartUsuarioId(u.usuarioId)}
                                  aria-label={`Seleccionar a ${u.nombreCompleto}`}
                                  className="text-emerald-600 focus:ring-emerald-500 cursor-pointer"
                                />
                              </td>
                              <td className="py-2.5 px-3 font-bold text-slate-900">{u.nombreCompleto}</td>
                              <td className="py-2.5 px-3 text-slate-600">@{u.userName}</td>
                              <td className="py-2.5 px-3">
                                {u.yaEnSeguimiento ? (
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-200 text-slate-700">
                                    Ya en seguimiento
                                  </span>
                                ) : selected ? (
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-200 text-emerald-950">
                                    Seleccionado
                                  </span>
                                ) : (
                                  <span className="px-2 py-0.5 rounded-full text-[10px] font-semibold bg-emerald-50 text-emerald-700">
                                    Disponible
                                  </span>
                                )}
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>

                  <div className="sm:hidden space-y-2">
                    {addPartPaginados.map((u) => {
                      const selected = addPartUsuarioId === u.usuarioId;
                      return (
                        <button
                          key={u.usuarioId}
                          type="button"
                          disabled={u.yaEnSeguimiento}
                          onClick={() => setAddPartUsuarioId(u.usuarioId)}
                          className={`w-full text-left p-3 rounded-xl border transition flex items-center justify-between gap-2 ${
                            u.yaEnSeguimiento
                              ? 'opacity-55 bg-slate-50 border-slate-200'
                              : selected
                              ? 'bg-emerald-50 border-emerald-400 ring-1 ring-emerald-400'
                              : 'bg-white border-slate-200'
                          }`}
                        >
                          <div className="min-w-0">
                            <p className="font-bold text-slate-900 text-xs truncate">{u.nombreCompleto}</p>
                            <p className="text-[11px] text-slate-500">@{u.userName}</p>
                          </div>
                          {u.yaEnSeguimiento ? (
                            <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-slate-200 text-slate-700 shrink-0">
                              Ya en seguimiento
                            </span>
                          ) : selected ? (
                            <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-600 text-white shrink-0">
                              Seleccionado
                            </span>
                          ) : null}
                        </button>
                      );
                    })}
                  </div>

                  {addPartTotalPages > 1 && (
                    <div className="flex items-center justify-between pt-1 text-xs text-slate-600">
                      <span>
                        Mostrando {(safeAddPartPage - 1) * 8 + 1}–
                        {Math.min(safeAddPartPage * 8, addPartFiltrados.length)} de {addPartFiltrados.length}
                      </span>
                      <div className="flex items-center space-x-1.5">
                        <button
                          type="button"
                          disabled={safeAddPartPage <= 1}
                          onClick={() => setAddPartPage((p) => Math.max(1, p - 1))}
                          className="px-2.5 py-1 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 disabled:opacity-40 font-semibold"
                        >
                          Anterior
                        </button>
                        <span className="px-2 font-bold">
                          {safeAddPartPage} / {addPartTotalPages}
                        </span>
                        <button
                          type="button"
                          disabled={safeAddPartPage >= addPartTotalPages}
                          onClick={() => setAddPartPage((p) => Math.min(addPartTotalPages, p + 1))}
                          className="px-2.5 py-1 rounded-lg border border-slate-200 bg-white hover:bg-slate-50 disabled:opacity-40 font-semibold"
                        >
                          Siguiente
                        </button>
                      </div>
                    </div>
                  )}
                </div>
              )}
            </div>

            <div className="px-5 py-3.5 border-t border-slate-100 bg-slate-50 flex justify-end gap-2 shrink-0">
              <button
                type="button"
                onClick={() => setShowAddPartModal(false)}
                className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-200 rounded-xl"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={
                  addingPart ||
                  (addPartTipo === 'EXTERNO' ? !addPartNombre.trim() : !addPartUsuarioId)
                }
                className="px-4 py-2 bg-emerald-600 hover:bg-emerald-700 text-white font-bold text-xs rounded-xl disabled:opacity-50"
              >
                {addingPart ? 'Agregando...' : 'Agregar participante'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
};
