using System.Diagnostics;
using System.Globalization;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;

// Lets the recommendation strategies pair against opponents whose matrix differs from ours, many times,
// and scores every result with a hidden "true" matrix.
//
//   dotnet run -c Release --project tools/ProPair.Simulation -- [samples=300] [noise=0,0.3,0.5] [seed=1]
//
// Model (see README in this folder):
// - true matrix: every cell one of - 0/- 0 0/+ + (−2…+2), middle values more common;
// - each team sees the truth, but every middle cell (0/-, 0, 0/+) is misjudged with probability `noise`
//   by one step (staying in the middle); clear games (+ and -) both teams see right;
// - both teams pair with their own view and their strategy; the result is the sum of the TRUE ratings.

if (args.Length > 0 && args[0] == "quiz")
{
    QuizGenerator.Run(args[1..]);
    return;
}

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var samples = args.Length > 0 ? int.Parse(args[0]) : 300;
var noises = args.Length > 1 ? args[1].Split(',').Select(double.Parse).ToArray() : [0, 0.3, 0.5];
var seed = args.Length > 2 ? int.Parse(args[2]) : 1;
const int players = 8;

Strategy[] ours =
[
    new("Play safe", Policy.Mode(AdviceMode.Safe)),
    new("Best average", Policy.Mode(AdviceMode.Optimal)),
    new("Avoid minus", Policy.Mode(AdviceMode.AvoidMinus)),
    new("Safe R1, then average", Policy.ByRound(AdviceMode.Safe, AdviceMode.Optimal, safeRounds: 1)),
    new("Safe R1-2, then average", Policy.ByRound(AdviceMode.Safe, AdviceMode.Optimal, safeRounds: 2)),
    new("Random", Policy.Random),
];
Strategy[] theirs =
[
    new("Play safe", Policy.Mode(AdviceMode.Safe)),
    new("Best average", Policy.Mode(AdviceMode.Optimal)),
    new("Avoid minus", Policy.Mode(AdviceMode.AvoidMinus)),
    new("Random", Policy.Random),
];

Console.WriteLine($"{samples} random 8v8 matrices per noise level, seed {seed}, {Environment.ProcessorCount} cores");
foreach (var noise in noises)
{
    var watch = Stopwatch.StartNew();
    var results = new Result[samples, ours.Length, theirs.Length];
    var done = 0;
    Parallel.For(0, samples, i =>
    {
        var world = World.Create(players, noise, new Random(Seed(seed, i, BitConverter.DoubleToInt64Bits(noise))));
        var cache = new SessionCache(world);
        for (var a = 0; a < ours.Length; a++)
        for (var b = 0; b < theirs.Length; b++)
            results[i, a, b] = world.Play(ours[a], theirs[b], cache, new Random(Seed(seed, i, a, b)));
        var n = Interlocked.Increment(ref done);
        if (n % 25 == 0) Console.Error.WriteLine($"  noise {noise}: {n}/{samples} ({watch.Elapsed:mm\\:ss})");
    });
    Report.Print(noise, samples, ours, theirs, results, watch.Elapsed);
}

// the same arguments give the same matrices in every run (HashCode.Combine differs from process to process), so two
// versions of a strategy can be compared on the same games
static int Seed(params long[] parts)
{
    var hash = 14695981039346656037UL; // FNV-1a
    foreach (var part in parts) hash = unchecked((hash ^ (ulong)part) * 1099511628211UL);
    return unchecked((int)(hash ^ (hash >> 32)));
}

/// <summary>One pairing's outcome, in true ratings.</summary>
record Result(double Total, int Minus, int ZeroMinus);

record Strategy(string Name, Policy Policy);

/// <summary>Chooses a team's move: the first option of the advice, or random.</summary>
abstract class Policy
{
    public abstract IReadOnlyList<PlayerId> Choose(PairingState state, Func<AdviceMode, IPairingAdviceSession> session, Random rnd);

