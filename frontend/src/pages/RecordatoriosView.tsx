import React, { useEffect, useState } from 'react';
import {
  BellRing,
  Plus,
  Pencil,
  Pause,
  Play,
  Trash2,
  Clock,
  CheckCircle2,
  AlertCircle,
  X,
  History,
  Send,
  Smartphone,
  Bell
} from 'lucide-react';
import {
  RecordatorioEjecucion,
  RecordatorioItem,
  RecordatoriosResumenResponse
} from '../types';
import { api } from '../services/api';
import { useAuth } from '../context/AuthContext';

const DIAS_SEMANA = [
  { value: 1, label: 'Lunes' },
  { value: 2, label: 'Martes' },
  { value: 3, label: 'Miércoles' },
  { value: 4, label: 'Jueves' },
  { value: 5, label: 'Viernes' },
  { value: 6, label: 'Sábado' },
  { value: 0, label: 'Domingo' },
];

const DEFAULT_TITULO = 'Recordatorio de deuda pendiente';
const DEFAULT_MENSAJE =
  'Hola, recuerda que tienes un saldo pendiente en Omega. Ingresa a la plataforma para consultar los detalles de tu deuda.';

export const RecordatoriosView: React.FC = () => {
  const { isAdmin, canAccessModule } = useAuth();
  const canCrear = isAdmin || canAccessModule('recordatorios_crear');
  const canEditar = isAdmin || canAccessModule('recordatorios_editar');
  const canEliminar = isAdmin || canAccessModule('recordatorios_eliminar');
  const canHistorial = isAdmin || canAccessModule('recordatorios_historial') || canAccessModule('recordatorios_consultar');

  const [tab, setTab] = useState<'lista' | 'historial'>('lista');
  const [resumen, setResumen] = useState<RecordatoriosResumenResponse | null>(null);
  const [historial, setHistorial] = useState<RecordatorioEjecucion[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  // Modal Crear / Editar
  const [showModal, setShowModal] = useState(false);
  const [editing, setEditing] = useState<RecordatorioItem | null>(null);
  const [nombre, setNombre] = useState('');
  const [descripcion, setDescripcion] = useState('');
  const [tipoRecordatorio, setTipoRecordatorio] = useState('DEUDAS_PENDIENTES');
  const [frecuencia, setFrecuencia] = useState('SEMANAL');
  const [diaSemana, setDiaSemana] = useState(3);
  const [horaEnvio, setHoraEnvio] = useState('19:00');
  const [enviarPush, setEnviarPush] = useState(true);
  const [enviarCampanita, setEnviarCampanita] = useState(true);
  const [tituloNotif, setTituloNotif] = useState(DEFAULT_TITULO);
  const [mensajeNotif, setMensajeNotif] = useState(DEFAULT_MENSAJE);
  const [activo, setActivo] = useState(true);
  const [saving, setSaving] = useState(false);

  // Modal Eliminar
  const [deleteTarget, setDeleteTarget] = useState<RecordatorioItem | null>(null);
  const [deleting, setDeleting] = useState(false);

  // Modal Detalle de Ejecución
  const [ejDetalle, setEjDetalle] = useState<RecordatorioEjecucion | null>(null);
  const [runningId, setRunningId] = useState<number | null>(null);

  const showToast = (msg: string) => {
    setToast(msg);
    window.setTimeout(() => setToast(null), 4500);
  };

  const loadData = async () => {
    setLoading(true);
    setError(null);
    try {
      const [resData, histData] = await Promise.all([
        api.getRecordatorios(),
        canHistorial ? api.getHistorialRecordatorios() : Promise.resolve([]),
      ]);
      setResumen(resData);
      setHistorial(histData);
    } catch (err: any) {
      setError(err.message || 'No se pudieron cargar los recordatorios.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const openCreate = () => {
    setEditing(null);
    setNombre('');
    setDescripcion('');
    setTipoRecordatorio('DEUDAS_PENDIENTES');
    setFrecuencia('SEMANAL');
    setDiaSemana(3);
    setHoraEnvio('19:00');
    setEnviarPush(true);
    setEnviarCampanita(true);
    setTituloNotif(DEFAULT_TITULO);
    setMensajeNotif(DEFAULT_MENSAJE);
    setActivo(true);
    setError(null);
    setShowModal(true);
  };

  const openEdit = (r: RecordatorioItem) => {
    setEditing(r);
    setNombre(r.nombre);
    setDescripcion(r.descripcion || '');
    setTipoRecordatorio(r.tipoRecordatorio);
    setFrecuencia(r.frecuencia);
    setDiaSemana(r.diaSemana);
    setHoraEnvio(r.horaEnvio);
    setEnviarPush(r.enviarPush);
    setEnviarCampanita(r.enviarCampanita);
    setTituloNotif(r.tituloNotificacion);
    setMensajeNotif(r.mensajeNotificacion);
    setActivo(r.activo);
    setError(null);
    setShowModal(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!nombre.trim()) {
      setError('El nombre del recordatorio es obligatorio.');
      return;
    }
    if (!enviarPush && !enviarCampanita) {
      setError('Debes activar al menos un canal (Push o Campanita).');
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const payload = {
        nombre: nombre.trim(),
        descripcion: descripcion.trim() || undefined,
        tipoRecordatorio,
        frecuencia,
        diaSemana,
        horaEnvio,
        zonaHoraria: 'America/Merida',
        enviarPush,
        enviarCampanita,
        tituloNotificacion: tituloNotif.trim(),
        mensajeNotificacion: mensajeNotif.trim(),
        activo,
      };
      if (editing) {
        await api.updateRecordatorio(editing.id, payload);
        showToast('Recordatorio actualizado correctamente.');
      } else {
        await api.createRecordatorio(payload);
        showToast('Recordatorio programado correctamente.');
      }
      setShowModal(false);
      await loadData();
    } catch (err: any) {
      setError(err.message || 'No se pudo guardar el recordatorio.');
    } finally {
      setSaving(false);
    }
  };

  const handleToggle = async (r: RecordatorioItem) => {
    try {
      await api.toggleRecordatorio(r.id);
      showToast(r.activo ? `Recordatorio "${r.nombre}" pausado.` : `Recordatorio "${r.nombre}" activado.`);
      await loadData();
    } catch (err: any) {
      setError(err.message || 'No se pudo cambiar el estado.');
    }
  };

  const handleEjecutarAhora = async (r: RecordatorioItem) => {
    setRunningId(r.id);
    setError(null);
    try {
      const ej = await api.ejecutarRecordatorioAhora(r.id);
      showToast(`Ejecutado "${r.nombre}": ${ej.enviadasCorrectamente} enviada(s) de ${ej.totalDestinatarios} destinatario(s).`);
      await loadData();
    } catch (err: any) {
      setError(err.message || 'No se pudo ejecutar el recordatorio.');
    } finally {
      setRunningId(null);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      await api.deleteRecordatorio(deleteTarget.id);
      showToast(`Recordatorio "${deleteTarget.nombre}" eliminado.`);
      setDeleteTarget(null);
      await loadData();
    } catch (err: any) {
      setError(err.message || 'No se pudo eliminar el recordatorio.');
    } finally {
      setDeleting(false);
    }
  };

  const proximoEnvioGlobal = resumen?.recordatorios
    .filter((r) => r.activo && r.proximoEnvioUtc)
    .sort((a, b) => new Date(a.proximoEnvioUtc!).getTime() - new Date(b.proximoEnvioUtc!).getTime())[0];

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

      {/* Encabezado */}
      <div className="bg-white p-5 rounded-2xl border border-slate-200 shadow-xs flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3">
        <div>
          <h2 className="text-lg font-bold text-slate-900 flex items-center space-x-2">
            <BellRing className="w-5 h-5 text-amber-600" />
            <span>Recordatorios Automáticos</span>
          </h2>
          <p className="text-xs text-slate-500 mt-1">
            Programa notificaciones semanales (Push y campanita interna) en horario America/Merida para usuarios con saldo pendiente.
          </p>
        </div>
        {canCrear && (
          <button
            type="button"
            onClick={openCreate}
            className="px-4 py-2.5 bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs rounded-xl shadow-sm transition flex items-center justify-center space-x-2 shrink-0 cursor-pointer"
          >
            <Plus className="w-4 h-4" />
            <span>Nuevo recordatorio</span>
          </button>
        )}
      </div>

      {/* KPIs */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
        <div className="bg-white p-4 rounded-2xl border border-slate-200 shadow-xs">
          <p className="text-xs text-slate-500 font-semibold">Total de recordatorios</p>
          <p className="text-2xl font-extrabold text-slate-900 mt-1">{resumen?.total ?? 0}</p>
        </div>
        <div className="bg-emerald-50 p-4 rounded-2xl border border-emerald-200 shadow-xs">
          <p className="text-xs text-emerald-700 font-semibold">Recordatorios activos</p>
          <p className="text-2xl font-extrabold text-emerald-900 mt-1">{resumen?.activos ?? 0}</p>
        </div>
        <div className="bg-slate-100 p-4 rounded-2xl border border-slate-200 shadow-xs">
          <p className="text-xs text-slate-600 font-semibold">Recordatorios pausados</p>
          <p className="text-2xl font-extrabold text-slate-800 mt-1">{resumen?.pausados ?? 0}</p>
        </div>
        <div className="bg-amber-50 p-4 rounded-2xl border border-amber-200 shadow-xs">
          <p className="text-xs text-amber-800 font-semibold">Próximo envío</p>
          <p className="text-xs sm:text-sm font-extrabold text-amber-950 mt-1.5 truncate">
            {proximoEnvioGlobal ? proximoEnvioGlobal.proximoEnvioLocalTexto : 'Sin envíos activos'}
          </p>
        </div>
      </div>

      {/* Tabs */}
      <div className="flex space-x-2 border-b border-slate-200">
        <button
          type="button"
          onClick={() => setTab('lista')}
          className={`px-4 py-2.5 text-xs font-bold border-b-2 transition flex items-center space-x-1.5 cursor-pointer ${
            tab === 'lista' ? 'border-amber-500 text-slate-900' : 'border-transparent text-slate-500 hover:text-slate-700'
          }`}
        >
          <BellRing className="w-4 h-4" />
          <span>Recordatorios ({resumen?.total ?? 0})</span>
        </button>
        {canHistorial && (
          <button
            type="button"
            onClick={() => setTab('historial')}
            className={`px-4 py-2.5 text-xs font-bold border-b-2 transition flex items-center space-x-1.5 cursor-pointer ${
              tab === 'historial' ? 'border-amber-500 text-slate-900' : 'border-transparent text-slate-500 hover:text-slate-700'
            }`}
          >
            <History className="w-4 h-4" />
            <span>Historial de ejecuciones ({historial.length})</span>
          </button>
        )}
      </div>

      {loading ? (
        <div className="bg-white p-10 rounded-2xl border border-slate-200 text-center text-sm text-slate-500">
          Cargando recordatorios...
        </div>
      ) : tab === 'lista' ? (
        !resumen || resumen.recordatorios.length === 0 ? (
          <div className="bg-white p-10 rounded-2xl border border-slate-200 text-center">
            <BellRing className="w-10 h-10 text-slate-300 mx-auto mb-3" />
            <p className="text-sm font-semibold text-slate-700">No hay recordatorios programados</p>
            <p className="text-xs text-slate-500 mt-1">Crea uno para enviar avisos automáticos de deudas pendientes.</p>
          </div>
        ) : (
          <>
            {/* Tabla Desktop */}
            <div className="hidden lg:block bg-white rounded-2xl border border-slate-200 shadow-xs overflow-x-auto">
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="bg-slate-50 border-b border-slate-200 text-[11px] font-bold text-slate-600 uppercase">
                    <th className="py-3 px-4">Nombre</th>
                    <th className="py-3 px-4">Tipo</th>
                    <th className="py-3 px-4">Frecuencia</th>
                    <th className="py-3 px-4">Día y hora</th>
                    <th className="py-3 px-4">Canales</th>
                    <th className="py-3 px-4">Próximo envío</th>
                    <th className="py-3 px-4">Estado</th>
                    <th className="py-3 px-4 text-right">Acciones</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {resumen.recordatorios.map((r) => (
                    <tr key={r.id} className="hover:bg-slate-50/70">
                      <td className="py-3 px-4">
                        <p className="font-bold text-slate-900">{r.nombre}</p>
                        {r.descripcion && <p className="text-[11px] text-slate-500">{r.descripcion}</p>}
                      </td>
                      <td className="py-3 px-4">
                        <span className="px-2 py-0.5 rounded-full text-[10px] font-bold bg-indigo-100 text-indigo-800">
                          Deudas pendientes
                        </span>
                      </td>
                      <td className="py-3 px-4 font-semibold text-slate-700">{r.frecuencia}</td>
                      <td className="py-3 px-4 text-slate-700">
                        {r.diaSemanaNombre} · <strong>{r.horaEnvio}</strong>
                      </td>
                      <td className="py-3 px-4">
                        <div className="flex items-center gap-1.5">
                          {r.enviarPush && (
                            <span className="px-2 py-0.5 rounded bg-sky-100 text-sky-800 text-[10px] font-bold">Push</span>
                          )}
                          {r.enviarCampanita && (
                            <span className="px-2 py-0.5 rounded bg-amber-100 text-amber-800 text-[10px] font-bold">Campanita</span>
                          )}
                        </div>
                      </td>
                      <td className="py-3 px-4 text-slate-600">{r.proximoEnvioLocalTexto}</td>
                      <td className="py-3 px-4">
                        <span
                          className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                            r.activo ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-200 text-slate-700'
                          }`}
                        >
                          {r.activo ? 'Activo' : 'Pausado'}
                        </span>
                      </td>
                      <td className="py-3 px-4 text-right space-x-1 whitespace-nowrap">
                        {canEditar && (
                          <>
                            <button
                              type="button"
                              onClick={() => handleEjecutarAhora(r)}
                              disabled={runningId === r.id}
                              title="Ejecutar envío ahora"
                              className="p-1.5 rounded-lg bg-indigo-50 hover:bg-indigo-100 text-indigo-700 disabled:opacity-50"
                            >
                              <Send className="w-3.5 h-3.5" />
                            </button>
                            <button
                              type="button"
                              onClick={() => openEdit(r)}
                              title="Editar"
                              className="p-1.5 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-700"
                            >
                              <Pencil className="w-3.5 h-3.5" />
                            </button>
                            <button
                              type="button"
                              onClick={() => handleToggle(r)}
                              title={r.activo ? 'Pausar' : 'Activar'}
                              className="p-1.5 rounded-lg bg-amber-50 hover:bg-amber-100 text-amber-800"
                            >
                              {r.activo ? <Pause className="w-3.5 h-3.5" /> : <Play className="w-3.5 h-3.5" />}
                            </button>
                          </>
                        )}
                        {canEliminar && (
                          <button
                            type="button"
                            onClick={() => setDeleteTarget(r)}
                            title="Eliminar"
                            className="p-1.5 rounded-lg bg-rose-50 hover:bg-rose-100 text-rose-700"
                          >
                            <Trash2 className="w-3.5 h-3.5" />
                          </button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            {/* Tarjetas Móvil / Tablet */}
            <div className="lg:hidden space-y-3">
              {resumen.recordatorios.map((r) => (
                <div key={r.id} className="bg-white rounded-2xl border border-slate-200 p-4 shadow-xs space-y-3">
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <h3 className="font-bold text-slate-900 text-sm">{r.nombre}</h3>
                      <p className="text-[11px] text-slate-500">
                        {r.diaSemanaNombre} · {r.horaEnvio} ({r.zonaHoraria})
                      </p>
                    </div>
                    <span
                      className={`px-2 py-0.5 rounded-full text-[10px] font-bold shrink-0 ${
                        r.activo ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-200 text-slate-700'
                      }`}
                    >
                      {r.activo ? 'Activo' : 'Pausado'}
                    </span>
                  </div>
                  <div className="flex flex-wrap items-center gap-1.5 text-[11px]">
                    {r.enviarPush && <span className="px-2 py-0.5 rounded bg-sky-100 text-sky-800 font-bold">Push</span>}
                    {r.enviarCampanita && <span className="px-2 py-0.5 rounded bg-amber-100 text-amber-800 font-bold">Campanita</span>}
                    <span className="text-slate-500 ml-auto">Próx.: {r.proximoEnvioLocalTexto}</span>
                  </div>
                  {(canEditar || canEliminar) && (
                    <div className="flex flex-wrap gap-2 pt-2 border-t border-slate-100">
                      {canEditar && (
                        <>
                          <button type="button" onClick={() => openEdit(r)} className="flex-1 py-1.5 px-2.5 rounded-lg bg-slate-100 text-slate-700 text-xs font-bold">
                            Editar
                          </button>
                          <button type="button" onClick={() => handleToggle(r)} className="flex-1 py-1.5 px-2.5 rounded-lg bg-amber-100 text-amber-900 text-xs font-bold">
                            {r.activo ? 'Pausar' : 'Activar'}
                          </button>
                        </>
                      )}
                      {canEliminar && (
                        <button type="button" onClick={() => setDeleteTarget(r)} className="py-1.5 px-3 rounded-lg bg-rose-50 text-rose-700 text-xs font-bold">
                          Eliminar
                        </button>
                      )}
                    </div>
                  )}
                </div>
              ))}
            </div>
          </>
        )
      ) : (
        /* Historial de ejecuciones */
        <div className="bg-white rounded-2xl border border-slate-200 shadow-xs overflow-x-auto">
          {historial.length === 0 ? (
            <div className="p-8 text-center text-xs text-slate-500">Aún no hay ejecuciones registradas.</div>
          ) : (
            <table className="w-full text-left border-collapse text-xs">
              <thead>
                <tr className="bg-slate-50 border-b border-slate-200 text-[11px] font-bold text-slate-600 uppercase">
                  <th className="py-3 px-4">Fecha ejecución</th>
                  <th className="py-3 px-4">Recordatorio</th>
                  <th className="py-3 px-4">Destinatarios</th>
                  <th className="py-3 px-4">Enviadas / Fallidas</th>
                  <th className="py-3 px-4">Canales</th>
                  <th className="py-3 px-4">Estado</th>
                  <th className="py-3 px-4 text-right">Detalle</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {historial.map((ej) => (
                  <tr key={ej.id} className="hover:bg-slate-50/70">
                    <td className="py-2.5 px-4 text-slate-600">{new Date(ej.fechaEjecucionUtc).toLocaleString('es-MX')}</td>
                    <td className="py-2.5 px-4 font-bold text-slate-900">{ej.recordatorioNombre}</td>
                    <td className="py-2.5 px-4 font-semibold">{ej.totalDestinatarios}</td>
                    <td className="py-2.5 px-4">
                      <span className="text-emerald-700 font-bold">{ej.enviadasCorrectamente}</span> /{' '}
                      <span className="text-rose-700 font-bold">{ej.fallidas}</span>
                    </td>
                    <td className="py-2.5 px-4 text-slate-700">{ej.canalesUtilizados}</td>
                    <td className="py-2.5 px-4">
                      <span
                        className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                          ej.estado === 'COMPLETADO'
                            ? 'bg-emerald-100 text-emerald-800'
                            : ej.estado === 'CON_ERRORES'
                            ? 'bg-rose-100 text-rose-800'
                            : 'bg-slate-200 text-slate-700'
                        }`}
                      >
                        {ej.estado}
                      </span>
                    </td>
                    <td className="py-2.5 px-4 text-right">
                      <button
                        type="button"
                        onClick={() => setEjDetalle(ej)}
                        className="px-2.5 py-1 rounded-lg bg-slate-100 hover:bg-slate-200 text-slate-700 font-bold text-[11px]"
                      >
                        Ver detalle
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {/* ==================== MODAL: CREAR / EDITAR RECORDATORIO ==================== */}
      {showModal && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <form onSubmit={handleSave} className="bg-white rounded-2xl max-w-lg w-full shadow-2xl overflow-hidden flex flex-col max-h-[92dvh]">
            <div className="px-5 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50 shrink-0">
              <h3 className="font-bold text-slate-900 text-base">
                {editing ? 'Editar Recordatorio' : 'Nuevo Recordatorio'}
              </h3>
              <button type="button" onClick={() => setShowModal(false)} aria-label="Cerrar" className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>

            <div className="p-5 space-y-3.5 overflow-y-auto flex-1 text-xs">
              <div>
                <label className="block font-bold text-slate-700 mb-1">Nombre del recordatorio *</label>
                <input
                  type="text"
                  required
                  value={nombre}
                  onChange={(e) => setNombre(e.target.value)}
                  placeholder="Ej. Recordatorio semanal de deudas"
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
              </div>
              <div>
                <label className="block font-bold text-slate-700 mb-1">Descripción (opcional)</label>
                <input
                  type="text"
                  value={descripcion}
                  onChange={(e) => setDescripcion(e.target.value)}
                  placeholder="Breve referencia interna"
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Tipo de recordatorio</label>
                  <select
                    value={tipoRecordatorio}
                    onChange={(e) => setTipoRecordatorio(e.target.value)}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl bg-white"
                  >
                    <option value="DEUDAS_PENDIENTES">Deudas pendientes (&gt; $0 MXN)</option>
                  </select>
                </div>
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Frecuencia</label>
                  <select
                    value={frecuencia}
                    onChange={(e) => setFrecuencia(e.target.value)}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl bg-white"
                  >
                    <option value="SEMANAL">Semanal</option>
                  </select>
                </div>
              </div>

              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Día de la semana</label>
                  <select
                    value={diaSemana}
                    onChange={(e) => setDiaSemana(Number(e.target.value))}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl bg-white"
                  >
                    {DIAS_SEMANA.map((d) => (
                      <option key={d.value} value={d.value}>
                        {d.label}
                      </option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="block font-bold text-slate-700 mb-1">Hora (America/Merida)</label>
                  <input
                    type="time"
                    required
                    value={horaEnvio}
                    onChange={(e) => setHoraEnvio(e.target.value)}
                    className="w-full px-3 py-2 border border-slate-300 rounded-xl"
                  />
                </div>
              </div>

              <div className="p-3 rounded-xl bg-slate-50 border border-slate-200 space-y-2">
                <p className="font-bold text-slate-700">Canales de notificación</p>
                <label className="flex items-center space-x-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={enviarPush}
                    onChange={(e) => setEnviarPush(e.target.checked)}
                    className="rounded text-amber-600"
                  />
                  <Smartphone className="w-3.5 h-3.5 text-sky-600" />
                  <span>Notificación Push (dispositivos autorizados)</span>
                </label>
                <label className="flex items-center space-x-2 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={enviarCampanita}
                    onChange={(e) => setEnviarCampanita(e.target.checked)}
                    className="rounded text-amber-600"
                  />
                  <Bell className="w-3.5 h-3.5 text-amber-600" />
                  <span>Notificación interna en la campanita de Omega</span>
                </label>
              </div>

              <div>
                <label className="block font-bold text-slate-700 mb-1">Título de la notificación *</label>
                <input
                  type="text"
                  required
                  value={tituloNotif}
                  onChange={(e) => setTituloNotif(e.target.value)}
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
              </div>
              <div>
                <label className="block font-bold text-slate-700 mb-1">Mensaje (discreto, sin montos) *</label>
                <textarea
                  rows={3}
                  required
                  value={mensajeNotif}
                  onChange={(e) => setMensajeNotif(e.target.value)}
                  className="w-full px-3 py-2 border border-slate-300 rounded-xl focus:ring-2 focus:ring-amber-500 outline-none"
                />
              </div>
            </div>

            <div className="px-5 py-3.5 border-t border-slate-100 bg-slate-50 flex justify-end gap-2 shrink-0">
              <button type="button" onClick={() => setShowModal(false)} className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-200 rounded-xl">
                Cancelar
              </button>
              <button type="submit" disabled={saving} className="px-4 py-2 bg-amber-500 hover:bg-amber-400 text-slate-950 font-bold text-xs rounded-xl disabled:opacity-50">
                {saving ? 'Guardando...' : 'Guardar Recordatorio'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* ==================== MODAL: ELIMINAR RECORDATORIO ==================== */}
      {deleteTarget && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl max-w-md w-full p-5 shadow-2xl space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="font-bold text-rose-700 text-base">Eliminar Recordatorio</h3>
              <button type="button" onClick={() => setDeleteTarget(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <p className="text-xs text-slate-700">
              ¿Deseas eliminar el recordatorio <strong>"{deleteTarget.nombre}"</strong>?
            </p>
            <div className="flex justify-end gap-2 pt-2 border-t border-slate-100">
              <button type="button" onClick={() => setDeleteTarget(null)} className="px-4 py-2 text-xs font-semibold text-slate-600 hover:bg-slate-100 rounded-xl">
                Cancelar
              </button>
              <button type="button" disabled={deleting} onClick={handleConfirmDelete} className="px-4 py-2 bg-rose-600 hover:bg-rose-700 text-white font-bold text-xs rounded-xl disabled:opacity-50">
                {deleting ? 'Eliminando...' : 'Eliminar'}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* ==================== MODAL: DETALLE DE EJECUCIÓN ==================== */}
      {ejDetalle && (
        <div className="fixed inset-0 z-50 bg-slate-950/60 flex items-center justify-center p-4">
          <div className="bg-white rounded-2xl max-w-2xl w-full shadow-2xl overflow-hidden flex flex-col max-h-[90dvh]">
            <div className="px-5 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50 shrink-0">
              <div>
                <h3 className="font-bold text-slate-900 text-base">{ejDetalle.recordatorioNombre}</h3>
                <p className="text-xs text-slate-500">
                  Ejecutado: {new Date(ejDetalle.fechaEjecucionUtc).toLocaleString('es-MX')} · Canales: {ejDetalle.canalesUtilizados}
                </p>
              </div>
              <button type="button" onClick={() => setEjDetalle(null)} className="text-slate-400 hover:text-slate-700">
                <X className="w-5 h-5" />
              </button>
            </div>
            <div className="p-5 overflow-y-auto space-y-3 text-xs">
              {ejDetalle.errores.length > 0 && (
                <div className="p-3 rounded-xl bg-rose-50 border border-rose-200 text-rose-800 space-y-1">
                  <p className="font-bold">Errores detectados:</p>
                  {ejDetalle.errores.map((er, i) => (
                    <p key={i}>• {er}</p>
                  ))}
                </div>
              )}
              {ejDetalle.destinatarios.length === 0 ? (
                <p className="text-slate-500 text-center py-6">No hubo usuarios con deuda pendiente mayor a $0 en esta ejecución.</p>
              ) : (
                <div className="overflow-x-auto rounded-xl border border-slate-200">
                  <table className="w-full text-left border-collapse">
                    <thead>
                      <tr className="bg-slate-50 border-b border-slate-200 text-[11px] font-bold text-slate-600 uppercase">
                        <th className="py-2.5 px-3">Usuario</th>
                        <th className="py-2.5 px-3">Campanita</th>
                        <th className="py-2.5 px-3">Push</th>
                        <th className="py-2.5 px-3">Observación</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {ejDetalle.destinatarios.map((d) => (
                        <tr key={d.usuarioId}>
                          <td className="py-2 px-3 font-bold text-slate-900">{d.nombre}</td>
                          <td className="py-2 px-3">{d.campanitaEnviada ? 'Enviada' : '—'}</td>
                          <td className="py-2 px-3">{d.pushEnviado ? 'Enviado' : '—'}</td>
                          <td className="py-2 px-3 text-rose-600">{d.error || 'OK'}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
