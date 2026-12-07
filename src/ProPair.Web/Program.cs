using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using ProPair.Contracts;
using ProPair.Web;
using ProPair.Web.Services;
using ProPair.Web.Services.Auth;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient(new BearerWhenSignedIn(sp) { InnerHandler = new HttpClientHandler() })
    { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<ProPairApi>();
builder.Services.AddScoped<Session>();
builder.Services.AddScoped<WhoAmI>();
builder.Services.AddScoped<Preferences>();
builder.Services.AddScoped<Overviews>();
builder.Services.AddScoped<KnownPreparations>();
builder.Services.AddScoped<TeamSwitch>();
builder.Services.AddScoped<ListRulesStore>();
builder.Services.AddScoped<MeleeSpreadStore>();
builder.Services.AddScoped<RuleFlyoutState>();

// the settings come from the server (loaded below); the library reads them on first use
AuthConfigDto? auth = null;
builder.Services.AddOidcAuthentication(options =>
    {
        options.ProviderOptions.Authority = auth!.Authority;
        options.ProviderOptions.ClientId = auth.ClientId;
        options.ProviderOptions.ResponseType = "code"; // with PKCE
        options.ProviderOptions.DefaultScopes.Clear();
        foreach (var scope in auth.Scopes) options.ProviderOptions.DefaultScopes.Add(scope);
        options.UserOptions.NameClaim = "given_name"; // "name" holds the e-mail address at our provider
        options.UserOptions.RoleClaim = "role";
    })
    .AddAccountClaimsPrincipalFactory<RoleClaimsFactory>();

var host = builder.Build();
auth = await AuthConfig.LoadAsync(builder.HostEnvironment.BaseAddress, host.Services.GetRequiredService<Preferences>());
// the language the user chose on this device; without a choice the browser's language (set by the runtime)
Loc.Use(await host.Services.GetRequiredService<Preferences>().GetStringAsync("language"));
await host.RunAsync();
