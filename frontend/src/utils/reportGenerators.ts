import {
  AlignmentType,
  BorderStyle,
  Document,
  Footer,
  Header,
  HeadingLevel,
  ImageRun,
  Packer,
  PageBreak,
  PageNumber,
  Paragraph,
  ShadingType,
  Table,
  TableCell,
  TableRow,
  TextRun,
  WidthType,
} from 'docx';
import PptxGenJS from 'pptxgenjs';
import { ReporteGeneralPeriodo } from '../types';

const fmtMoney = (val: number) =>
  new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' }).format(val);

const fmtDate = (iso: string) =>
  new Date(iso).toLocaleDateString('es-MX', {
    day: '2-digit',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  });

const fmtShortDate = (iso: string) =>
  new Date(iso).toLocaleDateString('es-MX', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    timeZone: 'UTC',
  });

function triggerBlobDownload(blob: Blob, filename: string) {
  const url = window.URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  setTimeout(() => {
    a.remove();
    window.URL.revokeObjectURL(url);
  }, 1500);
}

/**
 * Genera una gráfica de barras nítida en PNG (Uint8Array) usando Canvas HTML5 para incrustar en Word.
 */
async function renderBarChartBytes(
  title: string,
  labels: string[],
  values: number[],
  colors: string[],
  isCurrency = true
): Promise<Uint8Array | null> {
  if (typeof document === 'undefined' || labels.length === 0) return null;

  const width = 900;
  const height = 400;
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const ctx = canvas.getContext('2d');
  if (!ctx) return null;

  // Fondo blanco
  ctx.fillStyle = '#ffffff';
  ctx.fillRect(0, 0, width, height);

  // Marco sutil
  ctx.strokeStyle = '#e2e8f0';
  ctx.lineWidth = 2;
  ctx.strokeRect(1, 1, width - 2, height - 2);

  // Título
  ctx.fillStyle = '#0f172a';
  ctx.font = 'bold 22px Segoe UI, Arial, sans-serif';
  ctx.textAlign = 'center';
  ctx.fillText(title, width / 2, 38);

  const padLeft = 95;
  const padRight = 35;
  const padTop = 65;
  const padBottom = 80;
  const chartW = width - padLeft - padRight;
  const chartH = height - padTop - padBottom;

  const maxAbs = Math.max(1, ...values.map((v) => Math.abs(v)));
  const minVal = Math.min(0, ...values);
  const maxVal = Math.max(0, ...values);
  const range = Math.max(1, maxVal - minVal);
  const zeroY = padTop + (maxVal / range) * chartH;

  // Líneas guía
  ctx.strokeStyle = '#cbd5e1';
  ctx.lineWidth = 1;
  ctx.beginPath();
  ctx.moveTo(padLeft, zeroY);
  ctx.lineTo(width - padRight, zeroY);
  ctx.stroke();

  const slotW = chartW / labels.length;
  const barW = Math.min(90, slotW * 0.55);

  labels.forEach((label, idx) => {
    const val = values[idx] ?? 0;
    const barH = (Math.abs(val) / range) * chartH;
    const x = padLeft + idx * slotW + (slotW - barW) / 2;
    const y = val >= 0 ? zeroY - barH : zeroY;

    ctx.fillStyle = colors[idx % colors.length] || '#0f172a';
    ctx.fillRect(x, y, barW, Math.max(2, barH));

    // Valor encima o debajo de la barra
    ctx.fillStyle = '#0f172a';
    ctx.font = 'bold 14px Segoe UI, Arial, sans-serif';
    ctx.textAlign = 'center';
    const valTxt = isCurrency ? fmtMoney(val) : `${val}`;
    const labelY = val >= 0 ? Math.max(padTop - 8, y - 8) : Math.min(height - padBottom + 16, y + barH + 16);
    ctx.fillText(valTxt, x + barW / 2, labelY);

    // Etiqueta del eje X
    ctx.fillStyle = '#475569';
    ctx.font = '13px Segoe UI, Arial, sans-serif';
    const shortLabel = label.length > 18 ? `${label.slice(0, 16)}…` : label;
    ctx.fillText(shortLabel, x + barW / 2, height - 32);
  });

  // Referencia de escala
  ctx.fillStyle = '#64748b';
  ctx.font = '12px Segoe UI, Arial, sans-serif';
  ctx.textAlign = 'right';
  ctx.fillText(isCurrency ? fmtMoney(maxAbs) : `${maxAbs}`, padLeft - 10, padTop + 8);

  const dataUrl = canvas.toDataURL('image/png');
  const base64 = dataUrl.split(',')[1];
  const binary = atob(base64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }
  return bytes;
}

// ─── HELPERS PARA WORD (.docx) ───────────────────────────────────────────────

function wordHeading(text: string): Paragraph {
  return new Paragraph({
    text,
    heading: HeadingLevel.HEADING_1,
    spacing: { before: 280, after: 120 },
    border: {
      bottom: { color: 'F59E0B', space: 4, style: BorderStyle.SINGLE, size: 12 },
    },
  });
}

function wordSubheading(text: string): Paragraph {
  return new Paragraph({
    spacing: { before: 180, after: 80 },
    children: [
      new TextRun({
        text,
        bold: true,
        size: 22,
        color: '1E293B',
      }),
    ],
  });
}

