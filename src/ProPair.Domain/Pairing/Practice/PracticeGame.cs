using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Ratings;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Pairing.Practice;

/// <summary>One step as both teams revealed it.</summary>
public sealed record PracticeStep(int Round, PairingStep Step, IReadOnlyList<PlayerId> Ours, IReadOnlyList<PlayerId> Theirs)
{
    /// <summary>The step as a pairing move, seen from us (in the choice step each pick is the attacker that team takes).</summary>
    public PairingMove ToMove() => PairingMove.Reveal(Step, Ours, Theirs);
}

/// <summary>One of our decisions, judged afterwards.</summary>
/// <param name="Best">The best move at that point (ours if nothing was better).</param>
/// <param name="Loss">How much less the pairing brought than the best move would have (real points, ≥ 0).</param>
public sealed record PracticeDecision(int Round, PairingStep Step, IReadOnlyList<PlayerId> Ours, IReadOnlyList<PlayerId> Best,
    double Loss);

/// <summary>What one of the app's strategies recommends at a step (on our matrix, not knowing the opponent's).</summary>
/// <param name="StepIndex">0 = the first decision.</param>
public sealed record PracticeHint(int StepIndex, AdviceMode Mode, IReadOnlyList<PlayerId> Players);

/// <param name="Score">What our games bring, rated with our matrix.</param>
/// <param name="Perfect">The most the pairing could have brought against this opponent (knowing how he answers).</param>
public sealed record PracticeResult(double Score, double Perfect, IReadOnlyList<PracticeDecision> Decisions);

/// <summary>
/// Practice pairing against a computer opponent. Our matrix counts as the truth; the opponent rates the same games a
/// little differently (<see cref="PracticeMatrix.AsSeenByOpponent"/>) and pairs with <see cref="AdviceMode.Optimal"/>
/// on his own view. Stateless: the game is replayed from our picks, so the same picks always give the same game.
/// </summary>
public sealed class PracticeGame
{
    private readonly IReadOnlyList<PlayerId> _own;
    private readonly IReadOnlyList<PlayerId> _opp;
    private readonly Func<PlayerId, PlayerId, double> _ours;
    private readonly IPairingAdviceSession _opponent;
    private readonly Dictionary<string, IReadOnlyList<PlayerId>> _theirMoves = [];
    private readonly Dictionary<AdviceMode, IPairingAdviceSession> _hintSessions = [];

    /// <summary>The strategies shown as hints, in the order of the app's switch.</summary>
    public static readonly AdviceMode[] HintModes = [AdviceMode.Safe, AdviceMode.Optimal, AdviceMode.AvoidMinus];

    /// <param name="ours">Our rating of a game (own, opponent) – the truth.</param>
    /// <param name="theirs">The opponent's rating of a game, from his side (opponent, own).</param>
    public PracticeGame(IReadOnlyList<PlayerId> own, IReadOnlyList<PlayerId> opp,
        Func<PlayerId, PlayerId, double> ours, Func<PlayerId, PlayerId, double> theirs)
    {
        _own = own;
        _opp = opp;
        _ours = ours;
        _opponent = AdviceModes.Create(AdviceMode.Optimal).Start(opp, own, theirs);
    }

    /// <summary>Plays our picks (one per step) against the opponent; throws <see cref="DomainException"/> on an illegal pick.</summary>
    public (PairingState State, IReadOnlyList<PracticeStep> Steps) Replay(IReadOnlyList<IReadOnlyList<PlayerId>> picks)
    {
        var state = PairingState.Start(_own, _opp);
        var mirror = PairingState.Start(_opp, _own);
        var steps = new List<PracticeStep>();
        foreach (var pick in picks)
        {
            if (state.Step == PairingStep.Done) throw new DomainException("The pairing is finished.");
            if (pick.Count != (state.Step == PairingStep.Attackers ? 2 : 1))
                throw new DomainException(state.Step == PairingStep.Attackers ? "Pick two attackers." : "Pick one player.");
            var theirs = Theirs(mirror);
            steps.Add(new PracticeStep(state.Round, state.Step, pick, theirs));
            (state, mirror) = Apply(state, mirror, pick, theirs);
        }
        return (state, steps);
    }

    /// <summary>
    /// What the app's strategies recommend – for the step to play next, or (<paramref name="everyStep"/>) for every
    /// step so far as well. They only know our matrix: the opponent is assumed to rate every game the other way round.
    /// </summary>
    public IReadOnlyList<PracticeHint> Hints(IReadOnlyList<IReadOnlyList<PlayerId>> picks, bool everyStep)
    {
        var states = new List<PairingState>();
        var state = PairingState.Start(_own, _opp);
        var mirror = PairingState.Start(_opp, _own);
        states.Add(state);
        foreach (var pick in picks)
        {
            (state, mirror) = Apply(state, mirror, pick, Theirs(mirror));
            states.Add(state);
        }

        var hints = new List<PracticeHint>();
        for (var i = everyStep ? 0 : picks.Count; i < states.Count; i++)
        {
            if (states[i].Step == PairingStep.Done) continue;
            foreach (var mode in HintModes)
                hints.Add(new PracticeHint(i, mode, HintSession(mode).Advise(states[i], topPicks: 0).Own[0].Players));
        }
        return hints;
    }

