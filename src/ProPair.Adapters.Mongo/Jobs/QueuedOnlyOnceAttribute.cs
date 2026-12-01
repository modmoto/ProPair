using Hangfire.Common;
using Hangfire.States;

namespace ProPair.Adapters.Mongo.Jobs;

/// <summary>
/// A job that runs only when it is requested: queueing it a second time ("Requeue" in the dashboard) deletes it.
/// </summary>
internal sealed class QueuedOnlyOnceAttribute : JobFilterAttribute, IElectStateFilter
{
    public void OnStateElection(ElectStateContext context)
    {
        // a new job has no state yet
        if (context.CandidateState is EnqueuedState && context.CurrentState is not null)
            context.CandidateState = new DeletedState { Reason = "Request it again on /admin." };
    }
}
