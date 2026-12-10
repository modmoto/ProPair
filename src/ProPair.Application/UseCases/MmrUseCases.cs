using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Players;

namespace ProPair.Application.UseCases;

/// <summary>Takes over the whole ranking, so newly synced players have their MMR at once.</summary>
public sealed class SyncMmr(IMmrSource source, IMmrRepository mmr)
{
    /// <returns>How many players were stored.</returns>
    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        var total = 0;
        foreach (var system in GameSystem.All)
        {
            var accounts = await source.GetAsync(system.Id, ct);
            var players = PlayerMmr.Unambiguous(system.Id, accounts.Select(x => (x.Name, x.Mmr)));
            if (players.Count == 0) continue; // keep what we have
            await mmr.ReplaceAsync(system.Id, players, ct);
            total += players.Count;
        }
        if (total == 0)
            throw new DomainException("The ranking delivered no players – keeping the stored MMR.");
        return total;
    }
}

public sealed class MmrSyncJob(SyncMmr sync)
{
    public Task<int> SyncAsync() => sync.ExecuteAsync();
}

/// <summary>MMR of the opposing players, as far as the ranking knows them.</summary>
public sealed class GetOpponentMmr(IMmrRepository mmr)
{
    public async Task<IReadOnlyDictionary<PlayerId, int>> ExecuteAsync(MatrixView view, CancellationToken ct = default)
    {
        var players = view.Opponent.Roster.Where(p => !p.IsDummy).ToList();
        var known = await mmr.FindAsync(view.Tournament.GameSystemId, players.Select(p => PlayerMmr.KeyOf(p.Name)).ToList(), ct);
        return players.Where(p => known.ContainsKey(PlayerMmr.KeyOf(p.Name)))
            .ToDictionary(p => p.Id, p => known[PlayerMmr.KeyOf(p.Name)]);
    }
}
