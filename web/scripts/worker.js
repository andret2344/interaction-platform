// cacheName and assets are generated at build time.
self.addEventListener('install', event => {
  event.waitUntil(caches.open(cacheName).then(cache => cache.addAll(assets.map(path =>
    new Request(path, { credentials: 'omit', cache: 'reload', redirect: 'error' })))))
})

self.addEventListener('activate', event => {
  event.waitUntil((async () => {
    for (const key of await caches.keys()) {
      if (key.startsWith('ip-shell-') && key !== cacheName) await caches.delete(key)
    }
    await self.clients.claim()
  })())
})

self.addEventListener('fetch', event => {
  const request = event.request
  const url = new URL(request.url)
  if (request.method !== 'GET' || url.origin !== self.location.origin ||
      url.pathname.startsWith('/api') || url.pathname === '/ws' || request.headers.has('authorization')) return
  // A direct visit to the notices should serve the plain text document offline.
  const page = request.mode === 'navigate' && url.pathname !== '/third-party-notices.txt'
  if (!page && (url.search || !assets.includes(url.pathname))) return
  event.respondWith((async () => {
    if (page) {
      try { return await fetch(request) } catch { /* An offline shell never authenticates the visitor. */ }
    }
    const cached = await caches.match(page ? '/index.html' : url.pathname, { cacheName })
    return cached || fetch(request)
  })())
})
