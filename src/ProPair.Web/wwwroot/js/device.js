// Small browser helpers Blazor cannot do on its own.
window.proPair = window.proPair || {};

window.proPair.online = () => navigator.onLine;

window.proPair.forgetKeys = prefix => Object.keys(localStorage)
    .filter(key => key.startsWith(prefix))
    .forEach(key => localStorage.removeItem(key));

// whether a server answers at all (the content is not read)
window.proPair.reachable = async url => {
    try {
        await fetch(`${url}/.well-known/openid-configuration`, { mode: 'no-cors', cache: 'no-store', signal: AbortSignal.timeout(3000) });
        return true;
    } catch {
        return false;
    }
};

// saves a file the app fetched itself (a download link cannot carry the sign-in)
window.proPair.download = async (name, content, type) => {
    const url = URL.createObjectURL(new Blob([await content.arrayBuffer()], { type: type || 'application/pdf' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 60000);
};

window.proPair.box = element => {
    const r = element.getBoundingClientRect();
    return [r.left, r.top, r.width, r.height];
};

// the share sheet of the phone, where there is one
window.proPair.canShare = () => typeof navigator.share === 'function';
window.proPair.share = (title, url) => navigator.share({ title, url });

// the rules of army lists, kept for offline use (Cache API: much roomier than localStorage; needs https or localhost)
window.proPair.rules = {
    get: async key => {
        if (!('caches' in window)) return null;
        const hit = await (await caches.open('propair-rules')).match(`/_rules/${key}`);
        return hit ? hit.text() : null;
    },
    set: async (key, text) => {
        if ('caches' in window) await (await caches.open('propair-rules')).put(`/_rules/${key}`, new Response(text));
    },
};
