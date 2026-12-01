using ProPair.Domain.Common;
using ProPair.Domain.Ratings;

namespace ProPair.Domain.Pairing.Quiz;

/// <summary>An invented player of a quiz situation.</summary>
public sealed record QuizPlayer(string Name, string ArmyId);

/// <summary>
/// One decision of "our" team in an 8 v 8 pairing on a dummy matrix, frozen as data (see <see cref="QuizSituations"/>):
/// the moves both sides made before, and what the app's three strategies would pick. The strategies' picks are stored,
/// not computed – "Play safe" is too slow to solve on request, and the set must stay comparable when the algorithms change.
/// </summary>
/// <remarks>
/// Players are addressed by their position (0–7) in the own and the opponent team. Picks are sets of such positions:
/// the defender (own) or the two attackers (own). The choice of the opponent's attacker is never asked, it only occurs
/// among the moves made before.
/// </remarks>
public sealed record QuizSituation
{
    public const int Players = 8;

    /// <summary>Position in <see cref="QuizSituations.All"/> (0-based).</summary>
    public int Index { get; init; }

    /// <summary>Number of this situation among those of its round (1-based), and how many the round has.</summary>
    public int Example { get; init; }
    public int ExamplesInRound { get; init; }

    /// <summary>The situations as they are asked: with their position and their number within the round.</summary>
    public static IReadOnlyList<QuizSituation> Numbered(IReadOnlyList<QuizSituation> situations)
    {
        var rounds = situations.Select(s => s.State.Round).ToList();
        return situations.Select((s, i) => s with
        {
            Index = i,
            Example = rounds.Take(i + 1).Count(r => r == rounds[i]),
            ExamplesInRound = rounds.Count(r => r == rounds[i]),
        }).ToList();
    }

    /// <summary>Our rating of every game as a level index of <see cref="Scale"/> (0 = best), row by row (own player, then opponent).</summary>
    public required string Matrix { get; init; }

    /// <summary>"Name:armyId;…" in the order of the matrix rows.</summary>
    public required string OwnTeam { get; init; }

    /// <summary>"Name:armyId;…" in the order of the matrix columns.</summary>
    public required string OpponentTeam { get; init; }

    /// <summary>
    /// The steps played before, in order: "d{own}:{opponent}" defenders, "a{own},{own}:{opp},{opp}" attackers,
    /// "c{opponent attacker we took}:{our attacker they took}" choices; separated by spaces. Empty = the very start.
    /// </summary>
    public string Moves { get; init; } = "";

    /// <summary>First option of "Play safe", "Best average" and "Avoid minus": positions, comma separated.</summary>
    public required string Safe { get; init; }
    public required string BestAverage { get; init; }
    public required string AvoidMinus { get; init; }

    /// <summary>All options of "Play safe" that count as equally good (the first option is among them), "a|b|…".</summary>
    public required string SafeTop { get; init; }

    public static RatingScale Scale => RatingScale.Default;

    public IReadOnlyList<QuizPlayer> Own => Team(OwnTeam);
    public IReadOnlyList<QuizPlayer> Opponent => Team(OpponentTeam);

    public int Level(int own, int opponent) => Matrix[own * Players + opponent] - '0';
    public double Score(int own, int opponent) => (double)Scale.Levels[Level(own, opponent)].Score;

    public IReadOnlyList<int> SafePick => ParsePick(Safe);
    public IReadOnlyList<int> BestAveragePick => ParsePick(BestAverage);
    public IReadOnlyList<int> AvoidMinusPick => ParsePick(AvoidMinus);
    public IReadOnlyList<IReadOnlyList<int>> SafeTopPicks => SafeTop.Split('|').Select(ParsePick).ToList();

    /// <summary>The options of Play safe are tied (more than one is equally safe).</summary>
    public bool Tied => SafeTopPicks.Count > 1;

    /// <summary>Stable ids of the players, so the shared pairing rules can be used.</summary>
    public static PlayerId OwnId(int position) => new(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)position));
    public static PlayerId OpponentId(int position) => new(new Guid(2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)position));

    /// <summary>The position (0–7) of a player id made by <see cref="OwnId"/> or <see cref="OpponentId"/>.</summary>
    public static int Position(PlayerId id) => id.Value.ToByteArray()[15];

    /// <summary>The moves made before, as the pairing moves they were.</summary>
    public IReadOnlyList<PairingMove> PriorMoves => Moves.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ParseMove).ToList();

    /// <summary>The pairing after the prior moves – the situation to decide.</summary>
    public PairingState State
    {
        get
        {
            var state = PairingState.Start(Enumerable.Range(0, Players).Select(OwnId).ToList(),
                Enumerable.Range(0, Players).Select(OpponentId).ToList());
            return PriorMoves.Aggregate(state, (s, m) => s.Apply(m));
        }
    }

    /// <summary>Everything we can pick now, each as a sorted set of positions.</summary>
    public IReadOnlyList<IReadOnlyList<int>> Options()
    {
        var state = State;
        switch (state.Step)
        {
            case PairingStep.Defenders:
                return state.RemainingOwn.Select(p => (IReadOnlyList<int>)[Position(p)]).ToList();
            case PairingStep.Attackers:
                var free = state.RemainingOwn.Where(p => p != state.OwnDefender).Select(Position).Order().ToList();
                return (from i in Enumerable.Range(0, free.Count)
                        from j in Enumerable.Range(i + 1, free.Count - i - 1)
                        select (IReadOnlyList<int>)[free[i], free[j]]).ToList();
            default:
                return [];
        }
    }

    /// <summary>Is this one of the options (order of the positions does not matter)?</summary>
    public bool IsOption(IReadOnlyList<int> picks) =>
        Options().Any(o => o.Count == picks.Count && o.All(picks.Contains)) && picks.Distinct().Count() == picks.Count;

    private static IReadOnlyList<QuizPlayer> Team(string text) => text.Split(';')
        .Select(p => p.Split(':')).Select(p => new QuizPlayer(p[0], p[1])).ToList();

    public static IReadOnlyList<int> ParsePick(string text) => text.Split(',').Select(int.Parse).Order().ToList();

    public static string FormatPick(IEnumerable<int> picks) => string.Join(',', picks.Order());

    private static PairingMove ParseMove(string text)
    {
        var parts = text[1..].Split(':');
        var own = parts[0].Split(',').Select(int.Parse).ToList();
        var opponent = parts[1].Split(',').Select(int.Parse).ToList();
        return text[0] switch
        {
            'd' => new DefendersMove(OwnId(own[0]), OpponentId(opponent[0])),
            'a' => new AttackersMove(OwnId(own[0]), OwnId(own[1]), OpponentId(opponent[0]), OpponentId(opponent[1])),
            // c{opponent attacker we take}:{our attacker they take}
            'c' => new ChoicesMove(OpponentId(own[0]), OwnId(opponent[0])),
            _ => throw new DomainException($"Unknown move '{text}'."),
        };
    }
}