function wordTable(headers: string[], rows: string[][], rightAlignCols: number[] = []): Table {
  const headerRow = new TableRow({
    tableHeader: true,
    children: headers.map(
      (h, i) =>
        new TableCell({
          shading: { type: ShadingType.CLEAR, fill: '0F172A' },
          margins: { top: 100, bottom: 100, left: 110, right: 110 },
          children: [
            new Paragraph({
              alignment: rightAlignCols.includes(i) ? AlignmentType.RIGHT : AlignmentType.LEFT,
              children: [new TextRun({ text: h, bold: true, color: 'FCD34D', size: 18 })],
            }),
          ],
        })
    ),
  });

  const dataRows = rows.map(
    (r, rIdx) =>
      new TableRow({
        children: r.map(
          (cellText, cIdx) =>
            new TableCell({
              shading: {
                type: ShadingType.CLEAR,
                fill: rIdx % 2 === 1 ? 'F8FAFC' : 'FFFFFF',
              },
              margins: { top: 80, bottom: 80, left: 110, right: 110 },
              children: [
                new Paragraph({
                  alignment: rightAlignCols.includes(cIdx) ? AlignmentType.RIGHT : AlignmentType.LEFT,
                  children: [new TextRun({ text: cellText, size: 18, color: '1E293B' })],
                }),
              ],
            })
        ),
      })
  );

  return new Table({
    width: { size: 100, type: WidthType.PERCENTAGE },
    rows: [headerRow, ...dataRows],
  });
}

// ─── GENERADOR DE WORD (.docx) ────────────────────────────────────────────────

