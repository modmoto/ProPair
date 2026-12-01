using ProPair.Application.UseCases;

namespace ProPair.Adapters.Mongo.Jobs;

/// <summary>Entry point of the weekly background job (Hangfire calls it in the sync process).</summary>
public sealed class ResetDemoJob(ResetDemo reset)
{
    public Task RunAsync() => reset.ExecuteAsync();
}
