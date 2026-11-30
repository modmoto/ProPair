using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using ProPair.Application.UseCases;
using ProPair.Domain.Users;

namespace ProPair.Adapters.Rest;

/// <summary>Settings of the identity provider; no secret: the app is a public client with PKCE.</summary>
public sealed class AuthOptions
{
    public string Authority { get; set; } = "";
    public string ClientId { get; set; } = "pro-pair";

    /// <summary>The "aud" our access tokens carry.</summary>
    public string Audience { get; set; } = "pro-pair-api";
}

public static class Auth
{
    /// <summary>Policy: requires the admin role in the access token (API calls).</summary>
    public const string Admin = "admin";

    /// <summary>
    /// Requires the admin role in the dashboard cookie: a page like /hangfire is opened by the browser itself,
    /// which sends no access token. The cookie is only given to a signed-in admin.
    /// </summary>
    public const string Dashboard = "dashboard";

    private const string NameClaim = "given_name"; // "name" holds the e-mail address at our provider
    private const string RoleClaim = "role";
    /// <summary>The role the identity provider gives ProPair admins (claim "role"); the app checks the same one.</summary>
    private const string AdminRole = "admin-pro-pair";

    public static IServiceCollection AddProPairAuth(this IServiceCollection services, AuthOptions options,
        bool development)
    {
        services.AddSingleton(options);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.Authority = options.Authority;
                jwt.Audience = options.Audience;
                jwt.MapInboundClaims = false;
                // a local stand-in for the identity provider while developing runs without https
                jwt.RequireHttpsMetadata = !(development && options.Authority.StartsWith("http://localhost"));
                jwt.TokenValidationParameters.ValidTypes = ["at+jwt"];
                jwt.TokenValidationParameters.NameClaimType = NameClaim;
                jwt.TokenValidationParameters.RoleClaimType = RoleClaim;
            })
            .AddCookie(Dashboard, cookie =>
            {
                cookie.Cookie.Name = "propair.dashboard";
                cookie.Cookie.Path = "/hangfire";
                cookie.Cookie.SameSite = SameSiteMode.Strict;
                cookie.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                cookie.ExpireTimeSpan = TimeSpan.FromHours(1);
                // not signed in (or no admin): the admin page of the app explains and signs in
                cookie.Events.OnRedirectToLogin = c => ToAdminPage(c);
                cookie.Events.OnRedirectToAccessDenied = c => ToAdminPage(c);
            });
        services.AddAuthorizationBuilder()
            .AddPolicy(Admin, p => p.RequireRole(AdminRole))
            .AddPolicy(Dashboard, p => p.AddAuthenticationSchemes(Dashboard).RequireRole(AdminRole));
        return services;

        static Task ToAdminPage(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> c)
        {
            c.Response.Redirect("/admin");
            return Task.CompletedTask;
        }
    }

    /// <summary>The admin's identity as the dashboard cookie carries it.</summary>
    public static ClaimsPrincipal ForDashboard(ClaimsPrincipal admin) =>
        new(new ClaimsIdentity(admin.Claims.Where(c => c.Type is "sub" or NameClaim or RoleClaim), Dashboard,
            NameClaim, RoleClaim));
}

/// <summary>Endpoint parameter: the signed-in user of the request, or nobody (no or invalid access token).</summary>
internal sealed record Caller(User? User)
{
    public static async ValueTask<Caller> BindAsync(HttpContext context)
    {
        var subject = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirstValue("sub") : null;
        if (subject is null) return new Caller((User?)null);
        var signIn = context.RequestServices.GetRequiredService<SignInUser>();
        return new Caller(await signIn.ExecuteAsync(subject, context.User.FindFirstValue("given_name"),
            context.RequestAborted));
    }

    /// <summary>For endpoints that require a sign-in.</summary>
    public User Required => User ?? throw new Application.ForbiddenException("Sign in first.");
}
