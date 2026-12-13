/*
 * Push service worker for Firebase Cloud Messaging (FCM) web push.
 *
 * Registered by the app (PushService) under its own scope, /firebase-cloud-messaging-push-scope,
 * so it never conflicts with the Angular service worker (ngsw-worker.js, scope "/") that caches
 * the app for offline use. The Firebase JS SDK subscribes this registration to push; FCM then
 * delivers each message here as a standard Web Push "push" event.
 *
 * Message shape (built by the API's FcmPushSender):
 *   { notification: { title, body, icon, badge, tag, renotify }, data: { title, body, url, ... } }
 *
 * Plain JavaScript on purpose: nothing is loaded from a CDN, and it works with `ng serve` too.
 */

const DEFAULT_TITLE = 'Client Expiry Reminder';
const DEFAULT_URL = '/dashboard';

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()));

self.addEventListener('push', (event) => {
  const payload = readPayload(event);
  if (!payload) return;

  const notification = payload.notification || {};
  const data = payload.data || {};
  const message = {
    title: notification.title || data.title || DEFAULT_TITLE,
    body: notification.body || data.body || '',
    url: safeUrl(data.url),
    tag: notification.tag || data.tag || undefined,
  };

  event.waitUntil(deliver(message, notification));
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const url = safeUrl(event.notification.data && event.notification.data.url);
  event.waitUntil(openApp(url));
});

function readPayload(event) {
  if (!event.data) return null;
  try {
    return event.data.json();
  } catch {
    return { notification: { body: event.data.text() } };
  }
}

/** App open and focused: show it inside the app. Otherwise: a system notification. */
async function deliver(message, notification) {
  const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
  const focused = windows.find((client) => client.focused && client.visibilityState === 'visible');
  if (focused) {
    focused.postMessage({ type: 'push-received', ...message });
    return;
  }

  await self.registration.showNotification(message.title, {
    body: message.body,
    icon: notification.icon || '/icons/icon-192x192.png',
    badge: notification.badge || '/icons/badge-72x72.png',
    tag: message.tag,
    renotify: Boolean(message.tag && notification.renotify !== false),
    data: { url: message.url },
  });
}

/** Focus an open window of the app and send it to the page; open a new window if there is none. */
async function openApp(url) {
  const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
  const existing = windows.find((client) => new URL(client.url).origin === self.location.origin);
  if (existing) {
    // The page is controlled by the Angular worker, not this one, so it navigates itself.
    existing.postMessage({ type: 'push-open', url });
    return existing.focus();
  }
  return self.clients.openWindow(url);
}

/** Only same-site paths, never another site. */
function safeUrl(value) {
  if (typeof value !== 'string' || !value.startsWith('/') || value.startsWith('//')) return DEFAULT_URL;
  return value;
}
