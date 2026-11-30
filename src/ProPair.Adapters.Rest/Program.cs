using Hangfire;
using Hangfire.Dashboard;
using ProPair.Adapters.Mongo;
using ProPair.Adapters.NewRecruit;
using ProPair.Adapters.Pdf;
using ProPair.Adapters.Rest;
using ProPair.Application;
using ProPair.Application.UseCases;

var builder = WebApplication.CreateBuilder(args);

var mongo = builder.Configuration.GetSection("Mongo").Get<MongoOptions>() ?? new MongoOptions();
builder.Services
    .AddApplication()
    .AddDemoTournaments() // real New Recruit data comes from the sync process (ProPair.Adapters.Sync)
    .AddPdfExport()
    .AddMongo(mongo)
    .AddMongoSyncQueue(mongo);
// the rules of army lists are large and repetitive text; static files bring their own compression
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);
// dashboard only – jobs run in the sync process (no AddHangfireServer here)
builder.Services.AddHangfire((sp, c) => c.UseStorage(sp.GetRequiredService<JobStorage>()));
builder.Services.AddProPairAuth(builder.Configuration.GetSection("Auth").Get<AuthOptions>() ?? new AuthOptions(),
    builder.Environment.IsDevelopment());

var app = builder.Build();

await app.Services.EnsureMongoIndexesAsync();

app.UseWhen(c => c.Request.Path.StartsWithSegments("/api/rules"), rules => rules.UseResponseCompression());
app.UseDomainErrors();
app.UseAuthentication();
app.UseAuthorization();
// serves the Blazor WASM assets and index.html for all page routes (StaticWebAssetSpaFallbackEnabled
// in ProPair.Web) – no MapFallbackToFile on top: two fallbacks are ambiguous (500)
app.MapStaticAssets();
app.MapProPairApi(app.Environment.IsDevelopment());
app.MapHangfireDashboard("/hangfire", new DashboardOptions { Authorization = [new CheckedByEndpoint()] })
    .RequireAuthorization(Auth.Dashboard);

app.Run();

/// <summary>Hangfire would only let local requests in; the endpoint policy decides instead.</summary>
internal sealed class CheckedByEndpoint : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context) => true;
}
