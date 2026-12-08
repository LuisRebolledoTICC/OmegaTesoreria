import { api } from '../services/api';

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

export function isWebPushSupported(): boolean {
  return (
    typeof window !== 'undefined' &&
    'serviceWorker' in navigator &&
    'PushManager' in window &&
    'Notification' in window
  );
}

export async function getDevicePushStatus(): Promise<{
  status: BrowserPushStatus;
  dispositivosActivos: number;
  endpoint: string | null;
}> {
  if (!isWebPushSupported()) {
    return { status: 'unsupported', dispositivosActivos: 0, endpoint: null };
  }

  if (Notification.permission === 'denied') {
    const serverState = await api.getPushEstado().catch(() => ({
      suscritoEnEsteDispositivo: false,
      dispositivosActivos: 0,
      publicKey: '',
    }));
    return {
      status: 'denied',
      dispositivosActivos: serverState.dispositivosActivos,
      endpoint: null,
    };
  }

  try {
    const reg = await navigator.serviceWorker.getRegistration('/sw.js');
    const sub = reg ? await reg.pushManager.getSubscription() : null;
    const endpoint = sub?.endpoint || null;
    const serverState = await api.getPushEstado(endpoint || undefined);

    return {
      status: endpoint && serverState.suscritoEnEsteDispositivo ? 'subscribed' : 'unsubscribed',
      dispositivosActivos: serverState.dispositivosActivos,
      endpoint,
    };
  } catch {
    return { status: 'unsubscribed', dispositivosActivos: 0, endpoint: null };
  }
}

export async function subscribeCurrentDevicePush(): Promise<{
  status: BrowserPushStatus;
  dispositivosActivos: number;
}> {
  if (!isWebPushSupported()) {
    throw new Error('Tu dispositivo o navegador no soporta notificaciones Push web.');
  }

  const permission = await Notification.requestPermission();
  if (permission !== 'granted') {
    throw new Error(
      permission === 'denied'
        ? 'El navegador bloqueó el permiso de notificaciones. Habilítalo en la configuración del sitio.'
        : 'No se otorgó permiso para enviar notificaciones.'
    );
  }

  let reg = await navigator.serviceWorker.getRegistration('/sw.js');
  if (!reg) {
    reg = await navigator.serviceWorker.register('/sw.js', { updateViaCache: 'none' });
  }
  await navigator.serviceWorker.ready;

  const estado = await api.getPushEstado();
  if (!estado.publicKey) {
    throw new Error('El servidor no devolvió una clave pública VAPID válida.');
  }

  let sub = await reg.pushManager.getSubscription();
  if (!sub) {
    sub = await reg.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: urlBase64ToUint8Array(estado.publicKey),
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
  };
}

export async function unsubscribeCurrentDevicePush(): Promise<{
  status: BrowserPushStatus;
  dispositivosActivos: number;
}> {
  let endpoint: string | undefined;
  if (isWebPushSupported()) {
    const reg = await navigator.serviceWorker.getRegistration('/sw.js');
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
  };
}