    public static Policy Mode(AdviceMode mode) => new ByRoundPolicy(mode, mode, 0);
    public static Policy ByRound(AdviceMode early, AdviceMode late, int safeRounds) => new ByRoundPolicy(early, late, safeRounds);
    public static readonly Policy Random = new RandomPolicy();

    private sealed class ByRoundPolicy(AdviceMode early, AdviceMode late, int earlyRounds) : Policy
    {
        public override IReadOnlyList<PlayerId> Choose(PairingState state, Func<AdviceMode, IPairingAdviceSession> session, Random rnd) =>
            session(state.Round <= earlyRounds ? early : late).Advise(state, topPicks: 0).Own[0].Players;
    }

    private sealed class RandomPolicy : Policy
    {
        public override IReadOnlyList<PlayerId> Choose(PairingState state, Func<AdviceMode, IPairingAdviceSession> session, Random rnd)
        {
            switch (state.Step)
            {
                case PairingStep.Defenders:
                    return [state.RemainingOwn[rnd.Next(state.RemainingOwn.Count)]];
                case PairingStep.Attackers:
                    var free = state.RemainingOwn.Where(p => p != state.OwnDefender).OrderBy(_ => rnd.Next()).Take(2).ToList();
                    return free;
                default:
                    return [state.OpponentAttackers[rnd.Next(2)]];
            }
        }
    }
}

/// <summary>Advice sessions per side and mode, built once per world (the expensive tree is shared by all games).</summary>
sealed class SessionCache(World world)
{
    private readonly Dictionary<(bool, AdviceMode), IPairingAdviceSession> _sessions = [];

    public IPairingAdviceSession Get(bool us, AdviceMode mode)
    {
        if (_sessions.TryGetValue((us, mode), out var s)) return s;
        var advisor = AdviceModes.Create(mode);
        s = us ? advisor.Start(world.Own, world.Opp, world.OurView) : advisor.Start(world.Opp, world.Own, world.TheirView);
        return _sessions[(us, mode)] = s;
    }
}

sealed class World
{
    public required IReadOnlyList<PlayerId> Own { get; init; }
    public required IReadOnlyList<PlayerId> Opp { get; init; }
    public required Func<PlayerId, PlayerId, double> Truth { get; init; }     // our view of the real result
    public required Func<PlayerId, PlayerId, double> OurView { get; init; }   // (own, opp), our perspective
    public required Func<PlayerId, PlayerId, double> TheirView { get; init; } // (opp, own), their perspective

    // −2 … +2: clear games are rarer than middle ones
    private static readonly double[] Distribution = [0.12, 0.22, 0.32, 0.22, 0.12];

    public static World Create(int n, double noise, Random rnd)
    {
        var own = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var truth = new int[n, n];
        var ours = new int[n, n];
        var theirs = new int[n, n]; // from OUR perspective, negated when they use it
        for (var i = 0; i < n; i++)
        for (var j = 0; j < n; j++)
        {
            truth[i, j] = Draw(rnd);
            ours[i, j] = Misjudge(truth[i, j], noise, rnd);
            theirs[i, j] = Misjudge(truth[i, j], noise, rnd);
        }
        int O(PlayerId p) => own.IndexOf(p);
        int P(PlayerId p) => opp.IndexOf(p);
        return new World
        {
            Own = own, Opp = opp,
            Truth = (o, p) => truth[O(o), P(p)],
            OurView = (o, p) => ours[O(o), P(p)],
            TheirView = (p, o) => -theirs[O(o), P(p)],
        };
    }

    private static int Draw(Random rnd)
    {
        var x = rnd.NextDouble();
        for (var k = 0; k < Distribution.Length; k++)
            if ((x -= Distribution[k]) < 0) return k - 2;
        return 2;
    }

