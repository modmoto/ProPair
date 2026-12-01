using ProPair.Domain.Common;

namespace ProPair.Domain.Matrices;

/// <summary>How much of a set of matchups is rated: the whole matrix of a team, or one player's row.</summary>
public readonly record struct RatingProgress(int Rated, int Total)
{
    /// <summary>Nothing left to rate. Without any matchup (no lists yet) there is nothing to be done with.</summary>
    public bool IsComplete => Total > 0 && Rated >= Total;

    /// <summary>Counts only cells of current players: a changed list gives the player a new id.</summary>
    public static RatingProgress Of(IEnumerable<CellKey> ratedCells, IReadOnlyCollection<PlayerId> own,
        IReadOnlyCollection<PlayerId> opponents) =>
        new(ratedCells.Count(c => own.Contains(c.OwnPlayerId) && opponents.Contains(c.OpponentPlayerId)),
            own.Count * opponents.Count);

    /// <summary>Several sets together, e.g. the progress against all opponents.</summary>
    public static RatingProgress Sum(IEnumerable<RatingProgress> parts) =>
        parts.Aggregate(new RatingProgress(0, 0), (a, b) => new(a.Rated + b.Rated, a.Total + b.Total));
}
