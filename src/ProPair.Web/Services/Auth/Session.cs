using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;

namespace ProPair.Web.Services.Auth;

public enum TokenState { Available, SignedOut, Unreachable }

/// <summary>
/// Whether someone is signed in on this device. The login is optional, so nothing here may break or hold up the app
/// when the identity provider cannot be reached (tournament venues often have no network).
/// </summary>
public sealed class Session(AuthenticationStateProvider state, IAccessTokenProvider tokens, Preferences store, WhoAmI me,
    IJSRuntime js, IOptionsSnapshot<RemoteAuthenticationOptions<OidcProviderOptions>> options)
{
    private const string Flag = "signedIn";

    /// <summary>The device no longer counts as signed in.</summary>
    public event Action? SignedOut;

    /// <summary>The signed-in user; null when anonymous or when we cannot tell.</summary>
    public async Task<ClaimsPrincipal?> UserAsync()
    {
        try
        {
#pragma warning disable BL0013 // asked anew on every use, nothing is kept – no need to watch for changes
            var user = (await state.GetAuthenticationStateAsync()).User;
#pragma warning restore BL0013
            if (user.Identity?.IsAuthenticated != true) return null;
            await RememberAsync();
            return user;
        }
        catch (Exception e) when (e is JSException or HttpRequestException or InvalidOperationException) { return null; }
    }

    /// <summary>Someone signed in here and has not signed out since.</summary>
    public Task<bool> WasSignedInAsync() => store.GetAsync(Flag);

    public Task RememberAsync() => store.SetAsync(Flag, true);

    /// <summary>Signed out: what the device remembers about who the user is goes with them.</summary>
    public async Task ForgetAsync()
    {
        await me.ForgetAllAsync();
        await store.SetAsync(Flag, false);
        SignedOut?.Invoke();
    }

    public async Task<(TokenState State, string? Token)> TokenAsync(TimeSpan patience)
    {
        try
        {
            if (!await js.InvokeAsync<bool>("proPair.online")) return (TokenState.Unreachable, null);
            var request = tokens.RequestAccessToken().AsTask();
            if (await Task.WhenAny(request, Task.Delay(patience)) != request) return (TokenState.Unreachable, null);
            var result = await request;
            if (result.TryGetToken(out var token)) return (TokenState.Available, token.Value);
            if (result.Status != AccessTokenResultStatus.RequiresRedirect) return (TokenState.Unreachable, null);
            // The library says the same when anything goes wrong. A refresh token that is still there may work
            // next time (auth.js drops it once the provider rejects it).
            if (await js.InvokeAsync<bool>("proPair.signInKept")) return (TokenState.Unreachable, null);
            // without one: only forget the sign-in if the provider answers
            if (!await js.InvokeAsync<bool>("proPair.reachable", options.Value.ProviderOptions.Authority))
                return (TokenState.Unreachable, null);
            await ForgetAsync(); // the session at the identity provider is over
            return (TokenState.SignedOut, null);
        }
        catch (Exception e) when (e is JSException or HttpRequestException or InvalidOperationException)
        {
            return (TokenState.Unreachable, null);
        }
    }
}
