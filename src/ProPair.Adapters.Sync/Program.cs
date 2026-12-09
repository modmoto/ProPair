using Hangfire;
using ProPair.Adapters.Mongo;
using ProPair.Adapters.Mongo.Jobs;
using ProPair.Adapters.NewRecruit;
using ProPair.Adapters.NewRecruit.Api;
using ProPair.Adapters.Sync;
using ProPair.Application;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;

// Separate process: pulls New Recruit into our database with Hangfire. The API only enqueues.
// "explore" / "explore-call" talk to the New Recruit API directly and dump raw JSON (for checking the format).
if (args is ["explore-call", var callDir, var path, var body])
{
    var config = new ConfigurationBuilder().AddUserSecrets("propair").AddEnvironmentVariables().Build();
    await Explore.CallOnceAsync(config, callDir, path, body);
    return;
}

if (args is ["explore", var outDir, ..])
{
    var config = new ConfigurationBuilder().AddUserSecrets("propair").AddEnvironmentVariables().Build();
    await Explore.RunAsync(config, outDir);
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets("propair");

var mongo = builder.Configuration.GetSection("Mongo").Get<MongoOptions>() ?? new MongoOptions();
builder.Services
    .AddApplication()
    .AddNewRecruit(builder.Configuration.GetSection("NewRecruit").Get<NewRecruitOptions>() ?? new NewRecruitOptions())
    .AddRulesSync()
    .AddRulesSource(builder.Configuration.GetSection("Rules").Get<RulesOptions>() ?? new RulesOptions())
    .AddMongo(mongo)
    .AddMongoSyncQueue(mongo); // job storage shared with the API

builder.Services.AddHangfire((sp, c) => c.UseStorage(sp.GetRequiredService<JobStorage>()));
// one worker: New Recruit requests stay sequential
builder.Services.AddHangfireServer(o => o.WorkerCount = 1);

var app = builder.Build();
await app.Services.EnsureMongoIndexesAsync();

// daily: everything from today until 12 months ahead (04:00 UTC)
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<TournamentSyncJob>("sync-upcoming", j => j.SyncUpcomingAsync(), Cron.Daily(4));
// the army rules at the same time, downloaded only when they changed
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<RulesSyncJob>("sync-rules", j => j.SyncAsync(), Cron.Daily(4));
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<RulesSyncJob>("sync-rule-names", j => j.SyncForeignNamesAsync(), Cron.Daily(4));
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<MmrSyncJob>("sync-mmr", j => j.SyncAsync(), Cron.Daily(4));
// results of tournaments that just ended (for the prediction accuracy)
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<GameResultSyncJob>("sync-results", j => j.SyncRecentAsync(), Cron.Daily(5));
// the demo tournament goes back to the start in the night from Sunday to Monday, 04:00 German time
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<ResetDemoJob>("reset-demo", j => j.RunAsync(), Cron.Weekly(DayOfWeek.Monday, 4),
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin") });
// the database reset starts on /admin only, behind its warning; earlier versions also listed it here
app.Services.GetRequiredService<IRecurringJobManager>().RemoveIfExists("reset-database");

// and once right after a deployment, so a new or wiped database has data at once
// (not while developing: New Recruit logs every call)
if (!app.Environment.IsDevelopment())
    app.Services.GetRequiredService<ISyncQueue>().RequestFullSync();

// Dashboard: local requests only (Hangfire default) – an admin UI with login comes later.
app.MapHangfireDashboard("/hangfire");

app.MapGet("/", () => Results.Text("""
    ProPair Sync
    POST /sync/upcoming                        – sync now (today … +12 months)
    POST /sync/tournaments/{newRecruitId}      – one tournament
    POST /sync/backfill?from=yyyy-MM-dd&to=…   – also finished tournaments (testing)
    POST /sync/rules                           – army rules and French names
    POST /sync/mmr                             – tournament MMR of all players
    POST /sync/results                         – results of recently ended tournaments
    POST /sync/results/{newRecruitId}          – results of one tournament
    GET  /hangfire                             – jobs
    """));

app.MapPost("/sync/upcoming", (IBackgroundJobClient jobs) =>
    Results.Accepted(value: jobs.Enqueue<TournamentSyncJob>(j => j.SyncUpcomingAsync())));

app.MapPost("/sync/rules", (IBackgroundJobClient jobs) => Results.Accepted(value: new[]
{
    jobs.Enqueue<RulesSyncJob>(j => j.SyncAsync()),
    jobs.Enqueue<RulesSyncJob>(j => j.SyncForeignNamesAsync()),
}));

app.MapPost("/sync/mmr", (IBackgroundJobClient jobs) =>
    Results.Accepted(value: jobs.Enqueue<MmrSyncJob>(j => j.SyncAsync())));

app.MapPost("/sync/results", (IBackgroundJobClient jobs) =>
    Results.Accepted(value: jobs.Enqueue<GameResultSyncJob>(j => j.SyncRecentAsync())));

app.MapPost("/sync/results/{externalId}", (string externalId, IBackgroundJobClient jobs) =>
    Results.Accepted(value: jobs.Enqueue<GameResultSyncJob>(j => j.SyncOneAsync(externalId))));

app.MapPost("/sync/tournaments/{externalId}", (string externalId, IBackgroundJobClient jobs) =>
    Results.Accepted(value: jobs.Enqueue<TournamentSyncJob>(j => j.SyncOneAsync(externalId))));

app.MapPost("/sync/backfill", (DateOnly from, DateOnly to, IBackgroundJobClient jobs) =>
    Results.Accepted(value: jobs.Enqueue<TournamentSyncJob>(j =>
        j.BackfillAsync(from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd")))));

app.Run();
