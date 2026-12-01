using ProPair.Contracts;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing;

namespace ProPair.Web.Services;

/// <summary>Replays moves with the domain rules and projects the state onto the DTO the pages render.</summary>
public static class PairingProjection
{
    /// <param name="data">Everything that does not change with the moves: rosters, ratings, notes.</param>
    public static (PairingDto View, PairingState State) Apply(PairingDto data, IReadOnlyList<PairingMoveDto> moves)
    {
        var own = data.Own.Players.Select(p => new PlayerId(p.Id)).ToList();
        var opp = data.Opponent.Players.Select(p => new PlayerId(p.Id)).ToList();
        var state = moves.Aggregate(PairingState.Start(own, opp), (s, m) => s.Apply(ToDomain(m)));

        var games = state.Games.Select(g => new GameDto(g.Own.Value, g.Opponent.Value,
            AdviceMapping.Score(data, g.Own.Value, g.Opponent.Value))).ToList();
        var view = data with
        {
            Step = state.Step.ToString().ToLowerInvariant(),
            Round = state.Round,
            RemainingOwn = state.RemainingOwn.Select(p => p.Value).ToList(),
            RemainingOpponent = state.RemainingOpponent.Select(p => p.Value).ToList(),
            OwnDefender = state.OwnDefender?.Value,
            OpponentDefender = state.OpponentDefender?.Value,
            OwnAttackers = state.OwnAttackers.Select(p => p.Value).ToList(),
            OpponentAttackers = state.OpponentAttackers.Select(p => p.Value).ToList(),
            Games = games,
            FixedScore = games.Sum(g => g.Score),
            Advice = null,
            MoveCount = moves.Count,
            Moves = moves.ToList(),
        };
        return (view, state);
    }

    /// <summary>Every move with the round it belongs to.</summary>
    public static IEnumerable<(int Round, PairingMoveDto Move)> Steps(PairingDto data, IReadOnlyList<PairingMoveDto> moves) =>
        moves.Select((move, i) => (Apply(data, moves.Take(i).ToList()).State.Round, move));

    public static bool Same(PairingMoveDto a, PairingMoveDto b) =>
        a.Step == b.Step && a.Own.SequenceEqual(b.Own) && a.Opponent.SequenceEqual(b.Opponent);

    public static PairingMove ToDomain(PairingMoveDto m) => m.Step switch
    {
        "defenders" => new DefendersMove(new PlayerId(m.Own[0]), new PlayerId(m.Opponent[0])),
        "attackers" => new AttackersMove(new PlayerId(m.Own[0]), new PlayerId(m.Own[1]),
            new PlayerId(m.Opponent[0]), new PlayerId(m.Opponent[1])),
        _ => new ChoicesMove(new PlayerId(m.Own[0]), new PlayerId(m.Opponent[0])),
    };
}
