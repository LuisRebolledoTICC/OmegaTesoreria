import React, { useState } from 'react';
import {
  FileSpreadsheet,
  Download,
  Wallet,
  Printer,
  AlertCircle,
  FileText,
  Presentation,
  Calendar,
  CheckCircle2,
  Eye
} from 'lucide-react';
import { Caja, DashboardSummary, ReporteGeneralPeriodo } from '../types';
import { api } from '../services/api';
import { generateOmegaPptxReport, generateOmegaWordReport } from '../utils/reportGenerators';

interface ReportesViewProps {
  summary: DashboardSummary | null;
  cajas: Caja[];
}

export const ReportesView: React.FC<ReportesViewProps> = ({ summary, cajas }) => {
  const [downloading, setDownloading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Estado para Reporte General por Periodo (.docx / .pptx)
  const [fechaInicio, setFechaInicio] = useState(() => {
    const now = new Date();
    return `${now.getFullYear()}-01-01`;
  });
  const [fechaFin, setFechaFin] = useState(() => new Date().toISOString().slice(0, 10));
  const [generatingFormat, setGeneratingFormat] = useState<'preview' | 'docx' | 'pptx' | null>(null);
  const [periodoError, setPeriodoError] = useState<string | null>(null);
  const [periodoSuccess, setPeriodoSuccess] = useState<string | null>(null);
  const [previewData, setPreviewData] = useState<ReporteGeneralPeriodo | null>(null);

  const formatMoney = (val: number) =>
    new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' }).format(val);

  const handleDownloadExcel = async () => {
    setDownloading(true);
    setError(null);
    try {
      await api.downloadExcelReport();
    } catch (err: any) {
      setError(err.message || 'Error al descargar el archivo Excel.');
    } finally {
      setDownloading(false);
    }
  };

  const handlePrint = () => {
    window.print();
  };

  const handleGenerarReportePeriodo = async (mode: 'preview' | 'docx' | 'pptx') => {
    setPeriodoError(null);
    setPeriodoSuccess(null);

    if (!fechaInicio || !fechaFin) {
      setPeriodoError('Debes seleccionar la fecha inicial y la fecha final del periodo.');
      return;
    }
    if (fechaInicio > fechaFin) {
      setPeriodoError('La fecha inicial no puede ser posterior a la fecha final.');
      return;
    }

    setGeneratingFormat(mode);
    try {
      const data = await api.getReporteGeneralPeriodo(fechaInicio, fechaFin);
      setPreviewData(data);

      if (mode === 'docx') {
        await generateOmegaWordReport(data);
        setPeriodoSuccess('Documento de Word (.docx) generado y descargado correctamente.');
      } else if (mode === 'pptx') {
        await generateOmegaPptxReport(data);
        setPeriodoSuccess('Presentación de PowerPoint (.pptx) generada y descargada correctamente.');
      }
    } catch (err: any) {
      setPeriodoError(err.message || 'Ocurrió un error al generar el reporte del periodo.');
    } finally {
      setGeneratingFormat(null);
    }
  };

  return (
    <div className="space-y-6 print:space-y-4">
      {/* Top Banner (oculto al imprimir) */}
      <div className="print:hidden bg-white p-4 sm:p-5 rounded-xl border border-slate-200 shadow-xs flex flex-col sm:flex-row sm:items-center justify-between gap-4">
        <div>
          <h2 className="text-lg sm:text-xl font-bold text-slate-800 flex items-center space-x-2">
            <FileSpreadsheet className="w-5 h-5 text-emerald-600 shrink-0" />
            <span>Reportes Financieros y Exportación</span>
          </h2>
          <p className="text-xs text-slate-500">
            Descarga de informes consolidados en Excel (.xlsx) e impresión de estados de tesorería.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={handlePrint}
            className="flex-1 sm:flex-none px-3.5 py-2 bg-slate-100 hover:bg-slate-200 text-slate-800 font-semibold rounded-lg text-xs flex items-center justify-center space-x-1.5 transition cursor-pointer"
          >
            <Printer className="w-4 h-4 text-slate-600" />
            <span>Imprimir Vista (PDF)</span>
          </button>
          <button
            type="button"
            onClick={handleDownloadExcel}
            disabled={downloading}
            className="flex-1 sm:flex-none px-4 py-2 bg-emerald-700 hover:bg-emerald-600 text-white font-bold rounded-lg text-xs flex items-center justify-center space-x-2 transition shadow-xs disabled:opacity-60 cursor-pointer"
          >
            <Download className="w-4 h-4" />
            <span>{downloading ? 'Generando...' : 'Descargar Excel (.xlsx)'}</span>
          </button>
        </div>
      </div>

      {error && (
        <div className="print:hidden p-3.5 bg-rose-50 border border-rose-200 text-rose-700 rounded-xl text-xs flex items-center space-x-2">
          <AlertCircle className="w-4 h-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {/* Nuevo Reporte General del Grupo Apostólico Omega por Periodo (.docx / .pptx) */}
      <div className="print:hidden bg-white rounded-xl border border-slate-200 shadow-xs p-4 sm:p-6 space-y-4">
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 border-b border-slate-100 pb-4">
          <div>
            <h3 className="text-base sm:text-lg font-bold text-slate-900 flex items-center gap-2">
              <Calendar className="w-5 h-5 text-amber-600 shrink-0" />
              <span>Informe General del Grupo por Periodo</span>
            </h3>
            <p className="text-xs text-slate-500 mt-0.5">
              Genera un informe institucional editable en <strong>Word (.docx)</strong> o una presentación ejecutiva en <strong>PowerPoint (.pptx)</strong> con datos reales de Omega.
            </p>
          </div>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 items-end">
          <div>
            <label className="block text-xs font-bold text-slate-700 uppercase mb-1">
              Fecha inicial *
            </label>
            <input
              type="date"
              value={fechaInicio}
              onChange={(e) => setFechaInicio(e.target.value)}
              className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm font-medium text-slate-800 focus:ring-2 focus:ring-amber-500 focus:outline-none"
            />
          </div>

          <div>
            <label className="block text-xs font-bold text-slate-700 uppercase mb-1">
              Fecha final *
            </label>
            <input
              type="date"
              value={fechaFin}
              onChange={(e) => setFechaFin(e.target.value)}
              className="w-full px-3 py-2 bg-slate-50 border border-slate-300 rounded-lg text-sm font-medium text-slate-800 focus:ring-2 focus:ring-amber-500 focus:outline-none"
            />
          </div>

          <div className="sm:col-span-2 flex flex-wrap gap-2">
            <button
              type="button"
              disabled={generatingFormat !== null}
              onClick={() => handleGenerarReportePeriodo('preview')}
              className="flex-1 min-w-[120px] min-h-[42px] px-3 py-2 bg-slate-100 hover:bg-slate-200 text-slate-800 font-bold rounded-lg text-xs flex items-center justify-center gap-1.5 transition cursor-pointer disabled:opacity-50 touch-manipulation"
            >
              <Eye className="w-4 h-4 text-slate-600" />
              <span>{generatingFormat === 'preview' ? 'Consultando...' : 'Consultar Datos'}</span>
            </button>

            <button
              type="button"
              disabled={generatingFormat !== null}
              onClick={() => handleGenerarReportePeriodo('docx')}
              className="flex-1 min-w-[140px] min-h-[42px] px-3.5 py-2 bg-blue-700 hover:bg-blue-800 text-white font-bold rounded-lg text-xs flex items-center justify-center gap-1.5 transition shadow-xs cursor-pointer disabled:opacity-50 touch-manipulation"
            >
              <FileText className="w-4 h-4" />
              <span>{generatingFormat === 'docx' ? 'Generando Word...' : 'Descargar Word (.docx)'}</span>
            </button>

            <button
              type="button"
              disabled={generatingFormat !== null}
              onClick={() => handleGenerarReportePeriodo('pptx')}
              className="flex-1 min-w-[150px] min-h-[42px] px-3.5 py-2 bg-amber-500 hover:bg-amber-600 text-slate-950 font-bold rounded-lg text-xs flex items-center justify-center gap-1.5 transition shadow-xs cursor-pointer disabled:opacity-50 touch-manipulation"
            >
              <Presentation className="w-4 h-4" />
              <span>{generatingFormat === 'pptx' ? 'Generando PPTX...' : 'Descargar PowerPoint (.pptx)'}</span>
            </button>
          </div>
        </div>

        {periodoError && (
          <div className="p-3 bg-rose-50 border border-rose-200 text-rose-700 rounded-xl text-xs flex items-center gap-2">
            <AlertCircle className="w-4 h-4 shrink-0" />
            <span>{periodoError}</span>
          </div>
        )}

        {periodoSuccess && (
          <div className="p-3 bg-emerald-50 border border-emerald-200 text-emerald-800 rounded-xl text-xs flex items-center gap-2">
            <CheckCircle2 className="w-4 h-4 shrink-0 text-emerald-600" />
            <span>{periodoSuccess}</span>
          </div>
        )}

        {previewData && (
          <div className="pt-3 border-t border-slate-100 space-y-3">
            <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5 text-xs">
              <div className="p-3 rounded-xl bg-emerald-50 border border-emerald-200">
                <span className="text-[10px] font-bold uppercase text-emerald-700 block">Ingresos del Periodo</span>
                <span className="text-base font-black text-emerald-900">{formatMoney(previewData.resumenGeneral.ingresosPeriodo)}</span>
              </div>
              <div className="p-3 rounded-xl bg-rose-50 border border-rose-200">
                <span className="text-[10px] font-bold uppercase text-rose-700 block">Egresos del Periodo</span>
                <span className="text-base font-black text-rose-900">{formatMoney(previewData.resumenGeneral.egresosPeriodo)}</span>
              </div>
              <div className="p-3 rounded-xl bg-blue-50 border border-blue-200">
                <span className="text-[10px] font-bold uppercase text-blue-700 block">Ventas Recibidas / Total</span>
                <span className="text-sm font-black text-blue-900">
                  {formatMoney(previewData.resumenGeneral.totalRecibidoVentas)} / {formatMoney(previewData.resumenGeneral.totalVendidoVentas)}
                </span>
              </div>
              <div className="p-3 rounded-xl bg-purple-50 border border-purple-200">
                <span className="text-[10px] font-bold uppercase text-purple-700 block">Deudas Pendientes</span>
                <span className="text-base font-black text-purple-900">{formatMoney(previewData.resumenGeneral.deudasPendientesPeriodo)}</span>
              </div>
            </div>

            {previewData.conclusiones.length > 0 && (
              <div className="p-3.5 rounded-xl bg-slate-50 border border-slate-200 space-y-1.5">
                <span className="text-[11px] font-bold uppercase tracking-wider text-slate-700 block">
                  Resumen de Conclusiones del Periodo
                </span>
                <ul className="list-disc pl-5 space-y-1 text-xs text-slate-700">
                  {previewData.conclusiones.map((c, idx) => (
                    <li key={idx}>{c}</li>
                  ))}
                </ul>
              </div>
            )}
          </div>
        )}
      </div>

      {/* Reporte Consolidado Impreso / Visible */}
      <div className="bg-white rounded-xl border border-slate-200 p-4 sm:p-6 shadow-xs space-y-6 print:border-none print:shadow-none print:p-0">
        <div className="border-b border-slate-200 pb-4 text-center">
          <h1 className="text-xl sm:text-2xl font-black text-slate-900 tracking-tight">GRUPO APOSTÓLICO OMEGA</h1>
          <h2 className="text-xs sm:text-sm font-bold uppercase tracking-widest text-amber-600 mt-0.5">
            Estado de Posición Financiera y Arqueo de Tesorería
          </h2>
          <p className="text-xs text-slate-500 mt-1">
            Fecha de emisión: {new Date().toLocaleString('es-MX')} • Moneda oficial: Pesos Mexicanos (MXN)
          </p>
        </div>

        {/* Resumen Global */}
        <div className="grid grid-cols-1 sm:grid-cols-3 print:grid-cols-3 gap-4 print:gap-3">
          <div className="p-4 bg-slate-50 border border-slate-200 rounded-xl text-center">
            <span className="text-xs text-slate-500 uppercase font-semibold">Patrimonio Total</span>
            <p className="text-2xl font-extrabold text-slate-900 mt-1">{formatMoney(summary?.saldoTotal || 0)}</p>
          </div>
          <div className="p-4 bg-emerald-50 border border-emerald-200 rounded-xl text-center">
            <span className="text-xs text-emerald-800 uppercase font-semibold">Total Ingresos Históricos</span>
            <p className="text-2xl font-extrabold text-emerald-700 mt-1">{formatMoney(summary?.totalEntradas || 0)}</p>
          </div>
          <div className="p-4 bg-rose-50 border border-rose-200 rounded-xl text-center">
            <span className="text-xs text-rose-800 uppercase font-semibold">Total Egresos Históricos</span>
            <p className="text-2xl font-extrabold text-rose-700 mt-1">{formatMoney(summary?.totalSalidas || 0)}</p>
          </div>
        </div>

        {/* Tabla Detallada de Cajas */}
        <div>
          <h3 className="text-sm font-bold text-slate-800 uppercase tracking-wider mb-3 flex items-center space-x-1.5">
            <Wallet className="w-4 h-4 text-amber-600" />
            <span>Desglose Consolidado por Caja</span>
          </h3>

          {/* Vista Móvil en Tarjetas (< md, oculta al imprimir) */}
          <div className="md:hidden print:hidden space-y-3">
            {cajas.map((c) => (
              <div key={c.id} className="bg-white rounded-xl border border-slate-200 p-3.5 shadow-2xs space-y-2">
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <div className="flex items-center space-x-1.5 flex-wrap">
                      <span className="font-mono font-bold text-xs text-slate-400">#{c.id}</span>
                      <span className="font-bold text-sm text-slate-900">{c.nombre}</span>
                      <span className={`px-2 py-0.5 rounded text-[10px] font-bold ${c.activa ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-200 text-slate-700'}`}>
                        {c.activa ? 'Activa' : 'Inactiva'}
                      </span>
                    </div>
                    <p className="text-xs text-slate-500 mt-0.5">{c.finalidad}</p>
                  </div>
                  <span className="text-sm font-extrabold text-slate-900 whitespace-nowrap shrink-0">
                    {formatMoney(c.saldoActual)}
                  </span>
                </div>
                <div className="flex justify-between text-[11px] text-slate-500 pt-2 border-t border-slate-100">
                  <span>Último Conteo:</span>
                  <span className="font-medium text-slate-700">
                    {c.ultimoConteoFecha ? new Date(c.ultimoConteoFecha).toLocaleDateString('es-MX') : 'Pendiente'}
                  </span>
                </div>
              </div>
            ))}

            <div className="bg-slate-900 text-white rounded-xl p-4 flex items-center justify-between shadow-sm">
              <span className="text-xs font-bold uppercase tracking-wider text-slate-300">Total General de Tesorería</span>
              <span className="text-base font-black text-amber-400">
                {formatMoney(cajas.filter(c => c.activa).reduce((acc, curr) => acc + curr.saldoActual, 0))}
              </span>
            </div>
          </div>

          {/* Vista Desktop/Tablet y Modo Impresión en Tabla */}
          <div className="hidden md:block print:block overflow-x-auto border border-slate-200 rounded-lg">
            <table className="w-full text-xs text-left">
              <thead className="bg-slate-100 text-slate-700 font-bold uppercase">
                <tr>
                  <th className="p-3">ID</th>
                  <th className="p-3">Nombre de la Caja</th>
                  <th className="p-3">Finalidad de los Fondos</th>
                  <th className="p-3">Estado</th>
                  <th className="p-3">Último Conteo</th>
                  <th className="p-3 text-right">Saldo Actual (MXN)</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {cajas.map((c) => (
                  <tr key={c.id} className="hover:bg-slate-50">
                    <td className="p-3 font-mono font-bold text-slate-500">#{c.id}</td>
                    <td className="p-3 font-bold text-slate-900">{c.nombre}</td>
                    <td className="p-3 text-slate-600">{c.finalidad}</td>
                    <td className="p-3">
                      <span className={`px-2 py-0.5 rounded text-[10px] font-bold ${c.activa ? 'bg-emerald-100 text-emerald-800' : 'bg-slate-200 text-slate-700'}`}>
                        {c.activa ? 'Activa' : 'Inactiva'}
                      </span>
                    </td>
                    <td className="p-3 text-slate-600">
                      {c.ultimoConteoFecha ? new Date(c.ultimoConteoFecha).toLocaleDateString('es-MX') : 'Pendiente'}
                    </td>
                    <td className="p-3 text-right font-extrabold text-slate-900">{formatMoney(c.saldoActual)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot className="bg-slate-50 border-t border-slate-200 font-bold text-xs">
                <tr>
                  <td colSpan={5} className="p-3 text-right text-slate-700 uppercase">
                    Total General de Tesorería:
                  </td>
                  <td className="p-3 text-right text-base text-slate-950 font-black">
                    {formatMoney(cajas.filter(c => c.activa).reduce((acc, curr) => acc + curr.saldoActual, 0))}
                  </td>
                </tr>
              </tfoot>
            </table>
          </div>
        </div>

        {/* Firmas de Responsabilidad */}
        <div className="pt-12 grid grid-cols-2 gap-8 text-center text-xs text-slate-600 print-avoid-break">
          <div className="border-t border-slate-400 pt-2">
            <p className="font-bold text-slate-800">Tesorero Responsable</p>
            <p className="text-[11px] text-slate-500">Grupo Apostólico Omega</p>
          </div>
          <div className="border-t border-slate-400 pt-2">
            <p className="font-bold text-slate-800">Visto Bueno / Auditoría</p>
            <p className="text-[11px] text-slate-500">Consejo de Administración</p>
          </div>
        </div>
      </div>
    </div>
  );
};
