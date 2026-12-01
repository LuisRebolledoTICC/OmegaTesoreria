const ALLOWED_IMAGE_MIME_TYPES = new Set([
  'image/jpeg',
  'image/jpg',
  'image/png',
  'image/webp',
  'image/heic',
  'image/heif',
]);

const ALLOWED_IMAGE_EXTENSIONS = new Set([
  '.jpg',
  '.jpeg',
  '.png',
  '.webp',
  '.heic',
  '.heif',
]);

const MAX_RAW_FILE_BYTES = 15 * 1024 * 1024; // 15 MB antes de comprimir
const MAX_UPLOAD_BYTES = 5 * 1024 * 1024; // 5 MB máximo tras comprimir
const MAX_DIMENSION_PX = 1600;

export function validateReceiptImageFile(file: File): void {
  const mime = (file.type || '').toLowerCase().trim();
  const name = file.name || '';
  const dotIdx = name.lastIndexOf('.');
  const ext = dotIdx >= 0 ? name.slice(dotIdx).toLowerCase() : '';

  if (mime && !ALLOWED_IMAGE_MIME_TYPES.has(mime)) {
    throw new Error(`El archivo "${file.name}" no tiene un formato de imagen permitido (solo JPG, PNG, WEBP o HEIC).`);
  }
  if (ext && !ALLOWED_IMAGE_EXTENSIONS.has(ext)) {
    throw new Error(`La extensión de "${file.name}" no está permitida (solo .jpg, .jpeg, .png, .webp o .heic).`);
  }
  if (!mime && !ext) {
    throw new Error(`No se pudo identificar el formato de "${file.name}".`);
  }
  if (file.size <= 0) {
    throw new Error(`El archivo "${file.name}" está vacío.`);
  }
  if (file.size > MAX_RAW_FILE_BYTES) {
    throw new Error(`La imagen "${file.name}" supera el límite máximo permitido de 15 MB.`);
  }
}

function loadImageElement(file: File): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const url = URL.createObjectURL(file);
    const img = new Image();
    img.onload = () => {
      URL.revokeObjectURL(url);
      resolve(img);
    };
    img.onerror = () => {
      URL.revokeObjectURL(url);
      reject(new Error(`No se pudo decodificar la imagen "${file.name}".`));
    };
    img.src = url;
  });
}

function canvasToBlob(canvas: HTMLCanvasElement, mimeType: string, quality: number): Promise<Blob | null> {
  return new Promise((resolve) => {
    canvas.toBlob((blob) => resolve(blob), mimeType, quality);
  });
}

function buildOutputFileName(originalName: string, targetMime: string): string {
  const base = originalName.replace(/\.[^/.]+$/, '').trim() || 'comprobante';
  const ext = targetMime === 'image/webp' ? '.webp' : '.jpg';
  return `${base}${ext}`;
}

/**
 * Reduce resolución (máx. 1600 px) y comprime la fotografía del comprobante
 * manteniendo la legibilidad del texto y montos antes de enviarla al servidor.
 */
export async function compressReceiptImage(file: File): Promise<File> {
  validateReceiptImageFile(file);

  let img: HTMLImageElement;
  try {
    img = await loadImageElement(file);
  } catch (err) {
    // Algunos navegadores no decodifican HEIC en <img>; si ya pesa <= 5 MB se envía directo
    const mime = (file.type || '').toLowerCase();
    if ((mime === 'image/heic' || mime === 'image/heif') && file.size <= MAX_UPLOAD_BYTES) {
      return file;
    }
    throw err;
  }

  let targetWidth = img.naturalWidth || img.width;
  let targetHeight = img.naturalHeight || img.height;

  if (targetWidth > MAX_DIMENSION_PX || targetHeight > MAX_DIMENSION_PX) {
    const ratio = Math.min(MAX_DIMENSION_PX / targetWidth, MAX_DIMENSION_PX / targetHeight);
    targetWidth = Math.max(1, Math.round(targetWidth * ratio));
    targetHeight = Math.max(1, Math.round(targetHeight * ratio));
  }

  const canvas = document.createElement('canvas');
  canvas.width = targetWidth;
  canvas.height = targetHeight;

  const ctx = canvas.getContext('2d');
  if (!ctx) {
    throw new Error('No se pudo inicializar el procesador de imagen del navegador.');
  }

  ctx.fillStyle = '#ffffff';
  ctx.fillRect(0, 0, targetWidth, targetHeight);
  ctx.drawImage(img, 0, 0, targetWidth, targetHeight);

  // Preferir WebP si el navegador lo soporta; de lo contrario JPEG
  let targetMime = 'image/webp';
  let blob = await canvasToBlob(canvas, targetMime, 0.78);
  if (!blob || blob.type !== 'image/webp') {
    targetMime = 'image/jpeg';
    blob = await canvasToBlob(canvas, targetMime, 0.8);
  }

  // Si aún supera 2 MB, aplicar segunda pasada con calidad más compacta
  if (blob && blob.size > 2 * 1024 * 1024) {
    const compact = await canvasToBlob(canvas, targetMime, 0.65);
    if (compact) blob = compact;
  }

  if (!blob) {
    throw new Error(`No se pudo comprimir la imagen "${file.name}".`);
  }

  if (blob.size > MAX_UPLOAD_BYTES) {
    throw new Error(`La imagen "${file.name}" sigue superando los 5 MB después de comprimir.`);
  }

  // Si la imagen original ya era más pequeña y ya cumplía dimensiones, conservar la menor
  if (
    blob.size >= file.size &&
    file.size <= MAX_UPLOAD_BYTES &&
    (img.naturalWidth || img.width) <= MAX_DIMENSION_PX &&
    (img.naturalHeight || img.height) <= MAX_DIMENSION_PX
  ) {
    return file;
  }

  return new File([blob], buildOutputFileName(file.name, targetMime), {
    type: targetMime,
    lastModified: Date.now(),
  });
}