    private IPairingAdviceSession HintSession(AdviceMode mode)
    {
        if (!_hintSessions.TryGetValue(mode, out var session))
            _hintSessions[mode] = session = AdviceModes.Create(mode).Start(_own, _opp, _ours);
        return session;
    }

    /// <summary>Judges a finished pairing: the best possible result and the loss of every decision.</summary>
    public PracticeResult Evaluate(IReadOnlyList<IReadOnlyList<PlayerId>> picks)
    {
        var (final, _) = Replay(picks);
        if (final.Step != PairingStep.Done) throw new DomainException("The pairing is not finished yet.");

        var memo = new Dictionary<string, double>();
        var state = PairingState.Start(_own, _opp);
        var mirror = PairingState.Start(_opp, _own);
        var decisions = new List<PracticeDecision>();
        foreach (var pick in picks)
        {
            var theirs = Theirs(mirror);
            var options = Options(state).Select(m => (Move: m, Value: Value(state, mirror, m, theirs, memo))).ToList();
            var mine = options.Single(o => SameSet(o.Move, pick)).Value;
            var best = options.MaxBy(o => o.Value);
            var loss = Math.Max(0, best.Value - mine);
            decisions.Add(new PracticeDecision(state.Round, state.Step, pick, loss < 1e-9 ? pick : best.Move, loss < 1e-9 ? 0 : loss));
            (state, mirror) = Apply(state, mirror, pick, theirs);
        }

        var score = final.Games.Sum(g => _ours(g.Own, g.Opponent));
        return new PracticeResult(score, score + decisions.Sum(d => d.Loss), decisions);
    }

    /// <summary>What a move brings from here: its games now plus the best continuation (opponent answers fixed).</summary>
    private double Value(PairingState s, PairingState mirror, IReadOnlyList<PlayerId> move, IReadOnlyList<PlayerId> theirs,
        Dictionary<string, double> memo)
    {
        var (next, nextMirror) = Apply(s, mirror, move, theirs);
        var gained = next.Games.Skip(s.Games.Count).Sum(g => _ours(g.Own, g.Opponent));
        return gained + Best(next, nextMirror, memo);
    }

    private double Best(PairingState s, PairingState mirror, Dictionary<string, double> memo)
    {
        if (s.Step == PairingStep.Done) return 0;
        var key = Key(s);
        if (memo.TryGetValue(key, out var known)) return known;
        var theirs = Theirs(mirror);
        return memo[key] = Options(s).Max(m => Value(s, mirror, m, theirs, memo));
    }

    /// <summary>The opponent's move: the first option of his best-average advice on his own view.</summary>
    private IReadOnlyList<PlayerId> Theirs(PairingState mirror)
    {
        var key = Key(mirror);
        if (_theirMoves.TryGetValue(key, out var move)) return move;
        return _theirMoves[key] = _opponent.Advise(mirror, topPicks: 0).Own[0].Players;
    }

    private static (PairingState, PairingState) Apply(PairingState s, PairingState mirror, IReadOnlyList<PlayerId> ours,
        IReadOnlyList<PlayerId> theirs) => s.Step switch
    {
        PairingStep.Defenders => (s.Apply(new DefendersMove(ours[0], theirs[0])), mirror.Apply(new DefendersMove(theirs[0], ours[0]))),
        PairingStep.Attackers => (s.Apply(new AttackersMove(ours[0], ours[1], theirs[0], theirs[1])),
            mirror.Apply(new AttackersMove(theirs[0], theirs[1], ours[0], ours[1]))),
        // we take one of their attackers, they take one of ours
        _ => (s.Apply(new ChoicesMove(ours[0], theirs[0])), mirror.Apply(new ChoicesMove(theirs[0], ours[0]))),
    };

    private static IEnumerable<IReadOnlyList<PlayerId>> Options(PairingState s)
    {
        switch (s.Step)
        {
            case PairingStep.Defenders:
                foreach (var p in s.RemainingOwn) yield return [p];
                break;
            case PairingStep.Attackers:
                var free = s.RemainingOwn.Where(p => p != s.OwnDefender).ToList();
                for (var i = 0; i < free.Count; i++)
                for (var j = i + 1; j < free.Count; j++)
                    yield return [free[i], free[j]];
                break;
            default:
                foreach (var p in s.OpponentAttackers) yield return [p];
                break;
        }
    }

    private static bool SameSet(IReadOnlyList<PlayerId> a, IReadOnlyList<PlayerId> b) =>
        a.Count == b.Count && a.All(b.Contains);

