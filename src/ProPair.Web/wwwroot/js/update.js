// Switches to a new app version after a deployment. The service worker downloads it in the background, but
// would only activate it once every tab was closed – until then the old UI talks to the new API.
// - ready before the first tap (e.g. waiting at app start): activate it and reload right away
// - ready while the app is in use: show the banner; the user reloads there, or the next page change does it
// - page loaded without the old worker (forced reload): activate it, this page is already up to date
(() => {
    // not in the hidden iframe of a silent sign-in: only the visible page decides about updates
    if (!('serviceWorker' in navigator) || window !== window.top) return;

    const checkEveryMillis = 5 * 60 * 1000;
    const settleMillis = 500;      // a save caused by leaving a page starts a moment after the page change
    const patienceMillis = 5000;   // still saving after this: try again at the next page change
    const banner = document.getElementById('update-ui');
    let registration;
    let used = false;       // the user has tapped or typed on this page
    let requested = false;  // this page asked for the switch
    let ready = false;      // a new version is there, this page still runs the old one

    for (const type of ['pointerdown', 'keydown'])
        addEventListener(type, () => used = true, { once: true, capture: true });

    const showBanner = () => {
        ready = true;
        banner.classList.add('show');
    };
    const signingIn = () => location.pathname.startsWith('/authentication/');
    // never reload under the user's hands, nor while a sign-in is being completed
    const mayReload = () => !used && !signingIn();

    const activate = () => {
        requested = true;
        if (registration?.waiting) registration.waiting.postMessage('skipWaiting');
        else location.reload(); // another tab activated it already
    };
    banner.querySelector('button').addEventListener('click', activate);

    // requests that change something (ratings, notes, token refresh …): a reload would cut them off
    let writing = 0;
    const send = window.fetch;
    window.fetch = (input, init) => {
        const response = send.call(window, input, init);
        if ((init?.method ?? input?.method ?? 'GET').toUpperCase() === 'GET') return response;
        writing++;
        return response.finally(() => writing--);
    };

    // a page change inside the app is the other safe moment: nothing on the screen is worth keeping
    const pageNow = () => location.pathname.replace(/\/pairing\/lists$/, '/pairing'); // board and lists are one page
    let page = pageNow();
    let timer;
    const switchWhenSaved = deadline => {
        if (signingIn()) return;
        if (writing === 0) activate();
        else if (Date.now() < deadline) timer = setTimeout(switchWhenSaved, settleMillis, deadline);
    };
    const pageChanged = () => {
        if (pageNow() === page) return;
        page = pageNow();
        clearTimeout(timer);
        if (ready) timer = setTimeout(switchWhenSaved, settleMillis, Date.now() + patienceMillis);
    };
    // links and navigation in code push an entry; redirects only replace one and do not count
    const push = history.pushState;
    history.pushState = (...args) => {
        push.apply(history, args);
        pageChanged();
    };
    addEventListener('popstate', pageChanged); // back and forward

    const offer = () => {
        if (!navigator.serviceWorker.controller) {
            // This page came from the network: the first visit (no old version, nothing to do) or a forced reload.
            // After the latter the old worker must not keep serving other tabs and the next visit.
            if (registration.active) registration.waiting?.postMessage('skipWaiting');
            return;
        }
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
