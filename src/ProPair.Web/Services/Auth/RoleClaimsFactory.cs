using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication.Internal;

namespace ProPair.Web.Services.Auth;

/// <summary>The provider sends one role as a string and several as an array: we want one claim per role.</summary>
public sealed class RoleClaimsFactory(IAccessTokenProviderAccessor accessor)
    : AccountClaimsPrincipalFactory<RemoteUserAccount>(accessor)
{
    public override async ValueTask<ClaimsPrincipal> CreateUserAsync(RemoteUserAccount account,
        RemoteAuthenticationUserOptions options)
    {
        var user = await base.CreateUserAsync(account, options);
        if (user.Identity is ClaimsIdentity { IsAuthenticated: true } identity && options.RoleClaim is { } claim
            && account.AdditionalProperties.TryGetValue(claim, out var value)
            && value is JsonElement { ValueKind: JsonValueKind.Array } roles)
        {
            foreach (var joined in identity.FindAll(claim).ToList()) identity.RemoveClaim(joined);
            identity.AddClaims(roles.EnumerateArray().Select(r => new Claim(claim, r.ToString())));
        }
        return user;
    }
}
