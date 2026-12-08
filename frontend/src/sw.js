// Versión inyectada automáticamente en cada compilación por Vite (__PWA_BUILD_VERSION__)
const CACHE_VERSION = '__PWA_BUILD_VERSION__';
const STATIC_CACHE = `omega-static-${CACHE_VERSION}`;

const APP_SHELL_ASSETS = [
  '/',
  '/index.html',
  '/manifest.webmanifest',
  '/icons/icon-192.png',
  '/icons/icon-512.png',
  '/icons/apple-touch-icon.png',
  '/icons/favicon.svg',
];

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches.open(STATIC_CACHE).then((cache) => {
      return cache.addAll(APP_SHELL_ASSETS).catch(() => {
        // Ignorar errores puntuales si algún recurso no está disponible durante la precarga
      });
    })
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys().then((keys) =>
      Promise.all(
        keys
          .filter((key) => key.startsWith('omega-static-') && key !== STATIC_CACHE)
          .map((key) => caches.delete(key))
      )
    ).then(() => self.clients.claim())
  );
});

self.addEventListener('message', (event) => {
  if (event.data && event.data.type === 'SKIP_WAITING') {
    self.skipWaiting();
  }
});

self.addEventListener('fetch', (event) => {
  const { request } = event;
  if (request.method !== 'GET') return;

  const url = new URL(request.url);

  // Solo manejar peticiones del mismo origen
  if (url.origin !== self.location.origin) return;

  // SEGURIDAD: Nunca cachear rutas de API (/api/*), autenticación, saldos, movimientos ni datos privados
  if (url.pathname.startsWith('/api')) {
    return;
  }

  // Navegación HTML: Network-First para detectar siempre nuevas versiones tras un despliegue en Render
  if (request.mode === 'navigate') {
    event.respondWith(
      fetch(request)
        .then((networkResponse) => {
          if (networkResponse && networkResponse.ok) {
            const copy = networkResponse.clone();
            caches.open(STATIC_CACHE).then((cache) => cache.put('/index.html', copy));
          }
          return networkResponse;
        })
        .catch(() => caches.match('/index.html'))
    );
    return;
  }

  // Assets estáticos con hash (/assets/*) e iconos: Cache-First con actualización si falta
  if (url.pathname.startsWith('/assets/') || url.pathname.startsWith('/icons/')) {
    event.respondWith(
      caches.match(request).then((cached) => {
        if (cached) return cached;
        return fetch(request).then((networkResponse) => {
          if (networkResponse && networkResponse.ok) {
            const copy = networkResponse.clone();
            caches.open(STATIC_CACHE).then((cache) => cache.put(request, copy));
          }
          return networkResponse;
        });
      })
    );
  }
});

// Notificaciones Push para recordatorios automáticos y diagnóstico multiplataforma
self.addEventListener('push', (event) => {
  let data = {
    title: 'Recordatorio de Omega',
    body: 'Hola, tienes un recordatorio pendiente en Omega. Ingresa para consultar los detalles.',
    url: '/?tab=deudas',
    tag: 'omega-recordatorio',
    diagnosticId: null,
  };

  if (event.data) {
    try {
      const parsed = event.data.json();
      data = { ...data, ...parsed };
    } catch {
      try {
        data.body = event.data.text() || data.body;
      } catch {
        // Mantener mensaje discreto por defecto
      }
    }
  }

  const targetUrl = data.url || '/?tab=deudas';

  event.waitUntil(
    self.registration
      .showNotification(data.title || 'Recordatorio de Omega', {
        body: data.body,
        icon: '/icons/icon-192.png',
        badge: '/icons/icon-192.png',
        tag: data.tag || 'omega-recordatorio',
        data: { url: targetUrl, diagnosticId: data.diagnosticId || null },
      })
      .then(async () => {
        if (!data.diagnosticId) return;
        const clients = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
        for (const client of clients) {
          client.postMessage({
            type: 'PUSH_DIAGNOSTIC_RECEIVED',
            diagnosticId: data.diagnosticId,
            displayedAt: new Date().toISOString(),
          });
        }
      })
  );
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const notifData = event.notification.data || {};
  const targetUrl = notifData.url || '/?tab=deudas';
  const diagnosticId = notifData.diagnosticId || null;

  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(async (clientList) => {
      for (const client of clientList) {
        if ('focus' in client) {
          try {
            await client.focus();
          } catch {
            // Ignorar si el navegador restringe focus()
          }
          client.postMessage({ type: 'NAVIGATE_URL', url: targetUrl, diagnosticId });
          return;
        }
      }
      if (self.clients.openWindow) {
        return self.clients.openWindow(targetUrl);
      }
    })
  );
});
