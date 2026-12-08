import { api } from '../services/api';
import { PushDispositivo } from '../types';

export type BrowserPushStatus =
  | 'unsupported'
  | 'denied'
  | 'subscribed'
  | 'unsubscribed';

function urlBase64ToUint8Array(base64String: string): Uint8Array<ArrayBuffer> {
  const padding = '='.repeat((4 - (base64String.length % 4)) % 4);
  const base64 = (base64String + padding).replace(/-/g, '+').replace(/_/g, '/');
  const rawData = window.atob(base64);
  const buffer = new ArrayBuffer(rawData.length);
  const outputArray = new Uint8Array(buffer);
  for (let i = 0; i < rawData.length; ++i) {
    outputArray[i] = rawData.charCodeAt(i);
  }
  return outputArray;
}

function arrayBufferToBase64Url(buffer: ArrayBuffer | null): string {
  if (!buffer) return '';
  const bytes = new Uint8Array(buffer);
  let binary = '';
  for (let i = 0; i < bytes.byteLength; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return window.btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function areKeysEqual(a: ArrayBuffer | null | undefined, b: Uint8Array): boolean {
  if (!a) return false;
  const viewA = new Uint8Array(a);
  if (viewA.byteLength !== b.byteLength) return false;
  for (let i = 0; i < viewA.byteLength; i++) {
    if (viewA[i] !== b[i]) return false;
  }
  return true;
}

async function getSwRegistration(): Promise<ServiceWorkerRegistration | undefined> {
  if (!('serviceWorker' in navigator)) return undefined;
  return (
    (await navigator.serviceWorker.getRegistration('/')) ||
    (await navigator.serviceWorker.getRegistration())
  );
}

export function isWebPushSupported(): boolean {
  return (
    typeof window !== 'undefined' &&
    'serviceWorker' in navigator &&
    'PushManager' in window &&
    'Notification' in window
  );
}

export function getPlatformPushGuidance(): string | null {
  if (typeof window === 'undefined') return null;
  const ua = window.navigator.userAgent || '';
  const isIosOrIpad = /iPad|iPhone|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
  const isStandalone =
    window.matchMedia?.('(display-mode: standalone)').matches ||
    Boolean((window.navigator as Navigator & { standalone?: boolean }).standalone);

  if (isIosOrIpad && !isStandalone) {
    return 'En iPhone y iPad (iOS/iPadOS 16.4+), primero instala Omega en tu pantalla de inicio (Compartir → Agregar a pantalla de inicio) y ábrela desde ahí para activar notificaciones Push.';
  }
  if (!isWebPushSupported()) {
    return 'Este navegador o dispositivo no admite Web Push. Las notificaciones internas de la campanita seguirán funcionando normalmente.';
  }
  if (Notification.permission === 'denied') {
    return 'El permiso de notificaciones está bloqueado en este navegador. Habilítalo en la configuración del sitio o del sistema para volver a activarlas.';
  }
  return null;
}

export async function getDevicePushStatus(): Promise<{
  status: BrowserPushStatus;
  dispositivosActivos: number;
  endpoint: string | null;
  dispositivos: PushDispositivo[];
  guidance: string | null;
}> {
  const guidance = getPlatformPushGuidance();

  if (!isWebPushSupported()) {
    const serverState = await api.getPushEstado().catch(() => ({
      suscritoEnEsteDispositivo: false,
      dispositivosActivos: 0,
      publicKey: '',
      dispositivos: [],
    }));
    return {
      status: 'unsupported',
      dispositivosActivos: serverState.dispositivosActivos,
      endpoint: null,
      dispositivos: serverState.dispositivos || [],
      guidance,
    };
  }

  if (Notification.permission === 'denied') {
    const serverState = await api.getPushEstado().catch(() => ({
      suscritoEnEsteDispositivo: false,
      dispositivosActivos: 0,
      publicKey: '',
      dispositivos: [],
    }));
    return {
      status: 'denied',
      dispositivosActivos: serverState.dispositivosActivos,
      endpoint: null,
      dispositivos: serverState.dispositivos || [],
      guidance,
    };
  }

  try {
    const reg = await getSwRegistration();
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    const endpoint = sub?.endpoint || null;
    const serverState = await api.getPushEstado(endpoint || undefined);

    return {
      status: endpoint && serverState.suscritoEnEsteDispositivo ? 'subscribed' : 'unsubscribed',
      dispositivosActivos: serverState.dispositivosActivos,
      endpoint,
      dispositivos: serverState.dispositivos || [],
      guidance: null,
    };
  } catch {
    return { status: 'unsubscribed', dispositivosActivos: 0, endpoint: null, dispositivos: [], guidance: null };
  }
}

export async function subscribeCurrentDevicePush(): Promise<{
  status: BrowserPushStatus;
  dispositivosActivos: number;
  dispositivos: PushDispositivo[];
  endpoint: string;
}> {
  if (!isWebPushSupported()) {
    throw new Error(getPlatformPushGuidance() || 'Tu dispositivo o navegador no soporta notificaciones Push web.');
  }

  // En iOS/iPadOS/macOS Safari, Notification.requestPermission() debe ejecutarse directamente tras el clic del usuario
  const permission = await Notification.requestPermission();
  if (permission !== 'granted') {
    throw new Error(
      permission === 'denied'
        ? 'El navegador bloqueó el permiso de notificaciones. Habilítalo en la configuración del sitio.'
        : 'No se otorgó permiso para enviar notificaciones.'
    );
  }

  let reg = await getSwRegistration();
  if (!reg) {
    reg = await navigator.serviceWorker.register('/sw.js', { scope: '/', updateViaCache: 'none' });
  }
  await navigator.serviceWorker.ready;

  const estado = await api.getPushEstado();
  if (!estado.publicKey) {
    throw new Error('El servidor no devolvió una clave pública VAPID válida.');
  }

  const expectedServerKey = urlBase64ToUint8Array(estado.publicKey);
  let sub = await reg.pushManager.getSubscription();

  // Si el navegador tenía una suscripción con clave VAPID distinta, renovarla
  if (sub && !areKeysEqual(sub.options?.applicationServerKey, expectedServerKey)) {
    await sub.unsubscribe().catch(() => false);
    sub = null;
  }

  if (!sub) {
    sub = await reg.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: expectedServerKey,
    });
  }

  const p256dh = arrayBufferToBase64Url(sub.getKey('p256dh'));
  const auth = arrayBufferToBase64Url(sub.getKey('auth'));
  const saved = await api.suscribirPush({
    endpoint: sub.endpoint,
    p256dh,
    auth,
  });

  return {
    status: 'subscribed',
    dispositivosActivos: saved.dispositivosActivos,
    dispositivos: saved.dispositivos || [],
    endpoint: sub.endpoint,
  };
}

export async function unsubscribeCurrentDevicePush(): Promise<{
  status: BrowserPushStatus;
  dispositivosActivos: number;
  dispositivos: PushDispositivo[];
}> {
  let endpoint: string | undefined;
  if (isWebPushSupported()) {
    const reg = await getSwRegistration();
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    if (sub) {
      endpoint = sub.endpoint;
      await sub.unsubscribe().catch(() => false);
    }
  }
  const saved = await api.desuscribirPush(endpoint);
  return {
    status: 'unsubscribed',
    dispositivosActivos: saved.dispositivosActivos,
    dispositivos: saved.dispositivos || [],
  };
}
