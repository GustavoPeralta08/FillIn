// FillIn service worker: shows push notifications and opens the app where they point.
// Plain JS on purpose (no build step); served from the site root so it controls the whole app.

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()));

self.addEventListener('push', (event) => {
  let data = {};
  try {
    data = event.data ? event.data.json() : {};
  } catch {
    data = { body: event.data ? event.data.text() : '' };
  }

  const show = self.registration.showNotification(data.title || 'FillIn', {
    body: data.body || '',
    tag: data.id || undefined, // the same notification never shows twice
    icon: '/favicon.ico',
    badge: '/favicon.ico',
    lang: 'es-AR',
    data: { url: safePath(data.url) },
  });

  // Open tabs refresh their bell and lists.
  const tell = self.clients
    .matchAll({ type: 'window', includeUncontrolled: true })
    .then((windows) => windows.forEach((w) => w.postMessage({ type: 'fillin:notification', kind: data.kind })));

  event.waitUntil(Promise.all([show, tell]));
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const url = new URL(safePath(event.notification.data && event.notification.data.url), self.location.origin).href;

  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((windows) => {
      const open = windows.find((w) => new URL(w.url).origin === self.location.origin);
      if (open) {
        return open.navigate(url).then((w) => (w || open).focus());
      }
      return self.clients.openWindow(url);
    }),
  );
});

/** Only paths inside the app ("/partidos/…"); anything else opens the home screen. */
function safePath(url) {
  return typeof url === 'string' && url.startsWith('/') && !url.startsWith('//') ? url : '/';
}