export async function generateOmegaWordReport(data: ReporteGeneralPeriodo): Promise<void> {
  const periodoStr = `Del ${fmtDate(data.fechaInicio)} al ${fmtDate(data.fechaFin)}`;
  const fechaGenStr = new Date(data.fechaGeneracion).toLocaleString('es-MX');

  const contentChildren: (Paragraph | Table)[] = [];

  // 1. Resumen General
  contentChildren.push(wordHeading('1. Resumen General del Periodo'));
  const r = data.resumenGeneral;
  contentChildren.push(
    wordTable(
      ['Indicador del Grupo', 'Resultado en el Periodo'],
      [
        ['Actividades registradas en el periodo', `${r.actividadesRealizadas} actividad(es)`],
        ['Eventos activos en el periodo', `${r.eventosRealizados} evento(s)`],
        ['Ingresos totales registrados (Tesorería)', fmtMoney(r.ingresosPeriodo)],
        ['Egresos totales registrados (Tesorería)', fmtMoney(r.egresosPeriodo)],
        ['Balance financiero del periodo (Ingresos - Egresos)', fmtMoney(r.balancePeriodo)],
        ['Saldo actual combinado de todas las cajas', fmtMoney(r.saldoActualCombinadoCajas)],
        ['Total de ventas realizadas', `${r.totalVentas} venta(s) (${fmtMoney(r.totalVendidoVentas)})`],
        ['Importe efectivamente recibido en ventas', fmtMoney(r.totalRecibidoVentas)],
        ['Saldo pendiente de cobro en ventas', fmtMoney(r.saldoPendienteVentas)],
        ['Presupuestos asignados a áreas', fmtMoney(r.presupuestosAsignadosPeriodo)],
        ['Gastos ejercidos por áreas', fmtMoney(r.gastosAreasPeriodo)],
        ['Deudas asignadas en el periodo', fmtMoney(r.deudasAsignadasPeriodo)],
        ['Pagos de deudas recibidos en el periodo', fmtMoney(r.deudasPagadasPeriodo)],
        ['Saldo pendiente en deudas del periodo', fmtMoney(r.deudasPendientesPeriodo)],
      ],
      [1]
    )
  );

  // 2. Actividades y Eventos
  if (data.actividadesYEventos.tieneDatos) {
    contentChildren.push(wordHeading('2. Actividades y Eventos'));
    if (data.actividadesYEventos.eventos.length > 0) {
      contentChildren.push(wordSubheading('Eventos del Periodo'));
      contentChildren.push(
        wordTable(
          ['Evento', 'Fecha', 'Ubicación', 'Estado'],
          data.actividadesYEventos.eventos.map((ev) => [
            ev.nombre,
            fmtShortDate(ev.fechaHora),
            ev.ubicacion || 'No especificada',
            ev.estado,
          ])
        )
      );
    }
    if (data.actividadesYEventos.actividades.length > 0) {
      contentChildren.push(wordSubheading('Actividades con Aportación / Costo'));
      contentChildren.push(
        wordTable(
          ['Actividad', 'Fecha', 'Costo Unit.', 'Participantes', 'Total Asignado', 'Recaudado'],
          data.actividadesYEventos.actividades.map((a) => [
            a.nombre,
            fmtShortDate(a.fechaActividad),
            fmtMoney(a.importePorIntegrante),
            `${a.participantesActivos}`,
            fmtMoney(a.totalAsignado),
            fmtMoney(a.totalRecaudado),
          ]),
          [2, 3, 4, 5]
        )
      );
    }
  }

  // 3. Información Financiera y Cajas
  if (data.informacionFinanciera.tieneDatos) {
    const fin = data.informacionFinanciera;
    contentChildren.push(wordHeading('3. Información Financiera y Resumen de Cajas'));
    contentChildren.push(
      new Paragraph({
        spacing: { after: 120 },
        children: [
          new TextRun({
            text: `Nota metodológica: Las transferencias internas entre cajas (${fmtMoney(fin.transferenciasInternasPeriodo)}) no se contabilizan como nuevos ingresos ni egresos del grupo.`,
            italics: true,
            size: 18,
            color: '475569',
          }),
        ],
      })
    );

    const chartFin = await renderBarChartBytes(
      'Movimientos Financieros del Periodo (MXN)',
      ['Ingresos', 'Egresos', 'Balance Neto'],
      [fin.ingresosPeriodo, fin.egresosPeriodo, fin.diferenciaIngresosEgresos],
      ['#10b981', '#e11d48', fin.diferenciaIngresosEgresos >= 0 ? '#0f172a' : '#b91c1c']
    );
    if (chartFin) {
      contentChildren.push(
        new Paragraph({
          alignment: AlignmentType.CENTER,
          spacing: { before: 80, after: 140 },
          children: [
            new ImageRun({
              data: chartFin,
              transformation: { width: 520, height: 230 },
              type: 'png',
            }),
          ],
        })
      );
    }

    if (fin.distribucionIngresos.length > 0) {
      contentChildren.push(wordSubheading('Distribución de Ingresos por Concepto'));
      contentChildren.push(
        wordTable(
          ['Concepto', 'Movimientos', 'Importe Total'],
          fin.distribucionIngresos.map((d) => [d.concepto, `${d.cantidadMovimientos}`, fmtMoney(d.importeTotal)]),
          [1, 2]
        )
      );
    }

    if (fin.distribucionEgresos.length > 0) {
      contentChildren.push(wordSubheading('Distribución de Egresos por Concepto'));
      contentChildren.push(
        wordTable(
          ['Concepto', 'Movimientos', 'Importe Total'],
          fin.distribucionEgresos.map((d) => [d.concepto, `${d.cantidadMovimientos}`, fmtMoney(d.importeTotal)]),
          [1, 2]
        )
      );
    }

    if (fin.cajas.length > 0) {
      contentChildren.push(wordSubheading('Resumen Individual de Cada Caja'));
      contentChildren.push(
        wordTable(
          ['Caja', 'Saldo Inicial', 'Ingresos', 'Egresos', 'Transf. Rec.', 'Transf. Env.', 'Saldo Final Periodo', 'Saldo Actual'],
          fin.cajas.map((c) => [
            c.nombre,
            fmtMoney(c.saldoInicialPeriodo),
            fmtMoney(c.ingresosPeriodo),
            fmtMoney(c.egresosPeriodo),
            fmtMoney(c.transferenciasRecibidasPeriodo),
            fmtMoney(c.transferenciasEnviadasPeriodo),
            fmtMoney(c.saldoFinalPeriodo),
            fmtMoney(c.saldoActual),
          ]),
          [1, 2, 3, 4, 5, 6, 7]
        )
      );

      contentChildren.push(wordSubheading('Resumen Total Combinado de Cajas'));
      contentChildren.push(
        wordTable(
          ['Concepto Consolidado', 'Importe (MXN)'],
          [
            ['Saldo inicial combinado del periodo', fmtMoney(fin.totalesCajas.saldoInicialCombinado)],
            ['Total de ingresos de todas las cajas', fmtMoney(fin.totalesCajas.totalIngresosCajas)],
            ['Total de egresos de todas las cajas', fmtMoney(fin.totalesCajas.totalEgresosCajas)],
            ['Total de transferencias internas entre cajas', fmtMoney(fin.totalesCajas.totalTransferenciasInternas)],
            ['Saldo final combinado del periodo', fmtMoney(fin.totalesCajas.saldoFinalCombinado)],
            ['Saldo actual combinado al emitir el reporte', fmtMoney(fin.totalesCajas.saldoActualCombinado)],
          ],
          [1]
        )
      );
    }
  }

  // 4. Ventas del Periodo
  if (data.ventas.tieneDatos) {
    const v = data.ventas;
    contentChildren.push(wordHeading('4. Resumen de Ventas del Periodo'));
    contentChildren.push(
      wordTable(
        ['Indicador de Ventas', 'Valor'],
        [
          ['Total de ventas del periodo', `${v.totalVentas} (${v.ventasPagadasCompletas} pagadas / ${v.ventasConSaldoPendiente} pendientes)`],
          ['Importe total vendido', fmtMoney(v.importeTotalVendido)],
          ['Recibido en efectivo', fmtMoney(v.totalRecibidoEfectivo)],
          ['Recibido por transferencia', fmtMoney(v.totalRecibidoTransferencia)],
          ['Total efectivamente recibido', fmtMoney(v.totalRecibidoReal)],
          ['Total ingresado a cajas', fmtMoney(v.totalIngresadoCajas)],
          ['Saldo pendiente de cobro', fmtMoney(v.saldoPendienteCobro)],
        ],
        [1]
      )
    );

    if (v.detalleVentas.length > 0) {
      contentChildren.push(wordSubheading('Detalle por Venta'));
      contentChildren.push(
        wordTable(
          ['Venta', 'Fecha', 'Estado', 'Vendido', 'Recibido', 'Pendiente'],
          v.detalleVentas.map((dv) => [
            dv.nombre,
            fmtShortDate(dv.fechaVenta),
            dv.estado,
            fmtMoney(dv.totalVendido),
            fmtMoney(dv.importeRecibido),
            fmtMoney(dv.saldoPendiente),
          ]),
          [3, 4, 5]
        )
      );
    }

    if (v.productosMasVendidos.length > 0) {
      contentChildren.push(wordSubheading('Productos Más Vendidos'));
      const topProds = v.productosMasVendidos.slice(0, 8);
      const chartProd = await renderBarChartBytes(
        'Unidades Vendidas por Producto (Top)',
        topProds.map((p) => p.productoNombre),
        topProds.map((p) => p.cantidadVendida),
        ['#f59e0b', '#0f172a', '#10b981', '#3b82f6'],
        false
      );
      if (chartProd) {
        contentChildren.push(
          new Paragraph({
            alignment: AlignmentType.CENTER,
            spacing: { before: 60, after: 120 },
            children: [
              new ImageRun({
                data: chartProd,
                transformation: { width: 520, height: 230 },
                type: 'png',
              }),
            ],
          })
        );
      }
      contentChildren.push(
        wordTable(
          ['Producto', 'Unidades Vendidas', 'Importe Generado'],
          v.productosMasVendidos.map((p) => [p.productoNombre, `${p.cantidadVendida}`, fmtMoney(p.importeTotalGenerado)]),
          [1, 2]
        )
      );
    }
  }

  // 5. Presupuestos y Áreas
  if (data.presupuestosYAreas.tieneDatos) {
    const p = data.presupuestosYAreas;
    contentChildren.push(wordHeading('5. Presupuestos y Áreas'));
    contentChildren.push(
      wordTable(
        ['Área', 'Asignado', 'Gastos', 'Devoluciones', 'Ajustes', 'Saldo Actual', 'Movs.'],
        p.areas.map((a) => [
          a.areaNombre,
          fmtMoney(a.presupuestoAsignadoPeriodo),
          fmtMoney(a.gastosPeriodo),
          fmtMoney(a.devolucionesPeriodo),
          fmtMoney(a.ajustesPeriodo),
          fmtMoney(a.saldoDisponibleActual),
          `${a.cantidadMovimientosPeriodo}`,
        ]),
        [1, 2, 3, 4, 5, 6]
      )
    );
  }

  // 6. Resumen de Deudas
  if (data.deudas.tieneDatos) {
    const d = data.deudas;
    contentChildren.push(wordHeading('6. Resumen General de Deudas (Cifras Agrupadas)'));
    contentChildren.push(
      wordTable(
        ['Concepto de Deudas', 'Valor'],
        [
          ['Importe total asignado en actividades del periodo', fmtMoney(d.importeAsignadoPeriodo)],
          ['Importe total pagado durante el periodo (confirmado)', fmtMoney(d.importePagadoPeriodo)],
          ['Ajustes aplicados (sin cajas)', fmtMoney(d.importeAjustadoPeriodo)],
          ['Importe pendiente de pago', fmtMoney(d.importePendientePeriodo)],
          ['Registros liquidados / pendientes', `${d.deudasLiquidadas} liquidado(s) · ${d.deudasPendientes} pendiente(s)`],
        ],
        [1]
      )
    );

    if (d.detallePorActividad.length > 0) {
      contentChildren.push(wordSubheading('Detalle Agrupado por Actividad'));
      contentChildren.push(
        wordTable(
          ['Actividad', 'Fecha', 'Asignado', 'Pagado', 'Pendiente', 'Estado'],
          d.detallePorActividad.map((da) => [
            da.nombreActividad,
            fmtShortDate(da.fechaActividad),
            fmtMoney(da.importeAsignado),
            fmtMoney(da.totalPagado),
            fmtMoney(da.saldoPendiente),
            da.estadoGeneral,
          ]),
          [2, 3, 4]
        )
      );
    }
  }

  // 7. Conclusiones
  contentChildren.push(wordHeading('7. Conclusiones Generales del Periodo'));
  data.conclusiones.forEach((c) => {
    contentChildren.push(
      new Paragraph({
        bullet: { level: 0 },
        spacing: { after: 80 },
        children: [new TextRun({ text: c, size: 20, color: '1E293B' })],
      })
    );
  });

  const doc = new Document({
    sections: [
      // Sección 1: Portada Formal
      {
        properties: {},
        children: [
          new Paragraph({ spacing: { before: 1400 } }),
          new Paragraph({
            alignment: AlignmentType.CENTER,
            spacing: { after: 200 },
            children: [
              new TextRun({ text: 'Ω', bold: true, size: 96, color: 'F59E0B' }),
            ],
          }),
          new Paragraph({
            alignment: AlignmentType.CENTER,
            spacing: { after: 160 },
            children: [
              new TextRun({
                text: 'GRUPO APOSTÓLICO OMEGA',
                bold: true,
                size: 40,
                color: '0F172A',
              }),
            ],
          }),
          new Paragraph({
            alignment: AlignmentType.CENTER,
            spacing: { after: 400 },
            children: [
              new TextRun({
                text: 'INFORME GENERAL DEL GRUPO',
                bold: true,
                size: 30,
                color: 'B45309',
              }),
            ],
          }),
          new Paragraph({
            alignment: AlignmentType.CENTER,
            spacing: { after: 140 },
            children: [
              new TextRun({ text: 'Periodo del informe: ', bold: true, size: 24, color: '334155' }),
              new TextRun({ text: periodoStr, size: 24, color: '0F172A' }),
            ],
          }),
          new Paragraph({
            alignment: AlignmentType.CENTER,
            spacing: { after: 140 },
            children: [
              new TextRun({ text: 'Fecha de generación: ', bold: true, size: 20, color: '475569' }),
              new TextRun({ text: fechaGenStr, size: 20, color: '475569' }),
            ],
          }),
          new Paragraph({
            alignment: AlignmentType.CENTER,
            children: [
              new TextRun({ text: `Emitido por: ${data.generadoPor} · Moneda: MXN`, size: 18, color: '64748B' }),
            ],
          }),
          new Paragraph({ children: [new PageBreak()] }),
        ],
      },
      // Sección 2: Contenido con encabezado, pie y numeración de página
      {
        headers: {
          default: new Header({
            children: [
              new Paragraph({
                alignment: AlignmentType.RIGHT,
                children: [
                  new TextRun({
                    text: `Grupo Apostólico Omega · Informe General (${fmtShortDate(data.fechaInicio)} - ${fmtShortDate(data.fechaFin)})`,
                    size: 16,
                    color: '64748B',
                  }),
                ],
              }),
            ],
          }),
        },
        footers: {
          default: new Footer({
            children: [
              new Paragraph({
                alignment: AlignmentType.RIGHT,
                children: [
                  new TextRun({ text: 'Omega Tesorería · Página ', size: 16, color: '64748B' }),
                  new TextRun({ children: [PageNumber.CURRENT], size: 16, color: '0F172A', bold: true }),
                  new TextRun({ text: ' de ', size: 16, color: '64748B' }),
                  new TextRun({ children: [PageNumber.TOTAL_PAGES], size: 16, color: '0F172A', bold: true }),
                ],
              }),
            ],
          }),
        },
        children: contentChildren,
      },
    ],
  });

  const blob = await Packer.toBlob(doc);
  const fileName = `Omega_Informe_General_${data.fechaInicio.slice(0, 10)}_${data.fechaFin.slice(0, 10)}.docx`;
  triggerBlobDownload(blob, fileName);
}

