using ProPair.Domain.Common;
using ProPair.Domain.Players;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Accuracy;

/// <summary>One played game as the source reports it: who against whom and what each got.</summary>
/// <param name="PointsA">What player A scored (tournament points, or victory points when that is all there is).</param>
/// <param name="PlayedAt">Null when the source does not say.</param>
public sealed record GameResult(int? Round, string PlayerA, string PlayerB, decimal PointsA, decimal PointsB,
    DateTimeOffset? PlayedAt = null)
{
    /// <summary>A game that nobody scored in carries no result.</summary>
    public bool HasResult => PointsA + PointsB > 0 && PointsA >= 0 && PointsB >= 0;
}

/// <summary>The results of a tournament, as fetched from the source.</summary>
public sealed record TournamentResults(TournamentId TournamentId, DateTimeOffset FetchedAt, IReadOnlyList<GameResult> Games);

/// <summary>A reported game found in the rosters: our player against theirs.</summary>
public sealed record ResolvedGame(GameResult Game, Player Own, Participant OpponentTeam, Player Opponent,
    decimal OwnPoints, decimal OpponentPoints);

/// <summary>Finds the players of a reported game in the rosters; the name is the only link the source gives.</summary>
public static class ResultMatcher
{
    /// <summary>
    /// The game seen from <paramref name="own"/>, or null when it was not played by a player of the team against
    /// a player of another team, or when a name is carried by several players of the tournament (then nobody knows
    /// who played).
    /// </summary>
    public static ResolvedGame? Resolve(Tournament tournament, Participant own, GameResult game)
    {
        if (!game.HasResult) return null;
        var a = Find(tournament, game.PlayerA);
        var b = Find(tournament, game.PlayerB);
        if (a is null || b is null) return null;

        if (a.Value.Team.Id == own.Id && b.Value.Team.Id != own.Id)
            return new ResolvedGame(game, a.Value.Player, b.Value.Team, b.Value.Player, game.PointsA, game.PointsB);
        if (b.Value.Team.Id == own.Id && a.Value.Team.Id != own.Id)
            return new ResolvedGame(game, b.Value.Player, a.Value.Team, a.Value.Player, game.PointsB, game.PointsA);
        return null;
    }

    private static (Participant Team, Player Player)? Find(Tournament tournament, string name)
    {
        var key = PlayerMmr.KeyOf(name);
        if (key.Length == 0) return null;
        var found = tournament.Participants
            .SelectMany(team => team.Roster.Where(p => !p.IsDummy).Select(p => (Team: team, Player: p)))
            .Where(x => PlayerMmr.KeyOf(x.Player.Name) == key)
            .Take(2).ToList();
        return found.Count == 1 ? found[0] : null;
    }
}
