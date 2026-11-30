// Switches to a new app version after a deployment. The service worker downloads it in the background, but
// would only activate it once every tab was closed – until then the old UI talks to the new API.
// - ready before the first tap (e.g. waiting at app start): activate it and reload right away
// - ready while the app is in use: show the banner, the user decides when to reload
(() => {
    // not in the hidden iframe of a silent sign-in: only the visible page decides about updates
    if (!('serviceWorker' in navigator) || window !== window.top) return;

    const checkEveryMillis = 5 * 60 * 1000;
    const banner = document.getElementById('update-ui');
    let registration;
    let used = false;       // the user has tapped or typed on this page
    let requested = false;  // this page asked for the switch

    for (const type of ['pointerdown', 'keydown'])
        addEventListener(type, () => used = true, { once: true, capture: true });

    const showBanner = () => banner.classList.add('show');
    // never reload under the user's hands, nor while a sign-in is being completed
    const mayReload = () => !used && !location.pathname.startsWith('/authentication/');

    const activate = () => {
        requested = true;
        if (registration.waiting) registration.waiting.postMessage('skipWaiting');
        else location.reload(); // another tab activated it already
    };
    banner.querySelector('button').addEventListener('click', activate);

    // without a controller there is no old version to replace (first visit)
    const offer = () => {
        if (!navigator.serviceWorker.controller) return;
        if (mayReload()) activate();
        else showBanner();
    };

    const watch = worker => worker?.addEventListener('statechange', () => {
        if (worker.state === 'installed') offer();
    });

    // the new version took over, asked for by this tab or by another one
    navigator.serviceWorker.addEventListener('controllerchange', () => {
        if (requested || mayReload()) location.reload();
        else showBanner();
    });

    navigator.serviceWorker.register('service-worker.js', { updateViaCache: 'none' }).then(result => {
        registration = result;
        registration.addEventListener('updatefound', () => watch(registration.installing));
        watch(registration.installing);
        if (registration.waiting) offer();

        // the browser only checks on page loads, an installed app can stay open for days
        const check = () => registration.update().catch(() => { /* offline: keep the current version */ });
        setInterval(check, checkEveryMillis);
        document.addEventListener('visibilitychange', () => {
            if (document.visibilityState === 'visible') check();
        });
    });
})();