// ─── GENERADOR DE POWERPOINT (.pptx) ──────────────────────────────────────────

export async function generateOmegaPptxReport(data: ReporteGeneralPeriodo): Promise<void> {
  const pptx = new PptxGenJS();
  pptx.layout = 'LAYOUT_16x9';
  pptx.author = data.generadoPor;
  pptx.company = 'Grupo Apostólico Omega';
  pptx.title = 'Informe General del Grupo';

  const periodoStr = `Del ${fmtDate(data.fechaInicio)} al ${fmtDate(data.fechaFin)}`;
  const fechaGenStr = new Date(data.fechaGeneracion).toLocaleDateString('es-MX');

  const addSlideHeader = (slide: PptxGenJS.Slide, title: string, subtitle?: string) => {
    slide.background = { color: 'F8FAFC' };
    slide.addShape(pptx.ShapeType.rect, { x: 0, y: 0, w: 10, h: 0.85, fill: { color: '0F172A' } });
    slide.addText('Ω', { x: 0.3, y: 0.14, w: 0.5, h: 0.55, fontSize: 22, bold: true, color: 'F59E0B', align: 'center' });
    slide.addText(title, { x: 0.9, y: 0.12, w: 8.8, h: 0.38, fontSize: 18, bold: true, color: 'FFFFFF' });
    if (subtitle) {
      slide.addText(subtitle, { x: 0.9, y: 0.48, w: 8.8, h: 0.25, fontSize: 10, color: 'FCD34D' });
    }
    slide.addText(`Grupo Apostólico Omega · ${periodoStr}`, {
      x: 0.4,
      y: 5.3,
      w: 9.2,
      h: 0.25,
      fontSize: 9,
      color: '64748B',
    });
  };

  // 1. Portada
  const s1 = pptx.addSlide();
  s1.background = { color: '0F172A' };
  s1.addShape(pptx.ShapeType.roundRect, { x: 4.35, y: 0.8, w: 1.3, h: 1.3, fill: { color: 'F59E0B' }, rectRadius: 0.2 });
  s1.addText('Ω', { x: 4.35, y: 0.8, w: 1.3, h: 1.3, fontSize: 48, bold: true, color: '020617', align: 'center', valign: 'middle' });
  s1.addText('GRUPO APOSTÓLICO OMEGA', { x: 0.8, y: 2.35, w: 8.4, h: 0.6, fontSize: 30, bold: true, color: 'FFFFFF', align: 'center' });
  s1.addText('INFORME GENERAL DEL GRUPO', { x: 0.8, y: 2.95, w: 8.4, h: 0.45, fontSize: 18, bold: true, color: 'FCD34D', align: 'center' });
  s1.addText(`Periodo: ${periodoStr}`, { x: 1.2, y: 3.7, w: 7.6, h: 0.35, fontSize: 14, color: 'E2E8F0', align: 'center' });
  s1.addText(`Generado el ${fechaGenStr} · Moneda: MXN`, { x: 1.2, y: 4.15, w: 7.6, h: 0.3, fontSize: 11, color: '94A3B8', align: 'center' });

  // 2. Resumen General
  const s2 = pptx.addSlide();
  addSlideHeader(s2, 'Resumen General del Periodo', periodoStr);
  const r = data.resumenGeneral;
  const kpis: { label: string; value: string; color: string }[] = [
    { label: 'INGRESOS DEL PERIODO', value: fmtMoney(r.ingresosPeriodo), color: '047857' },
    { label: 'EGRESOS DEL PERIODO', value: fmtMoney(r.egresosPeriodo), color: 'BE123C' },
    { label: 'BALANCE DEL PERIODO', value: fmtMoney(r.balancePeriodo), color: '0F172A' },
    { label: 'SALDO ACTUAL EN CAJAS', value: fmtMoney(r.saldoActualCombinadoCajas), color: 'B45309' },
    { label: 'VENTAS RECIBIDAS / TOTAL', value: `${fmtMoney(r.totalRecibidoVentas)} / ${fmtMoney(r.totalVendidoVentas)}`, color: '1D4ED8' },
    { label: 'DEUDAS PENDIENTES', value: fmtMoney(r.deudasPendientesPeriodo), color: '7E22CE' },
  ];
  kpis.forEach((k, idx) => {
    const col = idx % 3;
    const row = Math.floor(idx / 3);
    const x = 0.45 + col * 3.1;
    const y = 1.15 + row * 1.85;
    s2.addShape(pptx.ShapeType.roundRect, { x, y, w: 2.9, h: 1.55, fill: { color: 'FFFFFF' }, line: { color: 'CBD5E1', width: 1 }, rectRadius: 0.1 });
    s2.addText(k.label, { x: x + 0.15, y: y + 0.2, w: 2.6, h: 0.35, fontSize: 9, bold: true, color: '64748B' });
    s2.addText(k.value, { x: x + 0.15, y: y + 0.65, w: 2.6, h: 0.6, fontSize: 16, bold: true, color: k.color });
  });

  const pptHeaderCell = (text: string, align: 'left' | 'right' = 'left'): PptxGenJS.TableCell => ({
    text,
    options: { bold: true, fill: { color: '0F172A' }, color: 'FCD34D', align },
  });
  const pptCell = (text: string, align: 'left' | 'right' = 'left', bold = false): PptxGenJS.TableCell => ({
    text,
    options: { align, bold },
  });

  // 3. Actividades y Eventos (solo si hay datos)
  if (data.actividadesYEventos.tieneDatos) {
    const s3 = pptx.addSlide();
    addSlideHeader(s3, 'Actividades y Eventos del Periodo', `${data.actividadesYEventos.eventos.length} evento(s) · ${data.actividadesYEventos.actividades.length} actividad(es)`);
    const rows: PptxGenJS.TableRow[] = [
      [
        pptHeaderCell('Tipo'),
        pptHeaderCell('Nombre'),
        pptHeaderCell('Fecha'),
        pptHeaderCell('Detalle / Recaudado'),
      ],
      ...data.actividadesYEventos.eventos.slice(0, 5).map((ev) => [
        pptCell('Evento'),
        pptCell(ev.nombre),
        pptCell(fmtShortDate(ev.fechaHora)),
        pptCell(`${ev.estado}${ev.ubicacion ? ` · ${ev.ubicacion}` : ''}`),
      ]),
      ...data.actividadesYEventos.actividades.slice(0, 6).map((a) => [
        pptCell('Actividad'),
        pptCell(a.nombre),
        pptCell(fmtShortDate(a.fechaActividad)),
        pptCell(`Costo ${fmtMoney(a.importePorIntegrante)} · Recaudado ${fmtMoney(a.totalRecaudado)}`),
      ]),
    ];
    s3.addTable(rows, { x: 0.4, y: 1.1, w: 9.2, fontSize: 10, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.36 });
  }

  // 4. Ingresos y Egresos del Periodo (solo si hay datos)
  if (data.informacionFinanciera.tieneDatos) {
    const fin = data.informacionFinanciera;
    const s4 = pptx.addSlide();
    addSlideHeader(s4, 'Ingresos y Egresos del Periodo', 'Sin duplicar transferencias internas entre cajas');
    s4.addChart(
      pptx.ChartType.bar,
      [
        {
          name: 'Importe (MXN)',
          labels: ['Ingresos', 'Egresos', 'Balance Neto'],
          values: [fin.ingresosPeriodo, fin.egresosPeriodo, fin.diferenciaIngresosEgresos],
        },
      ],
      {
        x: 0.4,
        y: 1.1,
        w: 5.4,
        h: 3.9,
        chartColors: ['10B981'],
        showValue: true,
        valAxisLabelFormatCode: '$#,##0',
      }
    );

    const resumenRows: PptxGenJS.TableRow[] = [
      [pptHeaderCell('Concepto'), pptHeaderCell('Importe', 'right')],
      [pptCell('Ingresos del periodo'), pptCell(fmtMoney(fin.ingresosPeriodo), 'right')],
      [pptCell('Egresos del periodo'), pptCell(fmtMoney(fin.egresosPeriodo), 'right')],
      [pptCell('Diferencia neta'), pptCell(fmtMoney(fin.diferenciaIngresosEgresos), 'right', true)],
      [pptCell('Transferencias internas'), pptCell(fmtMoney(fin.transferenciasInternasPeriodo), 'right')],
    ];
    s4.addTable(resumenRows, { x: 6.0, y: 1.2, w: 3.6, fontSize: 11, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.45 });

    // 5. Resumen Individual de Cajas + Total Combinado
    if (fin.cajas.length > 0) {
      const s5 = pptx.addSlide();
      addSlideHeader(s5, 'Resumen Individual de Cajas', 'Movimientos del periodo y saldo actual');
      const cajaRows: PptxGenJS.TableRow[] = [
        [
          pptHeaderCell('Caja'),
          pptHeaderCell('Inicial', 'right'),
          pptHeaderCell('Ingresos', 'right'),
          pptHeaderCell('Egresos', 'right'),
          pptHeaderCell('Transf. Neto', 'right'),
          pptHeaderCell('Saldo Final', 'right'),
          pptHeaderCell('Saldo Actual', 'right'),
        ],
        ...fin.cajas.map((c) => [
          pptCell(c.nombre),
          pptCell(fmtMoney(c.saldoInicialPeriodo), 'right'),
          pptCell(fmtMoney(c.ingresosPeriodo), 'right'),
          pptCell(fmtMoney(c.egresosPeriodo), 'right'),
          pptCell(fmtMoney(c.transferenciasRecibidasPeriodo - c.transferenciasEnviadasPeriodo), 'right'),
          pptCell(fmtMoney(c.saldoFinalPeriodo), 'right'),
          pptCell(fmtMoney(c.saldoActual), 'right', true),
        ]),
      ];
      s5.addTable(cajaRows, { x: 0.35, y: 1.1, w: 9.3, fontSize: 9.5, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.35 });

      const s6 = pptx.addSlide();
      addSlideHeader(s6, 'Total Combinado de Todas las Cajas', 'Distribución actual del patrimonio del grupo');
      s6.addChart(
        pptx.ChartType.bar,
        [
          {
            name: 'Saldo Actual (MXN)',
            labels: fin.cajas.map((c) => c.nombre),
            values: fin.cajas.map((c) => c.saldoActual),
          },
        ],
        {
          x: 0.4,
          y: 1.15,
          w: 5.5,
          h: 3.85,
          chartColors: ['0F172A'],
          showValue: true,
          valAxisLabelFormatCode: '$#,##0',
        }
      );
      s6.addTable(
        [
          [pptHeaderCell('Total Consolidado'), pptHeaderCell('Importe', 'right')],
          [pptCell('Saldo inicial combinado'), pptCell(fmtMoney(fin.totalesCajas.saldoInicialCombinado), 'right')],
          [pptCell('Ingresos combinados'), pptCell(fmtMoney(fin.totalesCajas.totalIngresosCajas), 'right')],
          [pptCell('Egresos combinados'), pptCell(fmtMoney(fin.totalesCajas.totalEgresosCajas), 'right')],
          [pptCell('Transferencias internas'), pptCell(fmtMoney(fin.totalesCajas.totalTransferenciasInternas), 'right')],
          [pptCell('Saldo final del periodo'), pptCell(fmtMoney(fin.totalesCajas.saldoFinalCombinado), 'right')],
          [pptCell('Saldo actual combinado'), pptCell(fmtMoney(fin.totalesCajas.saldoActualCombinado), 'right', true)],
        ],
        { x: 6.1, y: 1.2, w: 3.55, fontSize: 10, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.42 }
      );
    }
  }

  // 7. Resumen de Ventas y Productos más vendidos
  if (data.ventas.tieneDatos) {
    const v = data.ventas;
    const s7 = pptx.addSlide();
    addSlideHeader(s7, 'Resumen de Ventas del Periodo', `${v.totalVentas} venta(s) · ${v.ventasPagadasCompletas} pagadas · ${v.ventasConSaldoPendiente} pendientes`);
    s7.addTable(
      [
        [pptHeaderCell('Indicador de Ventas'), pptHeaderCell('Importe', 'right')],
        [pptCell('Total vendido'), pptCell(fmtMoney(v.importeTotalVendido), 'right', true)],
        [pptCell('Recibido en efectivo'), pptCell(fmtMoney(v.totalRecibidoEfectivo), 'right')],
        [pptCell('Recibido por transferencia'), pptCell(fmtMoney(v.totalRecibidoTransferencia), 'right')],
        [pptCell('Total recibido real'), pptCell(fmtMoney(v.totalRecibidoReal), 'right', true)],
        [pptCell('Saldo pendiente de cobro'), pptCell(fmtMoney(v.saldoPendienteCobro), 'right', true)],
      ],
      { x: 0.4, y: 1.15, w: 4.3, fontSize: 10.5, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.42 }
    );

    if (v.detalleVentas.length > 0) {
      s7.addTable(
        [
          [
            pptHeaderCell('Venta'),
            pptHeaderCell('Vendido', 'right'),
            pptHeaderCell('Recibido', 'right'),
            pptHeaderCell('Pendiente', 'right'),
          ],
          ...v.detalleVentas.slice(0, 7).map((dv) => [
            pptCell(dv.nombre),
            pptCell(fmtMoney(dv.totalVendido), 'right'),
            pptCell(fmtMoney(dv.importeRecibido), 'right'),
            pptCell(fmtMoney(dv.saldoPendiente), 'right'),
          ]),
        ],
        { x: 4.9, y: 1.15, w: 4.75, fontSize: 9.5, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.36 }
      );
    }

    if (v.productosMasVendidos.length > 0) {
      const s8 = pptx.addSlide();
      addSlideHeader(s8, 'Productos Más Vendidos del Periodo', 'Basado en unidades reales de pedidos activos');
      const top = v.productosMasVendidos.slice(0, 8);
      s8.addChart(
        pptx.ChartType.bar,
        [
          {
            name: 'Unidades Vendidas',
            labels: top.map((p) => p.productoNombre),
            values: top.map((p) => p.cantidadVendida),
          },
        ],
        { x: 0.4, y: 1.15, w: 5.2, h: 3.85, chartColors: ['F59E0B'], showValue: true }
      );
      s8.addTable(
        [
          [
            pptHeaderCell('Producto'),
            pptHeaderCell('Unidades', 'right'),
            pptHeaderCell('Total', 'right'),
          ],
          ...top.map((p) => [
            pptCell(p.productoNombre),
            pptCell(`${p.cantidadVendida}`, 'right'),
            pptCell(fmtMoney(p.importeTotalGenerado), 'right'),
          ]),
        ],
        { x: 5.8, y: 1.15, w: 3.85, fontSize: 9.5, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.36 }
      );
    }
  }

  // 9. Presupuestos y Áreas
  if (data.presupuestosYAreas.tieneDatos) {
    const p = data.presupuestosYAreas;
    const s9 = pptx.addSlide();
    addSlideHeader(s9, 'Presupuestos y Áreas', `Asignado: ${fmtMoney(p.totalAsignadoPeriodo)} · Gastado: ${fmtMoney(p.totalGastadoPeriodo)}`);
    s9.addTable(
      [
        [
          pptHeaderCell('Área'),
          pptHeaderCell('Asignado', 'right'),
          pptHeaderCell('Gastos', 'right'),
          pptHeaderCell('Saldo Actual', 'right'),
          pptHeaderCell('Movs.', 'right'),
        ],
        ...p.areas.slice(0, 9).map((a) => [
          pptCell(a.areaNombre),
          pptCell(fmtMoney(a.presupuestoAsignadoPeriodo), 'right'),
          pptCell(fmtMoney(a.gastosPeriodo), 'right'),
          pptCell(fmtMoney(a.saldoDisponibleActual), 'right', true),
          pptCell(`${a.cantidadMovimientosPeriodo}`, 'right'),
        ]),
      ],
      { x: 0.4, y: 1.15, w: 9.2, fontSize: 10, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.38 }
    );
  }

  // 10. Resumen de Deudas
  if (data.deudas.tieneDatos) {
    const d = data.deudas;
    const s10 = pptx.addSlide();
    addSlideHeader(s10, 'Resumen de Deudas y Pagos Pendientes', 'Cifras agrupadas por actividad (sin datos personales)');
    s10.addTable(
      [
        [
          pptHeaderCell('Actividad'),
          pptHeaderCell('Asignado', 'right'),
          pptHeaderCell('Pagado', 'right'),
          pptHeaderCell('Pendiente', 'right'),
          pptHeaderCell('Estado'),
        ],
        ...d.detallePorActividad.slice(0, 8).map((da) => [
          pptCell(da.nombreActividad),
          pptCell(fmtMoney(da.importeAsignado), 'right'),
          pptCell(fmtMoney(da.totalPagado), 'right'),
          pptCell(fmtMoney(da.saldoPendiente), 'right', true),
          pptCell(da.estadoGeneral),
        ]),
      ],
      { x: 0.4, y: 1.15, w: 9.2, fontSize: 10, border: { pt: 0.5, color: 'CBD5E1' }, rowH: 0.38 }
    );
  }

  // 11. Conclusiones Generales
  const s11 = pptx.addSlide();
  addSlideHeader(s11, 'Conclusiones Generales del Periodo', periodoStr);
  const bullets = data.conclusiones.map((c) => ({
    text: c,
    options: { bullet: true, fontSize: 13, color: '1E293B', breakLine: true, paraSpaceAfter: 10 },
  }));
  s11.addText(bullets, { x: 0.55, y: 1.15, w: 8.9, h: 3.9, valign: 'top' });

  const fileName = `Omega_Presentacion_General_${data.fechaInicio.slice(0, 10)}_${data.fechaFin.slice(0, 10)}.pptx`;
  const blob = (await pptx.write({ outputType: 'blob' })) as Blob;
  triggerBlobDownload(blob, fileName);
}
