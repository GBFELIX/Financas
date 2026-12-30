const CACHE_NAME = 'finance-pwa-v1';
const STATIC_ASSETS = [
    '/css/site.css',
    '/css/dark.css',
    '/css/mobile.css',
    '/css/carteira-modais.css',
    '/js/site.js',
    '/lib/bootstrap/dist/css/bootstrap.min.css',
    '/lib/bootstrap/dist/js/bootstrap.bundle.min.js',
    '/lib/jquery/dist/jquery.min.js',
    '/icons/icon-192.png',
    '/icons/icon-512.png',
    '/manifest.json'
];

self.addEventListener('install', event => {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then(cache => cache.addAll(STATIC_ASSETS))
            .catch(() => Promise.resolve())
            .then(() => self.skipWaiting())
    );
});

self.addEventListener('activate', event => {
    event.waitUntil(
        caches.keys().then(keys =>
            Promise.all(keys.filter(k => k !== CACHE_NAME).map(k => caches.delete(k)))
        ).then(() => self.clients.claim())
    );
});

self.addEventListener('fetch', event => {
    const req = event.request;
    if (req.method !== 'GET') return;

    const url = new URL(req.url);
    if (url.origin !== self.location.origin) return;

    const isStaticAsset =
        url.pathname.startsWith('/css/') ||
        url.pathname.startsWith('/js/') ||
        url.pathname.startsWith('/lib/') ||
        url.pathname.startsWith('/icons/') ||
        url.pathname === '/manifest.json';

    if (isStaticAsset) {
        // Stale-while-revalidate para assets estáticos
        event.respondWith(
            caches.match(req).then(cached => {
                const fetchPromise = fetch(req).then(resp => {
                    if (resp && resp.status === 200) {
                        const clone = resp.clone();
                        caches.open(CACHE_NAME).then(c => c.put(req, clone));
                    }
                    return resp;
                }).catch(() => cached);
                return cached || fetchPromise;
            })
        );
        return;
    }

    // Network-first para páginas dinâmicas (sempre traz dados atualizados do banco)
    if (req.mode === 'navigate') {
        event.respondWith(
            fetch(req).catch(() =>
                new Response(
                    `<!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Sem conexão — FINANCE</title><style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0b1120;color:#e2e8f0;font-family:system-ui,sans-serif;text-align:center;padding:24px}.card{background:#131c31;border:1px solid #2c3b59;border-radius:16px;padding:32px;max-width:380px}button{margin-top:16px;background:#2563eb;color:#fff;border:0;border-radius:999px;padding:10px 24px;font-weight:700;cursor:pointer}</style></head><body><div class="card"><h2>Sem conexão</h2><p style="color:#94a3b8">Não foi possível conectar ao servidor agora. Verifique sua internet e tente novamente.</p><button onclick="location.reload()">Tentar novamente</button></div></body></html>`,
                    { headers: { 'Content-Type': 'text/html; charset=utf-8' } }
                )
            )
        );
    }
});
