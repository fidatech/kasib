/*
 * The offline helper of Kasib (installed app and browser).
 * Pages are always fetched fresh from the server (they hold live accounts and are private); when there is no
 * internet the page "No internet" is shown instead. The look of the system (styles, scripts, fonts, icons,
 * pictures) is kept on the device so the system opens fast, and is refreshed in the background.
 */
const CACHE = 'kasib-v1';
const OFFLINE = '/offline.html';
const STATIC = /^\/(css|js|fonts|img|vendor)\/|^\/icons\.svg$|^\/favicon/;

self.addEventListener('install', (event) => {
    event.waitUntil(caches.open(CACHE).then((c) => c.addAll([OFFLINE, '/img/kasib-icon-192.png'])).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
    event.waitUntil(caches.keys().then((keys) => Promise.all(keys.filter((k) => k !== CACHE).map((k) => caches.delete(k)))).then(() => self.clients.claim()));
});

self.addEventListener('fetch', (event) => {
    const req = event.request;
    if (req.method !== 'GET') return;
    const url = new URL(req.url);
    if (url.origin !== self.location.origin) return;

    if (req.mode === 'navigate') {
        event.respondWith(fetch(req).catch(() => caches.match(OFFLINE)));
        return;
    }
    if (STATIC.test(url.pathname)) {
        event.respondWith(caches.open(CACHE).then(async (c) => {
            const hit = await c.match(req);
            const fresh = fetch(req).then((res) => { if (res.ok) c.put(req, res.clone()); return res; }).catch(() => hit);
            return hit || fresh;
        }));
    }
});
