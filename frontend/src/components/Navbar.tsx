import React, { useEffect, useRef, useState } from 'react';
import { Wifi, WifiOff, RefreshCw, Download, Bell, CheckCheck, ExternalLink } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { api } from '../services/api';
import { NotificacionUsuario } from '../types';
import { ActiveTab } from './Sidebar';

interface NavbarProps {
  title: string;
  onRefresh?: () => void;
  loading?: boolean;
  onOpenMobileMenu?: () => void;
  isOnline?: boolean;
  canInstallApp?: boolean;
  onInstallApp?: () => void;
  onNavigateTab?: (tab: ActiveTab) => void;
}

export const Navbar: React.FC<NavbarProps> = ({
  title,
  onRefresh,
  loading = false,
  onOpenMobileMenu,
  isOnline = true,
  canInstallApp = false,
  onInstallApp,
  onNavigateTab,
}) => {
  const { user } = useAuth();
  const [bellOpen, setBellOpen] = useState(false);
  const [noLeidas, setNoLeidas] = useState(0);
  const [notificaciones, setNotificaciones] = useState<NotificacionUsuario[]>([]);
  const bellRef = useRef<HTMLDivElement>(null);

  const loadNotificaciones = async () => {
    if (!user) return;
    try {
      const data = await api.getMisNotificaciones();
      setNoLeidas(data.noLeidas);
      setNotificaciones(data.notificaciones);
    } catch {
      /* ignore network errors */
    }
  };

  useEffect(() => {
    loadNotificaciones();
    const timer = window.setInterval(loadNotificaciones, 60_000);
    return () => window.clearInterval(timer);
  }, [user?.id]);

  useEffect(() => {
    const handleOutside = (e: MouseEvent) => {
      if (bellRef.current && !bellRef.current.contains(e.target as Node)) {
        setBellOpen(false);
      }
    };
    if (bellOpen) document.addEventListener('mousedown', handleOutside);
    return () => document.removeEventListener('mousedown', handleOutside);
  }, [bellOpen]);

  const handleClickNotificacion = async (n: NotificacionUsuario) => {
    if (!n.leida) {
      await api.marcarNotificacionLeida(n.id).catch(() => {});
      setNotificaciones((prev) =>
        prev.map((x) => (x.id === n.id ? { ...x, leida: true } : x))
      );
      setNoLeidas((prev) => Math.max(0, prev - 1));
    }
    setBellOpen(false);
    if (onNavigateTab && n.rutaDestino) {
      onNavigateTab(n.rutaDestino as ActiveTab);
    }
  };

  const handleMarcarTodas = async () => {
    await api.marcarTodasNotificacionesLeidas().catch(() => {});
    setNotificaciones((prev) => prev.map((x) => ({ ...x, leida: true })));
    setNoLeidas(0);
  };
  const currentDate = new Date().toLocaleDateString('es-MX', {
    weekday: 'long',
    year: 'numeric',
    month: 'long',
    day: 'numeric'
  });

  return (
    <header className="min-h-16 pt-[env(safe-area-inset-top)] bg-white border-b border-slate-200 px-3 sm:px-6 flex items-center justify-between gap-2 shrink-0 shadow-xs print:hidden">
      <div className="flex items-center space-x-2.5 sm:space-x-3 min-w-0 flex-1 py-2">
        {onOpenMobileMenu && (
          <button
            type="button"
            onClick={onOpenMobileMenu}
            className="md:hidden w-10 h-10 rounded-xl bg-gradient-to-tr from-amber-500 to-amber-300 flex items-center justify-center font-bold text-slate-950 text-lg shadow-sm shrink-0 active:scale-95 transition-transform cursor-pointer touch-manipulation"
            title="Abrir menú (Ω)"
            aria-label="Abrir menú de navegación"
          >
            Ω
          </button>
        )}
        <div className="min-w-0">
          <h2 className="text-base sm:text-xl font-bold text-slate-800 tracking-tight truncate">{title}</h2>
          <p className="text-[11px] sm:text-xs text-slate-500 capitalize truncate">{currentDate}</p>
        </div>
      </div>

      <div className="flex items-center space-x-2 sm:space-x-3 shrink-0">
        {canInstallApp && onInstallApp && (
          <button
            type="button"
            onClick={onInstallApp}
            className="flex items-center space-x-1.5 px-2.5 py-1.5 bg-slate-900 hover:bg-slate-800 text-amber-400 rounded-lg text-xs font-bold transition shadow-2xs cursor-pointer touch-manipulation"
            title="Instalar Omega Tesorería en este dispositivo"
          >
            <Download className="w-3.5 h-3.5" />
            <span className="hidden sm:inline">Instalar App</span>
            <span className="sm:hidden">Instalar</span>
          </button>
        )}

        {onRefresh && (
          <button
            type="button"
            onClick={onRefresh}
            disabled={loading || !isOnline}
            className="p-2.5 text-slate-500 hover:text-slate-800 hover:bg-slate-100 rounded-lg transition cursor-pointer disabled:opacity-40 touch-manipulation"
            title="Actualizar datos"
            aria-label="Actualizar datos"
          >
            <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin text-amber-600' : ''}`} />
          </button>
        )}

        {/* Campanita de notificaciones */}
        <div className="relative" ref={bellRef}>
          <button
            type="button"
            onClick={() => {
              const next = !bellOpen;
              setBellOpen(next);
              if (next) loadNotificaciones();
            }}
            className="relative p-2.5 text-slate-600 hover:text-slate-900 hover:bg-slate-100 rounded-lg transition cursor-pointer touch-manipulation"
            title="Notificaciones"
            aria-label="Notificaciones"
          >
            <Bell className="w-4 h-4" />
            {noLeidas > 0 && (
              <span className="absolute -top-0.5 -right-0.5 min-w-[18px] h-[18px] px-1 rounded-full bg-rose-600 text-white text-[10px] font-extrabold flex items-center justify-center shadow-xs">
                {noLeidas > 99 ? '99+' : noLeidas}
              </span>
            )}
          </button>

          {bellOpen && (
            <div className="absolute right-0 mt-2 w-80 sm:w-96 max-w-[calc(100vw-1.5rem)] bg-white rounded-2xl shadow-2xl border border-slate-200 z-40 overflow-hidden">
              <div className="px-4 py-3 bg-slate-50 border-b border-slate-100 flex items-center justify-between">
                <div>
                  <h4 className="text-xs font-bold text-slate-900">Notificaciones</h4>
                  <p className="text-[11px] text-slate-500">
                    {noLeidas > 0 ? `${noLeidas} sin leer` : 'Todo al día'}
                  </p>
                </div>
                {noLeidas > 0 && (
                  <button
                    type="button"
                    onClick={handleMarcarTodas}
                    className="text-[11px] font-bold text-amber-700 hover:text-amber-900 flex items-center space-x-1 cursor-pointer"
                  >
                    <CheckCheck className="w-3.5 h-3.5" />
                    <span>Marcar leídas</span>
                  </button>
                )}
              </div>

              <div className="max-h-80 overflow-y-auto divide-y divide-slate-100">
                {notificaciones.length === 0 ? (
                  <div className="p-6 text-center text-xs text-slate-500">
                    No tienes notificaciones registradas.
                  </div>
                ) : (
                  notificaciones.map((n) => (
                    <button
                      key={n.id}
                      type="button"
                      onClick={() => handleClickNotificacion(n)}
                      className={`w-full text-left px-4 py-3 hover:bg-slate-50 transition flex items-start gap-2.5 cursor-pointer ${
                        !n.leida ? 'bg-amber-50/60' : ''
                      }`}
                    >
                      <span
                        className={`mt-1.5 w-2 h-2 rounded-full shrink-0 ${
                          !n.leida ? 'bg-amber-500' : 'bg-slate-300'
                        }`}
                      />
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center justify-between gap-2">
                          <p className="text-xs font-bold text-slate-900 truncate">{n.titulo}</p>
                          <ExternalLink className="w-3 h-3 text-slate-400 shrink-0" />
                        </div>
                        <p className="text-[11px] text-slate-600 mt-0.5 leading-relaxed">{n.mensaje}</p>
                        <p className="text-[10px] text-slate-400 mt-1">
                          {new Date(n.fechaCreacion).toLocaleString('es-MX')}
                        </p>
                      </div>
                    </button>
                  ))
                )}
              </div>
            </div>
          )}
        </div>

        {/* Network status pill */}
        {isOnline ? (
          <div className="hidden lg:flex items-center space-x-1.5 px-2.5 py-1 bg-emerald-50 border border-emerald-200 rounded-full text-xs font-medium text-emerald-800">
            <Wifi className="w-3.5 h-3.5 text-emerald-600" />
            <span>Sistema Activo</span>
          </div>
        ) : (
          <div className="flex items-center space-x-1.5 px-2.5 py-1 bg-rose-50 border border-rose-200 rounded-full text-xs font-bold text-rose-700">
            <WifiOff className="w-3.5 h-3.5 text-rose-600" />
            <span className="hidden sm:inline">Sin conexión</span>
          </div>
        )}

        <div className="hidden sm:block text-right border-l pl-3 sm:pl-4 border-slate-200">
          <p className="text-xs font-semibold text-slate-800 truncate max-w-[140px]">{user?.nombre}</p>
          <p className="text-[11px] text-amber-700 font-medium">{user?.rol}</p>
        </div>
      </div>
    </header>
  );
};
