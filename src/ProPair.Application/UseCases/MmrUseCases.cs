using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Players;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>Takes over the whole ranking, so newly synced players have their MMR at once.</summary>
public sealed class SyncMmr(IMmrSource source, IMmrRepository mmr)
{
    /// <returns>How many players were stored.</returns>
    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        var accounts = await source.GetAsync(ct);
        var players = PlayerMmr.Unambiguous(accounts.Select(a => (a.Name, a.Mmr)));
        if (players.Count == 0)
            throw new DomainException("The ranking delivered no players – keeping the stored MMR.");
        await mmr.ReplaceAsync(players, ct);
        return players.Count;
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
        // the names of the singles demo are invented
        if (view.Tournament.ExternalId == Tournament.SingleShowcaseExternalId) return new Dictionary<PlayerId, int>();

        var players = view.Opponent.Roster.Where(p => !p.IsDummy).ToList();
        var known = await mmr.FindAsync(players.Select(p => PlayerMmr.KeyOf(p.Name)).ToList(), ct);
        return players.Where(p => known.ContainsKey(PlayerMmr.KeyOf(p.Name)))
            .ToDictionary(p => p.Id, p => known[PlayerMmr.KeyOf(p.Name)]);
    }
}
