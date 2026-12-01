using Hangfire;
using ProPair.Application.UseCases;

namespace ProPair.Adapters.Mongo.Jobs;

/// <summary>Entry point of the background job (Hangfire calls it in the sync process).</summary>
public sealed class ResetDatabaseJob(ResetDatabase reset)
{
    // never again on its own: a retry hours later would throw away what was entered in between
    [AutomaticRetry(Attempts = 0)]
    // nor by hand from the dashboard, which would skip the warning of /admin
    [QueuedOnlyOnce]
    public Task RunAsync() => reset.ExecuteAsync();
}