    /// <summary>Middle values (−1, 0, +1) are misjudged by one step with the given probability; ±2 never.</summary>
    private static int Misjudge(int value, double noise, Random rnd)
    {
        if (Math.Abs(value) == 2 || rnd.NextDouble() >= noise) return value;
        return value == 0 ? (rnd.Next(2) == 0 ? -1 : 1) : 0;
    }

    /// <summary>Plays one pairing: both teams decide with their own view; scored with the truth.</summary>
    public Result Play(Strategy us, Strategy them, SessionCache cache, Random rnd)
    {
        var state = PairingState.Start(Own, Opp);    // our side
        var mirror = PairingState.Start(Opp, Own);   // the same pairing from their side
        while (state.Step != PairingStep.Done)
        {
            var mine = us.Policy.Choose(state, m => cache.Get(true, m), rnd);
            var their = them.Policy.Choose(mirror, m => cache.Get(false, m), rnd);
            PairingMove move, mirrored;
            switch (state.Step)
            {
                case PairingStep.Defenders:
                    move = new DefendersMove(mine[0], their[0]);
                    mirrored = new DefendersMove(their[0], mine[0]);
                    break;
                case PairingStep.Attackers:
                    move = new AttackersMove(mine[0], mine[1], their[0], their[1]);
                    mirrored = new AttackersMove(their[0], their[1], mine[0], mine[1]);
                    break;
                default: // we take one of their attackers, they take one of ours
                    move = new ChoicesMove(mine[0], their[0]);
                    mirrored = new ChoicesMove(their[0], mine[0]);
                    break;
            }
            state = state.Apply(move);
            mirror = mirror.Apply(mirrored);
        }
        var scores = state.Games.Select(g => Truth(g.Own, g.Opponent)).ToList();
        return new Result(scores.Sum(), scores.Count(s => s <= -2), scores.Count(s => s == -1));
    }
}

static class Report
{
    public static void Print(double noise, int samples, Strategy[] ours, Strategy[] theirs, Result[,,] r, TimeSpan took)
    {
        Console.WriteLine();
        Console.WriteLine($"## Noise {noise:0.##} (each middle cell misjudged with {noise:P0} per team) – {took:mm\\:ss}");
        Console.WriteLine();
        Console.WriteLine("Mean TRUE total of our 8 games (± standard error of the difference to 'Best average'):");
        Console.WriteLine();
        Console.WriteLine("| Our strategy | " + string.Join(" | ", theirs.Select(t => "vs " + t.Name)) + " | Overall | \"-\" games | \"0/-\" games |");
        Console.WriteLine("|---|" + string.Concat(Enumerable.Repeat("---:|", theirs.Length + 3)));
        var baseline = Array.FindIndex(ours, o => o.Name == "Best average");
        for (var a = 0; a < ours.Length; a++)
        {
            var cells = new List<string>();
            for (var b = 0; b < theirs.Length; b++)
            {
                var values = Enumerable.Range(0, samples).Select(i => r[i, a, b].Total).ToArray();
                var diff = Enumerable.Range(0, samples).Select(i => r[i, a, b].Total - r[i, baseline, b].Total).ToArray();
                cells.Add(a == baseline ? $"{values.Average():+0.00;−0.00}" : $"{values.Average():+0.00;−0.00} ({diff.Average():+0.00;−0.00}±{Se(diff):0.00})");
            }
            var all = Enumerable.Range(0, samples).SelectMany(i => Enumerable.Range(0, theirs.Length).Select(b => r[i, a, b])).ToList();
            Console.WriteLine($"| {ours[a].Name} | {string.Join(" | ", cells)} | {all.Average(x => x.Total):+0.00;−0.00} | {all.Average(x => x.Minus):0.00} | {all.Average(x => x.ZeroMinus):0.00} |");
        }
    }

    private static double Se(double[] x)
    {
        var mean = x.Average();
        return Math.Sqrt(x.Sum(v => (v - mean) * (v - mean)) / (x.Length - 1) / x.Length);
    }
}
