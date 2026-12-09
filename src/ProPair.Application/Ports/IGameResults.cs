using ProPair.Domain.Accuracy;
using ProPair.Domain.Common;

namespace ProPair.Application.Ports;

/// <summary>Where the results of played games come from (New Recruit). The adapter translates its format.</summary>
public interface IGameResultSource
{
    /// <summary>The games reported for a tournament; empty while none was played or reported.</summary>
    Task<IReadOnlyList<GameResult>> GetGamesAsync(string externalId, CancellationToken ct = default);
}

/// <summary>The results we fetched, one set per tournament.</summary>
public interface IGameResultRepository
{
    Task<TournamentResults?> GetAsync(TournamentId tournamentId, CancellationToken ct = default);

    /// <summary>Replaces the stored set.</summary>
    Task SaveAsync(TournamentResults results, CancellationToken ct = default);
}
