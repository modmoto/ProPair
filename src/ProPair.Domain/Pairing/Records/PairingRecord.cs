using ProPair.Domain.Common;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Pairing.Practice;
using ProPair.Domain.Ratings;

namespace ProPair.Domain.Pairing.Records;

/// <summary>Where a recorded pairing was played.</summary>
public enum PairingKind
{
    /// <summary>Practice on a random matrix, against the computer.</summary>
    PracticeRandom,

    /// <summary>Practice on a matrix of the team, against the computer.</summary>
    PracticeMatrix,

    /// <summary>A real pairing entered by one captain.</summary>
    Live,

    /// <summary>A real pairing where both teams picked over the network.</summary>
    Online,
}

public sealed record RecordedPlayer(PlayerId Id, string Name, string ArmyId);

/// <summary>One cell of a side's matrix: its own player against the other side's, as that side rated it.</summary>
public sealed record RecordedRating(PlayerId Own, PlayerId Opponent, string LevelKey, decimal Score);

/// <summary>One team of a recorded pairing with everything it decided on.</summary>
/// <param name="Ratings">Its matrix at the time of the pairing; empty when it had none.</param>
/// <param name="HintsShown">Whether it saw recommendations (they bias the decisions); null when unknown.</param>
public sealed record RecordedSide(
    string TeamName, IReadOnlyList<RecordedPlayer> Players, IReadOnlyList<RatingLevel> Scale,
    IReadOnlyList<RecordedRating> Ratings, bool? HintsShown = null, UserId? User = null,
    PreparationId? Preparation = null);

/// <summary>
/// A finished pairing as it happened, kept to learn how people decide. A snapshot: later changes to the matrix,
/// the rosters or the live pairing do not touch it. Saving a record with the same id again replaces it (the same
/// pairing, corrected).
/// </summary>
public sealed class PairingRecord : AggregateRoot<Guid>
{
    public PairingKind Kind { get; }
    public bool IsPractice => Kind is PairingKind.PracticeRandom or PairingKind.PracticeMatrix;
    public TournamentId? TournamentId { get; }
    public RecordedSide Own { get; }
    public RecordedSide Opponent { get; }

    /// <summary>Every step of both teams, seen from <see cref="Own"/>.</summary>
    public IReadOnlyList<PairingMove> Moves { get; }

    public DateTimeOffset RecordedAt { get; }

    public PairingRecord(Guid id, PairingKind kind, TournamentId? tournamentId, RecordedSide own, RecordedSide opponent,
        IReadOnlyList<PairingMove> moves, DateTimeOffset recordedAt) : base(id)
    {
        var state = moves.Aggregate(
            PairingState.Start(own.Players.Select(p => p.Id).ToList(), opponent.Players.Select(p => p.Id).ToList()),
            (s, m) => s.Apply(m));
        if (state.Step != PairingStep.Done) throw new DomainException("Only finished pairings are recorded.");
        Kind = kind;
        TournamentId = tournamentId;
        Own = own;
        Opponent = opponent;
        Moves = moves;
        RecordedAt = recordedAt;
    }

    /// <summary>The games of the pairing, those that paired themselves at the end included.</summary>
    public IReadOnlyList<Game> Games => Moves.Aggregate(Start(), (s, m) => s.Apply(m)).Games;

    /// <summary>What <see cref="Own"/>'s matrix says about a game in points; 0 where it has no rating.</summary>
    public decimal Score(PlayerId own, PlayerId opponent) =>
        Own.Ratings.FirstOrDefault(r => r.Own == own && r.Opponent == opponent)?.Score ?? 0;

    /// <summary>
    /// Every step with what the app's strategies would have picked in its place, to compare people with them. Solves
    /// the game tree once per strategy.
    /// </summary>
    public IReadOnlyList<RecordedDecision> Decisions()
    {
        var own = Own.Players.Select(p => p.Id).ToList();
        var opponent = Opponent.Players.Select(p => p.Id).ToList();
        var strategies = PracticeGame.HintModes
            .Select(mode => (Mode: mode, Session: AdviceModes.Create(mode).Start(own, opponent, (o, p) => (double)Score(o, p))))
            .ToList();

        var state = Start();
        var decisions = new List<RecordedDecision>();
        foreach (var move in Moves)
        {
            var picks = strategies.Select(s =>
            {
                var options = s.Session.Advise(state, topPicks: 0).Own; // best first
                return new StrategyPick(s.Mode, options[0].Players, options.Where(o => o.Top).Select(o => o.Players).ToList());
            }).ToList();
            var (mine, theirs) = move switch
            {
                DefendersMove d => (new[] { d.Own }, new[] { d.Opponent }),
                AttackersMove a => (new[] { a.OwnA, a.OwnB }, new[] { a.OpponentA, a.OpponentB }),
                ChoicesMove c => (new[] { c.OwnAccepts }, new[] { c.OpponentAccepts }),
                _ => throw new InvalidOperationException(),
            };
            decisions.Add(new RecordedDecision(state.Round, state.Step, mine, theirs, picks));
            state = state.Apply(move);
        }
        return decisions;
    }

    private PairingState Start() =>
        PairingState.Start(Own.Players.Select(p => p.Id).ToList(), Opponent.Players.Select(p => p.Id).ToList());
}