    /// <summary>Everything that decides the rest of the pairing (the games so far do not).</summary>
    private static string Key(PairingState s) =>
        $"{string.Join(",", s.RemainingOwn)}|{string.Join(",", s.RemainingOpponent)}|{s.Step}|{s.OwnDefender}|{s.OpponentDefender}|" +
        $"{string.Join(",", s.OwnAttackers)}|{string.Join(",", s.OpponentAttackers)}";
}

/// <summary>How hard a random practice matrix is to pair: the more bad matchups, the less room for a good pairing.</summary>
public enum PracticeLevel { Easy, Medium, Hard }

/// <summary>Matrices for practice, as level indices into a rating scale (0 = best level).</summary>
public static class PracticeMatrix
{
    /// <summary>How often the opponent rates a middle cell one level differently.</summary>
    public const double DefaultNoise = 0.3;

    /// <summary>The sizes offered for random practice matrices.</summary>
    public static readonly int[] Sizes = [3, 5, 8];

    // Share of each level of the default scale (+, 0/+, 0, 0/-, -). Clear games are rarer than middle ones, and a
    // team tends to see its own matrix slightly positive (an assumption, not yet checked against real matrices).
    // Every level keeps some of everything: green, middle and bad matchups; never more than half bad (0/- and -).
    private static readonly double[] Easy = [0.25, 0.30, 0.25, 0.13, 0.07];   // 20 % bad
    private static readonly double[] Medium = [0.13, 0.25, 0.32, 0.20, 0.10]; // 30 % bad
    private static readonly double[] Hard = [0.10, 0.18, 0.24, 0.25, 0.23];   // 48 % bad

    private static double[] Shares(PracticeLevel level) => level switch
    {
        PracticeLevel.Easy => Easy,
        PracticeLevel.Hard => Hard,
        _ => Medium,
    };

    /// <summary>A random matrix of the given size; with the default scale it follows the shares of the level.</summary>
    public static int[,] Random(int players, int levels, Random rnd, PracticeLevel level = PracticeLevel.Medium)
    {
        var shares = Shares(level);
        var m = new int[players, players];
        for (var i = 0; i < players; i++)
        for (var j = 0; j < players; j++)
            m[i, j] = levels == shares.Length ? Draw(shares, rnd) : rnd.Next(levels);
        return m;
    }

    /// <summary>
    /// The same matrix as the opponent sees it (still from our side): the best and the worst level both teams see
    /// alike; every level in between is, with probability <paramref name="noise"/>, misjudged by one level (staying in
    /// the middle). That is how matrices of two teams usually differ: "0/-", "0" and "0/+".
    /// </summary>
    public static int[,] AsSeenByOpponent(int[,] ours, int levels, double noise, Random rnd)
    {
        var n0 = ours.GetLength(0);
        var n1 = ours.GetLength(1);
        var m = new int[n0, n1];
        for (var i = 0; i < n0; i++)
        for (var j = 0; j < n1; j++)
        {
            var v = ours[i, j];
            m[i, j] = v;
            if (v <= 0 || v >= levels - 1 || rnd.NextDouble() >= noise) continue;
            var neighbours = new[] { v - 1, v + 1 }.Where(x => x > 0 && x < levels - 1).ToList();
            if (neighbours.Count > 0) m[i, j] = neighbours[rnd.Next(neighbours.Count)];
        }
        return m;
    }

    private static int Draw(double[] shares, Random rnd)
    {
        var x = rnd.NextDouble();
        for (var k = 0; k < shares.Length; k++)
            if ((x -= shares[k]) < 0) return k;
        return shares.Length - 1;
    }
}

/// <summary>Two invented teams for a random practice matrix – the same seed always gives the same teams.</summary>
public static class PracticeTeams
{
    private static readonly string[] OwnNames = ["Anna", "Ben", "Clara", "David", "Emma", "Felix", "Greta", "Hugo"];
    private static readonly string[] OpponentNames = ["Ivo", "Jana", "Karl", "Lena", "Mats", "Nina", "Oskar", "Pia"];

    public static (Participant Own, Participant Opponent) Create(int seed, int players = 8)
    {
        var rnd = new Random(seed);
        return (Team(rnd, "You", OwnNames, players), Team(rnd, "Opponent", OpponentNames, players));
    }

    private static Participant Team(Random rnd, string name, string[] names, int players)
    {
        var armies = GameSystem.NinthAge.Armies.OrderBy(_ => rnd.Next()).Take(players).ToList();
        var roster = Enumerable.Range(0, players)
            .Select(i => new Player(new PlayerId(Guid(rnd)), names[i % names.Length], armies[i % armies.Count].Id, ""))
            .ToList();
        return new Participant(ParticipantId.New(), name, roster);
    }

    private static Guid Guid(Random rnd)
    {
        var bytes = new byte[16];
        rnd.NextBytes(bytes);
        return new Guid(bytes);
    }

    /// <summary>Rating scale of random practice matrices.</summary>
    public static RatingScale Scale => RatingScale.Default;
}
