import React, { useState, useEffect, useRef } from 'react';
import { X, User as UserIcon, Lock, Eye, EyeOff, AlertCircle, CheckCircle2, Bell, BellOff, Smartphone, Send, Trash2 } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { api } from '../services/api';
import { PushDiagnosticoEnvio, PushDispositivo } from '../types';
import {
  BrowserPushStatus,
  getDevicePushStatus,
  subscribeCurrentDevicePush,
  unsubscribeCurrentDevicePush,
} from '../utils/pushNotifications';

interface PerfilModalProps {
  isOpen: boolean;
  onClose: () => void;
}

export const PerfilModal: React.FC<PerfilModalProps> = ({ isOpen, onClose }) => {
  const { user, updateSession } = useAuth();
  const [nombre, setNombre] = useState('');
  const [userName, setUserName] = useState('');
  const [passwordActual, setPasswordActual] = useState('');
  const [nuevaPassword, setNuevaPassword] = useState('');
  const [confirmarPassword, setConfirmarPassword] = useState('');
  const [showPasswords, setShowPasswords] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [pushStatus, setPushStatus] = useState<BrowserPushStatus>('unsubscribed');
  const [pushDevices, setPushDevices] = useState(0);
  const [pushDeviceList, setPushDeviceList] = useState<PushDispositivo[]>([]);
  const [pushEndpoint, setPushEndpoint] = useState<string | null>(null);
  const [pushGuidance, setPushGuidance] = useState<string | null>(null);
  const [pushDiag, setPushDiag] = useState<(PushDiagnosticoEnvio & { swReceived?: boolean }) | null>(null);
  const [testingDeviceId, setTestingDeviceId] = useState<number | null>(null);
  const [pushBusy, setPushBusy] = useState(false);
  const closeTimerRef = useRef<number | null>(null);

  useEffect(() => {
    return () => {
      if (closeTimerRef.current !== null) {
        window.clearTimeout(closeTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    if (!isOpen || !('serviceWorker' in navigator)) return;
    const handleSwDiag = (event: MessageEvent) => {
      if (event.data?.type === 'PUSH_DIAGNOSTIC_RECEIVED' && event.data?.diagnosticId) {
        setPushDiag((prev) =>
          prev && prev.diagnosticId === event.data.diagnosticId
            ? { ...prev, swReceived: true }
            : prev
        );
      }
    };
    navigator.serviceWorker.addEventListener('message', handleSwDiag);
    return () => navigator.serviceWorker.removeEventListener('message', handleSwDiag);
  }, [isOpen]);

  const refreshPushState = async () => {
    const res = await getDevicePushStatus();
    setPushStatus(res.status);
    setPushDevices(res.dispositivosActivos);
    setPushDeviceList(res.dispositivos);
    setPushEndpoint(res.endpoint);
    setPushGuidance(res.guidance);
  };

  useEffect(() => {
    if (isOpen && user) {
      setNombre(user.nombre || '');
      setUserName(user.userName || '');
      setPasswordActual('');
      setNuevaPassword('');
      setConfirmarPassword('');
      setError(null);
      setSuccess(null);
      setPushDiag(null);
      refreshPushState();
    }
  }, [isOpen, user]);

  const handleTogglePush = async () => {
    setPushBusy(true);
    setError(null);
    setSuccess(null);
    setPushDiag(null);
    try {
      if (pushStatus === 'subscribed') {
        const res = await unsubscribeCurrentDevicePush();
        setPushStatus(res.status);
        setPushDevices(res.dispositivosActivos);
        setPushDeviceList(res.dispositivos);
        setPushEndpoint(null);
        setSuccess('Notificaciones Push desactivadas en este dispositivo.');
      } else {
        const res = await subscribeCurrentDevicePush();
        setPushStatus(res.status);
        setPushDevices(res.dispositivosActivos);
        setPushDeviceList(res.dispositivos);
        setPushEndpoint(res.endpoint);
        setSuccess('Notificaciones Push activadas en este dispositivo.');
      }
    } catch (err: any) {
      setError(err.message || 'No se pudo actualizar la configuración Push.');
      await refreshPushState();
    } finally {
      setPushBusy(false);
    }
  };

  const handleSendTestPush = async (dispositivoId: number) => {
    setTestingDeviceId(dispositivoId);
    setError(null);
    setPushDiag(null);
    try {
      const result = await api.enviarPruebaPush(dispositivoId, pushEndpoint);
      setPushDiag({ ...result, swReceived: false });
      await refreshPushState();
    } catch (err: any) {
      setError(err.message || 'No se pudo enviar la prueba Push.');
    } finally {
      setTestingDeviceId(null);
    }
  };

  const handleRemoveDevice = async (dispositivo: PushDispositivo) => {
    setPushBusy(true);
    setError(null);
    try {
      if (dispositivo.esDispositivoActual) {
        await unsubscribeCurrentDevicePush();
      } else {
        await api.desuscribirDispositivoPush(dispositivo.id, pushEndpoint);
      }
      await refreshPushState();
      setSuccess(`Dispositivo "${dispositivo.plataforma} · ${dispositivo.navegador}" desactivado.`);
    } catch (err: any) {
      setError(err.message || 'No se pudo desactivar el dispositivo.');
    } finally {
      setPushBusy(false);
    }
  };

  if (!isOpen || !user) return null;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setSuccess(null);

    if (!nombre.trim()) {
      setError('El nombre completo es obligatorio.');
      return;
    }
    if (!userName.trim()) {
      setError('El nombre de usuario es obligatorio.');
      return;
    }

    const wantsPasswordChange =
      passwordActual.length > 0 || nuevaPassword.length > 0 || confirmarPassword.length > 0;

    if (wantsPasswordChange) {
      if (!passwordActual) {
        setError('Debes ingresar tu contraseña actual para cambiar la contraseña.');
        return;
      }
      if (!nuevaPassword || nuevaPassword.trim().length < 6) {
        setError('La nueva contraseña debe tener al menos 6 caracteres.');
        return;
      }
      if (nuevaPassword !== confirmarPassword) {
        setError('La nueva contraseña y su confirmación no coinciden.');
        return;
      }
    }

    setSaving(true);
    try {
      const updatedSession = await api.updatePerfil({
        nombre: nombre.trim(),
        userName: userName.trim(),
        passwordActual: wantsPasswordChange ? passwordActual : undefined,
        nuevaPassword: wantsPasswordChange ? nuevaPassword.trim() : undefined,
      });

      updateSession(updatedSession);
      setSuccess('Perfil actualizado correctamente.');
      setPasswordActual('');
      setNuevaPassword('');
      setConfirmarPassword('');

      closeTimerRef.current = window.setTimeout(() => {
        onClose();
      }, 1000);
    } catch (err: any) {
      setError(err.message || 'No se pudo actualizar el perfil.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div
      onClick={(e) => e.stopPropagation()}
      onMouseDown={(e) => e.stopPropagation()}
      onTouchStart={(e) => e.stopPropagation()}
      className="fixed inset-0 z-[60] bg-slate-950/60 flex items-center justify-center p-4 overscroll-contain"
    >
      <div
        onClick={(e) => e.stopPropagation()}
        className="bg-white rounded-2xl max-w-md w-full shadow-2xl border border-slate-200 overflow-hidden max-h-[92dvh] flex flex-col"
      >
        <div className="px-5 py-4 border-b border-slate-100 flex items-center justify-between bg-slate-50 shrink-0">
          <div className="flex items-center space-x-2.5">
            <div className="w-9 h-9 rounded-full bg-slate-900 text-amber-400 flex items-center justify-center font-bold text-sm uppercase">
              {user.nombre.charAt(0) || 'U'}
            </div>
            <div>
              <h3 className="text-base font-bold text-slate-900">Mi Perfil</h3>
              <p className="text-[11px] text-slate-500">Rol: {user.rol}</p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 text-slate-400 hover:text-slate-600 rounded-lg cursor-pointer"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        <form onSubmit={handleSubmit} className="p-5 space-y-4 overflow-y-auto">
          {error && (
            <div className="p-3 bg-rose-50 border border-rose-200 text-rose-700 rounded-xl text-xs flex items-center space-x-2">
              <AlertCircle className="w-4 h-4 shrink-0" />
              <span>{error}</span>
            </div>
          )}

          {success && (
            <div className="p-3 bg-emerald-50 border border-emerald-200 text-emerald-700 rounded-xl text-xs flex items-center space-x-2">
              <CheckCircle2 className="w-4 h-4 shrink-0" />
              <span>{success}</span>
            </div>
          )}

          <div className="space-y-3">
            <div className="flex items-center space-x-1.5 text-xs font-bold text-slate-700 uppercase tracking-wider">
              <UserIcon className="w-3.5 h-3.5 text-amber-600" />
              <span>Datos Personales</span>
            </div>

            <div>
              <label className="block text-xs font-bold text-slate-700 mb-1">Nombre completo *</label>
              <input
                type="text"
                required
                value={nombre}
                onChange={(e) => setNombre(e.target.value)}
                className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm text-slate-900 focus:ring-2 focus:ring-amber-500 focus:outline-none"
              />
            </div>

            <div>
              <label className="block text-xs font-bold text-slate-700 mb-1">Nombre de usuario *</label>
              <input
                type="text"
                required
                value={userName}
                onChange={(e) => setUserName(e.target.value)}
                className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm text-slate-900 focus:ring-2 focus:ring-amber-500 focus:outline-none"
              />
            </div>
          </div>

          <div className="pt-3 border-t border-slate-200 space-y-3">
            <div className="flex items-center justify-between">
              <div className="flex items-center space-x-1.5 text-xs font-bold text-slate-700 uppercase tracking-wider">
                <Lock className="w-3.5 h-3.5 text-amber-600" />
                <span>Cambiar Contraseña (opcional)</span>
              </div>
              <button
                type="button"
                onClick={() => setShowPasswords(!showPasswords)}
                className="text-[11px] text-slate-500 hover:text-slate-800 flex items-center space-x-1 cursor-pointer"
              >
                {showPasswords ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                <span>{showPasswords ? 'Ocultar' : 'Mostrar'}</span>
              </button>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 mb-1">Contraseña actual</label>
              <input
                type={showPasswords ? 'text' : 'password'}
                value={passwordActual}
                onChange={(e) => setPasswordActual(e.target.value)}
                placeholder="Requerida solo si deseas cambiar contraseña"
                className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm text-slate-900 focus:ring-2 focus:ring-amber-500 focus:outline-none"
              />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 mb-1">Nueva contraseña</label>
              <input
                type={showPasswords ? 'text' : 'password'}
                value={nuevaPassword}
                onChange={(e) => setNuevaPassword(e.target.value)}
                placeholder="Mínimo 6 caracteres"
                className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm text-slate-900 focus:ring-2 focus:ring-amber-500 focus:outline-none"
              />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 mb-1">Confirmar nueva contraseña</label>
              <input
                type={showPasswords ? 'text' : 'password'}
                value={confirmarPassword}
                onChange={(e) => setConfirmarPassword(e.target.value)}
                placeholder="Repite la nueva contraseña"
                className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm text-slate-900 focus:ring-2 focus:ring-amber-500 focus:outline-none"
              />
            </div>
          </div>

          {/* Configuración de Notificaciones Push */}
          <div className="pt-3 border-t border-slate-100 space-y-2.5">
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center space-x-1.5 text-xs font-bold text-slate-700">
                <Bell className="w-3.5 h-3.5 text-amber-600" />
                <span>Notificaciones Push en este dispositivo</span>
              </div>
              <span
                className={`px-2 py-0.5 rounded-full text-[10px] font-bold ${
                  pushStatus === 'subscribed'
                    ? 'bg-emerald-100 text-emerald-800'
                    : pushStatus === 'denied'
                    ? 'bg-rose-100 text-rose-800'
                    : pushStatus === 'unsupported'
                    ? 'bg-slate-200 text-slate-600'
                    : 'bg-amber-100 text-amber-800'
                }`}
              >
                {pushStatus === 'subscribed'
                  ? 'Activadas'
                  : pushStatus === 'denied'
                  ? 'Sin permiso del navegador'
                  : pushStatus === 'unsupported'
                  ? 'No disponibles'
                  : 'Desactivadas'}
              </span>
            </div>
            <p className="text-[11px] text-slate-500 leading-relaxed">
              Recibe avisos discretos de recordatorios en este dispositivo aunque Omega no esté abierto. Dispositivos activos: <strong>{pushDevices}</strong>.
            </p>
            {pushGuidance && (
              <div className="p-2.5 bg-amber-50 border border-amber-200 text-amber-900 rounded-lg text-[11px] leading-relaxed">
                {pushGuidance}
              </div>
            )}
            {pushStatus !== 'unsupported' && pushStatus !== 'denied' && (
              <button
                type="button"
                disabled={pushBusy}
                onClick={handleTogglePush}
                className={`w-full py-2 px-3 rounded-lg text-xs font-bold flex items-center justify-center space-x-1.5 transition cursor-pointer disabled:opacity-50 ${
                  pushStatus === 'subscribed'
                    ? 'bg-slate-100 hover:bg-slate-200 text-slate-800 border border-slate-300'
                    : 'bg-slate-900 hover:bg-slate-800 text-amber-400'
                }`}
              >
                {pushStatus === 'subscribed' ? <BellOff className="w-3.5 h-3.5" /> : <Bell className="w-3.5 h-3.5" />}
                <span>
                  {pushBusy
                    ? 'Actualizando...'
                    : pushStatus === 'subscribed'
                    ? 'Desactivar notificaciones Push en este dispositivo'
                    : 'Activar notificaciones Push en este dispositivo'}
                </span>
              </button>
            )}

            {pushDeviceList.length > 0 && (
              <div className="space-y-1.5 pt-1">
                <p className="text-[11px] font-bold text-slate-600 uppercase tracking-wider">
                  Dispositivos vinculados ({pushDeviceList.length})
                </p>
                <div className="space-y-1.5 max-h-40 overflow-y-auto pr-0.5">
                  {pushDeviceList.map((d) => (
                    <div
                      key={d.id}
                      className="p-2 rounded-lg border border-slate-200 bg-slate-50 flex items-center justify-between gap-2"
                    >
                      <div className="min-w-0">
                        <div className="flex items-center gap-1.5 flex-wrap">
                          <Smartphone className="w-3.5 h-3.5 text-slate-500 shrink-0" />
                          <span className="text-xs font-bold text-slate-800 truncate">
                            {d.plataforma} · {d.navegador}
                          </span>
                          {d.esDispositivoActual && (
                            <span className="px-1.5 py-0.5 rounded bg-amber-100 text-amber-800 text-[9px] font-bold">
                              Actual
                            </span>
                          )}
                        </div>
                        <p className="text-[10px] text-slate-500 truncate">
                          {d.proveedorPush}
                          {d.ultimoEnvioUtc ? ` · Último envío: ${new Date(d.ultimoEnvioUtc).toLocaleDateString('es-MX')}` : ''}
                        </p>
                        {d.ultimoError && (
                          <p className="text-[10px] text-rose-600 truncate" title={d.ultimoError}>
                            Error: {d.ultimoError}
                          </p>
                        )}
                      </div>
                      <div className="flex items-center gap-1 shrink-0">
                        <button
                          type="button"
                          disabled={testingDeviceId === d.id}
                          onClick={() => handleSendTestPush(d.id)}
                          title="Enviar prueba Push a este dispositivo"
                          className="px-2 py-1 rounded bg-slate-900 hover:bg-slate-800 text-amber-400 text-[10px] font-bold flex items-center gap-1 cursor-pointer disabled:opacity-50"
                        >
                          <Send className="w-3 h-3" />
                          <span>{testingDeviceId === d.id ? '...' : 'Probar'}</span>
                        </button>
                        <button
                          type="button"
                          disabled={pushBusy}
                          onClick={() => handleRemoveDevice(d)}
                          title="Quitar solo este dispositivo"
                          className="p-1 rounded border border-slate-300 text-slate-500 hover:text-rose-600 hover:border-rose-300 cursor-pointer disabled:opacity-50"
                        >
                          <Trash2 className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            )}

            {pushDiag && (
              <div
                className={`p-2.5 rounded-lg border text-[11px] space-y-1 ${
                  pushDiag.aceptadaPorServicioPush
                    ? 'bg-emerald-50 border-emerald-200 text-emerald-900'
                    : 'bg-rose-50 border-rose-200 text-rose-900'
                }`}
              >
                <p className="font-bold">
                  Diagnóstico Push ({pushDiag.proveedorPush})
                </p>
                <p>
                  1. Servicio Push: {pushDiag.aceptadaPorServicioPush ? `Aceptada (HTTP ${pushDiag.httpStatusCode ?? 201})` : `Rechazada (${pushDiag.detalleError || 'Error'})`}
                </p>
                {pushDiag.aceptadaPorServicioPush && (
                  <>
                    <p>
                      2. Service Worker (este navegador):{' '}
                      {pushDiag.swReceived
                        ? 'Evento recibido y showNotification() ejecutado'
                        : 'Esperando confirmación (o prueba enviada a otro dispositivo)'}
                    </p>
                    <p className="text-[10px] opacity-85">
                      3. Confirma en el dispositivo físico que el aviso aparezca y que al tocarlo se abra Omega.
                    </p>
                  </>
                )}
              </div>
            )}
          </div>

          <div className="flex justify-end space-x-2 pt-3 border-t border-slate-100">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 border border-slate-300 text-slate-700 rounded-lg text-xs font-bold hover:bg-slate-50 transition cursor-pointer"
            >
              Cancelar
            </button>
            <button
              type="submit"
              disabled={saving}
              className="px-4 py-2 bg-amber-500 hover:bg-amber-600 text-slate-950 rounded-lg text-xs font-bold shadow-xs transition disabled:opacity-50 cursor-pointer"
            >
              {saving ? 'Guardando...' : 'Guardar Cambios'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
