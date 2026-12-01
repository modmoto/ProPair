using System.Collections.Concurrent;
using ProPair.Domain.Common;

namespace ProPair.Application.UseCases;

/// <summary>
/// One change at a time to the teams a user is in. "One team per tournament" spans several preparations, so checking
/// it and saving must not be overtaken by another call for the same user. Held in memory: the app runs as one instance.
/// </summary>
internal static class MembershipGate
{
    private static readonly ConcurrentDictionary<UserId, SemaphoreSlim> Gates = new();

    public static async Task<T> RunAsync<T>(UserId user, Func<Task<T>> change, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(user, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { return await change(); }
        finally { gate.Release(); }
    }
}
