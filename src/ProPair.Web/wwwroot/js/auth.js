// Stay signed in. The login library of Blazor keeps the tokens only as long as the tab lives and cannot be told
// otherwise from .NET, so its settings are completed here.
(() => {
    const prefix = 'propair.oidc.';
    const patience = 8000;

    // the user with the refresh token survives closing the app
    const store = {
        get: async key => localStorage.getItem(prefix + key),
        set: async (key, value) => localStorage.setItem(prefix + key, value),
        remove: async key => localStorage.removeItem(prefix + key)
    };

    const keepSignedIn = manager => {
        const renew = manager.signinSilent.bind(manager);

        const renewOrDrop = async args => {
            const user = await manager.getUser();
            try {
                return await renew(args);
            } catch (e) {
                // the provider says the sign-in is over (anything else may work next time)
                if (user?.refresh_token && e.message === 'invalid_grant') await manager.removeUser();
                throw e;
            }
        };

        // nobody waits for a dead network; an answer that still arrives is stored
        manager.signinSilent = args => {
            let timer;
            const timeout = new Promise((_, reject) => timer = setTimeout(() => reject(new Error('timeout')), patience));
            return Promise.race([renewOrDrop(args), timeout]).finally(() => clearTimeout(timer));
        };
        return manager;
    };

    const create = AuthenticationService.createUserManagerCore;
    AuthenticationService.createUserManagerCore = settings => keepSignedIn(create.call(AuthenticationService, {
        ...settings,
        userStore: store,
        // watches the provider's cookie in a hidden frame and would drop the sign-in with it; the refresh token counts
        monitorSession: false,
        revokeAccessTokenOnSignout: true // takes the refresh token along
    }));

    window.proPair.signInKept = () => Object.keys(localStorage)
        .filter(key => key.startsWith(prefix + 'user:'))
        .some(key => localStorage.getItem(key).includes('"refresh_token"'));
})();
