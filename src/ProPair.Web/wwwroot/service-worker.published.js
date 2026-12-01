// Offline support for ProPair (from the Blazor PWA template). Caches the app files only:
// API calls always go to the network; without network the app uses what LocalPairing stored on the device.
// A new version is installed into its own cache and then waits until the page asks it to take over
// (js/update.js), so one page never mixes files of two versions.
// See https://aka.ms/blazor-offline-considerations

self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall(event)));
self.addEventListener('activate', event => event.waitUntil(onActivate(event)));
// Only app files go through the worker, everything else goes straight to the network: while the worker answers
// a request, the browser does not let a new version take over – one slow API call would make "Reload" do nothing.
self.addEventListener('fetch', event => {
    if (isAppRequest(event.request)) event.respondWith(onFetch(event));
});
self.addEventListener('message', event => {
    if (event.data === 'skipWaiting') self.skipWaiting();
});

const cacheNamePrefix = 'offline-cache-';
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [ /\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff$/, /\.png$/, /\.jpe?g$/, /\.gif$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/ ];
const offlineAssetsExclude = [ /^service-worker\.js$/ ];

// Replace with your base path if you are hosting on a subfolder. Ensure there is a trailing '/'.
const base = "/";
const baseUrl = new URL(base, self.origin);
const manifestUrlList = self.assetsManifest.assets.map(asset => new URL(asset.url, baseUrl).href);

async function onInstall(event) {
    console.info('Service worker: Install');

    // Fetch and cache all matching items from the assets manifest
    const assetsRequests = self.assetsManifest.assets
        .filter(asset => offlineAssetsInclude.some(pattern => pattern.test(asset.url)))
        .filter(asset => !offlineAssetsExclude.some(pattern => pattern.test(asset.url)))
        .map(asset => new Request(asset.url, { integrity: asset.hash, cache: 'no-cache' }));
    await caches.open(cacheName).then(cache => cache.addAll(assetsRequests));
}

async function onActivate(event) {
    console.info('Service worker: Activate');

    // Delete unused caches
    const cacheKeys = await caches.keys();
    await Promise.all(cacheKeys
        .filter(key => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map(key => caches.delete(key)));
}

// server-rendered pages (Hangfire dashboard), the API and file downloads (PDF export) must reach the server
function isAppRequest(request) {
    const url = new URL(request.url);
    return request.method === 'GET'
        && url.origin === self.origin
        && !url.pathname.startsWith('/hangfire')
        && !url.pathname.startsWith('/api/');
}

async function onFetch(event) {
    // For all navigation requests, try to serve index.html from cache,
    // unless that request is for an offline resource.
    const shouldServeIndexHtml = event.request.mode === 'navigate'
        && !manifestUrlList.some(url => url === event.request.url);

    const request = shouldServeIndexHtml ? 'index.html' : event.request;
    const cache = await caches.open(cacheName);
    let cachedResponse = await cache.match(request);

    if (cachedResponse && cachedResponse.redirected) {
        const clonedResponse = cachedResponse.clone();
        cachedResponse = new Response(clonedResponse.body, {
            headers: clonedResponse.headers,
            status: clonedResponse.status,
            statusText: clonedResponse.statusText
        });
    }

    return cachedResponse || fetch(event.request);
}
