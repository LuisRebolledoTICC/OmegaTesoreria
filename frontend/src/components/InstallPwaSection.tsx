import React, { useState } from 'react';
import { Smartphone, Download, Share, MoreVertical, X, CheckCircle2 } from 'lucide-react';
import { usePwa } from '../hooks/usePwa';

interface InstallPwaSectionProps {
  variant?: 'login' | 'sidebar';
}

export const InstallPwaSection: React.FC<InstallPwaSectionProps> = ({ variant = 'login' }) => {
  const { isStandalone, canInstall, isIosSafari, promptInstall } = usePwa();
  const [showInstructions, setShowInstructions] = useState(false);

  const ua = typeof window !== 'undefined' ? window.navigator.userAgent || '' : '';
  const isIosDevice = /iPad|iPhone|iPod/.test(ua);

  // Si ya está instalada como PWA, no mostrar botón de instalación
  if (isStandalone) {
    if (variant === 'sidebar') {
      return (
        <div className="px-3 py-2 rounded-xl bg-emerald-950/40 border border-emerald-800/40 flex items-center gap-2 text-[11px] text-emerald-300">
          <CheckCircle2 className="w-3.5 h-3.5 shrink-0 text-emerald-400" />
          <span className="truncate">App Omega instalada</span>
        </div>
      );
    }
    return null;
  }

  const handleInstallClick = async () => {
    if (canInstall) {
      const accepted = await promptInstall();
      if (!accepted) {
        setShowInstructions(true);
      }
      return;
    }
    setShowInstructions(true);
  };

  return (
    <>
      {variant === 'login' ? (
        <div className="pt-2 border-t border-slate-100">
          <button
            type="button"
            onClick={handleInstallClick}
            className="w-full min-h-[44px] flex items-center justify-center gap-2 py-2.5 px-4 bg-amber-50 hover:bg-amber-100 text-amber-950 border border-amber-300 font-bold rounded-xl text-xs transition cursor-pointer touch-manipulation"
          >
            <Smartphone className="w-4 h-4 text-amber-700 shrink-0" />
            <span>Instalar Omega en mi teléfono</span>
          </button>
        </div>
      ) : (
        <button
          type="button"
          onClick={handleInstallClick}
          className="w-full flex items-center gap-2.5 px-3 py-2.5 rounded-xl text-xs font-bold bg-amber-500/15 hover:bg-amber-500/25 text-amber-300 border border-amber-500/30 transition cursor-pointer touch-manipulation"
        >
          <Download className="w-4 h-4 shrink-0" />
          <span className="truncate">Instalar Omega en mi teléfono</span>
        </button>
      )}

      {/* Modal de instrucciones específicas por plataforma (iOS o Android) */}
      {showInstructions && (
        <div
          onClick={() => setShowInstructions(false)}
          className="fixed inset-0 z-[70] bg-slate-950/70 flex items-center justify-center p-4 overscroll-contain"
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="bg-white rounded-2xl max-w-sm w-full p-5 shadow-2xl border border-slate-200 space-y-4 text-slate-800"
          >
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <div className="flex items-center gap-2.5">
                <div className="w-9 h-9 rounded-xl bg-slate-900 text-amber-400 flex items-center justify-center font-bold text-lg">
                  Ω
                </div>
                <div>
                  <h3 className="text-sm font-bold text-slate-900">Instalar Omega Tesorería</h3>
                  <p className="text-[11px] text-slate-500">
                    {isIosDevice || isIosSafari ? 'Instrucciones para iPhone / iPad' : 'Instrucciones para Android / Navegador'}
                  </p>
                </div>
              </div>
              <button
                type="button"
                onClick={() => setShowInstructions(false)}
                className="p-1.5 text-slate-400 hover:text-slate-600 rounded-lg cursor-pointer"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            {isIosDevice || isIosSafari ? (
              <ol className="space-y-2.5 text-xs text-slate-700">
                <li className="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-50 border border-slate-200">
                  <span className="w-5 h-5 rounded-full bg-slate-900 text-amber-400 font-bold text-[11px] flex items-center justify-center shrink-0">1</span>
                  <span>
                    Asegúrate de abrir esta página en <strong>Safari</strong>.
                  </span>
                </li>
                <li className="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-50 border border-slate-200">
                  <span className="w-5 h-5 rounded-full bg-slate-900 text-amber-400 font-bold text-[11px] flex items-center justify-center shrink-0">2</span>
                  <span className="flex items-center flex-wrap gap-1">
                    Toca el botón <Share className="w-3.5 h-3.5 text-blue-600 inline" /> <strong>Compartir</strong> en la barra del navegador.
                  </span>
                </li>
                <li className="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-50 border border-slate-200">
                  <span className="w-5 h-5 rounded-full bg-slate-900 text-amber-400 font-bold text-[11px] flex items-center justify-center shrink-0">3</span>
                  <span>
                    Desliza y selecciona <strong>“Agregar a pantalla de inicio”</strong> y luego toca <strong>Agregar</strong>.
                  </span>
                </li>
              </ol>
            ) : (
              <ol className="space-y-2.5 text-xs text-slate-700">
                <li className="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-50 border border-slate-200">
                  <span className="w-5 h-5 rounded-full bg-slate-900 text-amber-400 font-bold text-[11px] flex items-center justify-center shrink-0">1</span>
                  <span className="flex items-center flex-wrap gap-1">
                    Toca el menú <MoreVertical className="w-3.5 h-3.5 text-slate-700 inline" /> en la esquina superior derecha de Chrome o Edge.
                  </span>
                </li>
                <li className="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-50 border border-slate-200">
                  <span className="w-5 h-5 rounded-full bg-slate-900 text-amber-400 font-bold text-[11px] flex items-center justify-center shrink-0">2</span>
                  <span>
                    Selecciona <strong>“Instalar aplicación”</strong> o <strong>“Agregar a la pantalla principal”</strong>.
                  </span>
                </li>
                <li className="flex items-start gap-2.5 p-2.5 rounded-xl bg-slate-50 border border-slate-200">
                  <span className="w-5 h-5 rounded-full bg-slate-900 text-amber-400 font-bold text-[11px] flex items-center justify-center shrink-0">3</span>
                  <span>
                    Confirma <strong>Instalar</strong> y abre Omega desde tu pantalla de inicio.
                  </span>
                </li>
              </ol>
            )}

            <button
              type="button"
              onClick={() => setShowInstructions(false)}
              className="w-full py-2.5 bg-slate-900 hover:bg-slate-800 text-amber-400 font-bold rounded-xl text-xs transition cursor-pointer"
            >
              Entendido
            </button>
          </div>
        </div>
      )}
    </>
  );
};
