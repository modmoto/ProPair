using System.Net.Http.Headers;

namespace ProPair.Web.Services.Auth;

/// <summary>Adds the access token to API calls of a signed-in user; anonymous calls go out untouched and at once.</summary>
public sealed class BearerWhenSignedIn(IServiceProvider services) : DelegatingHandler
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var session = services.GetRequiredService<Session>();
        if (await session.WasSignedInAsync())
        {
            var (state, token) = await session.TokenAsync(Patience);
            if (state == TokenState.Available)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            // Without the token a member's call would look like a stranger's: better "no network" than "no access".
            // A call that brings a link token works as a guest's, which is not enough for pairing.
            else if (state == TokenState.Unreachable && NeedsSignIn(request.RequestUri))
                throw new HttpRequestException("The sign-in service cannot be reached.");
        }
        return await base.SendAsync(request, ct);
    }

    private static bool NeedsSignIn(Uri? uri) =>
        uri is not null && (uri.AbsolutePath.Contains("/api/me")
                            || uri.AbsolutePath.EndsWith("/accept")
                            || uri.AbsolutePath.Contains("/api/preparations/")
                            && (!uri.Query.StartsWith("?k=") || uri.AbsolutePath.Contains("/pairing")));
}
