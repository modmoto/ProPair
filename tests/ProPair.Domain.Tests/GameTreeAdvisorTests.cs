using System.Diagnostics;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;

namespace ProPair.Domain.Tests;

public class GameTreeAdvisorTests
{
    private static readonly GameTreeAdvisor Nash = new(new EquilibriumSolver());
    private static readonly GameTreeAdvisor Pessimistic = new(new PessimisticSolver());

    private static (List<PlayerId> Own, List<PlayerId> Opp, Func<PlayerId, PlayerId, double> Score) Random(int n, int seed)
    {
        var rnd = new Random(seed);
        var own = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var table = own.SelectMany(o => opp.Select(p => (o, p))).ToDictionary(k => k, _ => (double)rnd.Next(-2, 3));
        return (own, opp, (o, p) => table[(o, p)]);
    }

    /// <summary>Reference straight over the domain rules: we commit first (lower) or they commit first (upper).</summary>
    private static double BruteForce(PairingState s, Func<PlayerId, PlayerId, double> score, bool weFirst)
    {
        if (s.Step == PairingStep.Done) return s.Games.Sum(g => score(g.Own, g.Opponent));
        var (own, opp, move) = Moves(s);
        double Cell(int r, int c) => BruteForce(s.Apply(move(r, c)), score, weFirst);
        return weFirst
            ? Enumerable.Range(0, own).Max(r => Enumerable.Range(0, opp).Min(c => Cell(r, c)))
            : Enumerable.Range(0, opp).Min(c => Enumerable.Range(0, own).Max(r => Cell(r, c)));
    }

    private static (int, int, Func<int, int, PairingMove>) Moves(PairingState s)
    {
        static List<(PlayerId A, PlayerId B)> Pairs(IEnumerable<PlayerId> p)
        {
            var l = p.ToList();
            return [.. from i in Enumerable.Range(0, l.Count) from j in Enumerable.Range(i + 1, l.Count - i - 1) select (l[i], l[j])];
        }
        switch (s.Step)
        {
            case PairingStep.Defenders:
                return (s.RemainingOwn.Count, s.RemainingOpponent.Count,
                    (r, c) => new DefendersMove(s.RemainingOwn[r], s.RemainingOpponent[c]));
            case PairingStep.Attackers:
                var own = Pairs(s.RemainingOwn.Where(p => p != s.OwnDefender));
                var opp = Pairs(s.RemainingOpponent.Where(p => p != s.OpponentDefender));
                return (own.Count, opp.Count, (r, c) => new AttackersMove(own[r].A, own[r].B, opp[c].A, opp[c].B));
            default:
                return (2, 2, (r, c) => new ChoicesMove(s.OpponentAttackers[r], s.OwnAttackers[c]));
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Every_team_size_pairs_to_the_end_with_advice(int n)
    {
        var (own, opp, score) = Random(n, n);
        var state = PairingState.Start(own, opp);

        while (state.Step != PairingStep.Done)
        {
            Assert.NotEmpty(Nash.Advise(state, score).Own);
            var (_, _, move) = Moves(state);
            state = state.Apply(move(0, 0));
        }

        Assert.Equal(n, state.Games.Count);
        Assert.Equal(n, state.Games.Select(g => g.Own).Distinct().Count());
        Assert.Equal(n, state.Games.Select(g => g.Opponent).Distinct().Count());
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 3)]
    [InlineData(5, 4)]
    public void Pessimistic_tree_matches_brute_force(int n, int seed)
    {
        var (own, opp, score) = Random(n, seed);
        var start = PairingState.Start(own, opp);

        Assert.Equal(BruteForce(start, score, weFirst: true), Pessimistic.Advise(start, score).Expected, 6);
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(3, 5)]
    [InlineData(5, 3)]
    [InlineData(5, 6)]
    public void Equilibrium_lies_between_pessimistic_and_optimistic(int n, int seed)
    {
        var (own, opp, score) = Random(n, seed);
        var start = PairingState.Start(own, opp);

        var nash = Nash.Advise(start, score).Expected;

        Assert.InRange(nash, BruteForce(start, score, weFirst: true) - 1e-6, BruteForce(start, score, weFirst: false) + 1e-6);
    }

    [Fact]
    public void Obvious_defender_is_recommended()
    {
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        // own[0] wins only as long as he is not refused: defending with him guarantees his +2
        var advice = Nash.Advise(PairingState.Start(own, opp), (o, _) => o == own[0] ? 2 : 0);

        Assert.Equal(2, advice.Expected, 6);
        Assert.Equal(3, advice.Own.Count);
        Assert.Equal(3, advice.Opponent.Count);
    }

    [Fact]
    public void Advice_mid_round_lists_attacker_pairs_and_paths_reach_the_end()
    {
        var (own, opp, score) = Random(5, 11);
        var s = PairingState.Start(own, opp).Apply(new DefendersMove(own[0], opp[0]));

        var advice = Nash.Advise(s, score);

        Assert.Equal(6, advice.Own.Count); // C(4,2)
        Assert.All(advice.Own, o => Assert.Equal(2, o.Players.Count));
        Assert.Equal(1, advice.Own.Sum(o => o.Probability), 6);
        Assert.Equal(3, advice.TopPicks.Count);
        Assert.All(advice.TopPicks, p =>
        {
            Assert.Equal(5, p.Games.Count);
            Assert.Equal(p.Games.Sum(g => g.Score), p.Total, 6);
            Assert.Equal(p.Option.Players, p.Steps[0].Own);
            Assert.Equal(PairingStep.Choices, p.Steps[^1].Step);
        });
    }

    [Fact]
    public void Probabilities_and_expected_values_are_consistent()
    {
        var (own, opp, score) = Random(5, 21);
        var advice = Nash.Advise(PairingState.Start(own, opp), score);

        Assert.Equal(1, advice.Own.Sum(o => o.Probability), 6);
        Assert.Equal(1, advice.Opponent.Sum(o => o.Probability), 6);
        // every option we would actually play is worth the game value against their mix
        Assert.All(advice.Own.Where(o => o.Probability > 1e-6), o => Assert.Equal(advice.Expected, o.Expected, 5));
        Assert.All(advice.Own, o => Assert.True(o.Expected <= advice.Expected + 1e-6));
        Assert.All(advice.Own, o => Assert.True(o.Worst <= o.Expected + 1e-6));
    }

    [Fact]
    public void Done_state_returns_fixed_score()
    {
        var (own, opp, score) = Random(3, 9);
        var s = PairingState.Start(own, opp)
            .Apply(new DefendersMove(own[0], opp[0]))
            .Apply(new AttackersMove(own[1], own[2], opp[1], opp[2]))
            .Apply(new ChoicesMove(opp[1], own[1]));

        var advice = Nash.Advise(s, score);

        Assert.Equal(s.Games.Sum(g => score(g.Own, g.Opponent)), advice.Expected);
        Assert.Empty(advice.Own);
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    public void Equilibrium_8v8_is_fast_enough(int seed)
    {
        var (own, opp, score) = Random(8, seed);
        var sw = Stopwatch.StartNew();

        var advice = Nash.Advise(PairingState.Start(own, opp), score);

        Assert.Equal(8, advice.Own.Count);
        Assert.Equal(3, advice.TopPicks.Count);
        Assert.All(advice.TopPicks, p => Assert.Equal(8, p.Games.Count));
        // Guards against blow-ups (e.g. lost memoisation → minutes), not against small slowdowns:
        // ~1 s locally, ~3.5 s on the shared CI agent (Debug, tests in parallel).
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");
    }
}

public class AdvisorSwapTests
{
    /// <summary>The 3v3 example from the README.</summary>
    private static (List<PlayerId>, List<PlayerId>, Func<PlayerId, PlayerId, double>) Example()
    {
        double[,] m = { { 2, -1, 0 }, { -2, 1, 1 }, { 0, 0, -1 } };
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        return (own, opp, (o, p) => m[own.IndexOf(o), opp.IndexOf(p)]);
    }

    [Fact]
    public void Readme_example_nash_mixes_ben_and_anna()
    {
        var (own, opp, score) = Example();
        var advice = new GameTreeAdvisor(new EquilibriumSolver()).Advise(PairingState.Start(own, opp), score);

        Assert.Equal(0.4, advice.Expected, 6);
        Assert.Equal(own[1], advice.Own[0].Players[0]);           // Ben first: same value, safer
        Assert.Equal(0.8, advice.Own[0].Probability, 6);
        Assert.Equal(0.2, advice.Own.Single(o => o.Players[0] == own[0]).Probability, 6);
    }

    [Fact]
    public void Pessimistic_advisor_ranks_by_guaranteed_value()
    {
        var (own, opp, score) = Example();
        var advice = new GameTreeAdvisor(new PessimisticSolver()).Advise(PairingState.Start(own, opp), score);

        Assert.Equal(0, advice.Expected, 6);
        Assert.Equal(own[1], advice.Own[0].Players[0]);           // Ben guarantees 0, Anna risks −2
        Assert.All(advice.Own, o => Assert.Equal(o.Worst, o.Expected, 6));
    }
}

public class WholeTeamThinkingTests
{
    /// <summary>
    /// Choice step: their attackers on our defender are Q1 (we'd score 0/+ = +1) and Q2 (0).
    /// Q2 crushes everyone else in our team (−2), Q1 loses to everyone else (+1).
    /// Taking the "better" 0/+ sends Q2 back into the pool – so the advisor must prefer the 0.
    /// </summary>
    [Fact]
    public void Takes_the_zero_to_remove_a_dangerous_attacker_from_the_pool()
    {
        var own = Enumerable.Range(0, 5).Select(_ => PlayerId.New()).ToList(); // D, A1, A2, O3, O4
        var opp = Enumerable.Range(0, 5).Select(_ => PlayerId.New()).ToList(); // E, Q1, Q2, R3, R4
        PlayerId d = own[0], q1 = opp[1], q2 = opp[2];
        double Score(PlayerId o, PlayerId p) =>
            o == d ? (p == q1 ? 1 : 0)
            : p == q2 ? -2
            : p == q1 ? 1
            : 0;

        var state = PairingState.Start(own, opp)
            .Apply(new DefendersMove(d, opp[0]))
            .Apply(new AttackersMove(own[1], own[2], q1, q2));

        var advice = new GameTreeAdvisor(new EquilibriumSolver()).Advise(state, Score);

        Assert.Equal(q2, advice.Own[0].Players[0]);
        var takeQ1 = advice.Own.Single(o => o.Players[0] == q1);
        Assert.True(advice.Own[0].Expected > takeQ1.Expected,
            $"take 0 → {advice.Own[0].Expected}, take 0/+ → {takeQ1.Expected}");
    }
}

public class AdviceModeTests
{
    /// <summary>
    /// Final round of 3, choice step. Taking Q1 gives our defender a "+" (+2) but sends Q2 to the others: a "-" (−2).
    /// Taking Q2 gives 0 and the rest 0. Optimal sees both as 0; with "-" weighted 1.5× (+2 −3 = −1) Q2 wins.
    /// </summary>
    [Fact]
    public void Avoid_minus_removes_the_minus_where_optimal_is_indifferent_or_greedy()
    {
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList(); // D, A1, A2
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList(); // E, Q1, Q2
        PlayerId d = own[0], q1 = opp[1], q2 = opp[2];
        // final round of 3: D takes Q1 or Q2, the refused attacker plays our refused attacker
        double Score(PlayerId o, PlayerId p) => o == d ? (p == q1 ? 2 : 0) : p == q2 ? -2 : 0;

        var state = PairingState.Start(own, opp)
            .Apply(new DefendersMove(d, opp[0]))
            .Apply(new AttackersMove(own[1], own[2], q1, q2));

        var optimal = AdviceModes.Create(AdviceMode.Optimal).Advise(state, Score);
        var avoid = AdviceModes.Create(AdviceMode.AvoidMinus).Advise(state, Score);

        Assert.Equal(0, optimal.Own[0].Expected, 6);                // both options worth 0
        Assert.Equal(q2, avoid.Own[0].Players[0]);                  // weighted: +2 −3 = −1 < 0 → take the 0
        Assert.All(avoid.TopPicks, p => Assert.Equal(p.Games.Sum(g => g.Score), p.Total, 6)); // real points
    }

    /// <summary>
    /// Same final round, but taking Q1 brings "+" (+2) for our defender and a "0/-" (−1) for the others.
    /// Best average and avoid minus (+2 − 1.25) both take Q1; play safe never accepts a minus for a plus.
    /// </summary>
    [Fact]
    public void Play_safe_takes_no_minus_for_any_plus()
    {
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        PlayerId d = own[0], q1 = opp[1], q2 = opp[2];
        double Score(PlayerId o, PlayerId p) => o == d ? (p == q1 ? 2 : 0) : p == q2 ? -1 : 0;

        var state = PairingState.Start(own, opp)
            .Apply(new DefendersMove(d, opp[0]))
            .Apply(new AttackersMove(own[1], own[2], q1, q2));

        Assert.Equal(q1, AdviceModes.Create(AdviceMode.Optimal).Advise(state, Score).Own[0].Players[0]);
        Assert.Equal(q1, AdviceModes.Create(AdviceMode.AvoidMinus).Advise(state, Score).Own[0].Players[0]);
        var safe = AdviceModes.Create(AdviceMode.Safe).Advise(state, Score);
        Assert.Equal(q2, safe.Own[0].Players[0]);
        Assert.Equal(0, safe.TopPicks[0].Final.Value, 6);           // real points, not weighted
        Assert.Equal(1, safe.TopPicks[0].Final.Probability, 6);     // no guessing: one guaranteed path
    }

    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    public void Play_safe_orders_by_safety_and_reports_the_average(int seed)
    {
        var rnd = new Random(seed);
        var own = Enumerable.Range(0, 8).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 8).Select(_ => PlayerId.New()).ToList();
        var table = own.SelectMany(o => opp.Select(p => (o, p))).ToDictionary(k => k, _ => (double)rnd.Next(-2, 3));
        double Score(PlayerId o, PlayerId p) => table[(o, p)];

        var safe = AdviceModes.Create(AdviceMode.Safe).Advise(PairingState.Start(own, opp), Score);
        var average = AdviceModes.Create(AdviceMode.Optimal).Advise(PairingState.Start(own, opp), Score);

        // safest first; equally safe options are ordered by their average, then by what they leave us
        foreach (var (a, b) in safe.Own.Zip(safe.Own.Skip(1)))
            Assert.True(a.Expected >= b.Expected - GameTreeAdvisor.EqualWithin);
        Assert.All(safe.Own, o => Assert.Equal(o.Expected >= safe.Own.Max(x => x.Expected) - 1e-9, o.Top));
        // the average is the best-average value of the same option
        foreach (var o in safe.Own)
            Assert.Equal(average.Own.Single(x => x.Players.SequenceEqual(o.Players)).Expected, o.Average!.Value, 6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Play_safe_takes_the_better_average_of_equally_safe_options_also_along_the_path(int seed)
    {
        var rnd = new Random(seed);
        var own = Enumerable.Range(0, 6).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 6).Select(_ => PlayerId.New()).ToList();
        var table = own.SelectMany(o => opp.Select(p => (o, p))).ToDictionary(k => k, _ => (double)rnd.Next(-2, 3));
        var advisor = AdviceModes.Create(AdviceMode.Safe).Start(own, opp, (o, p) => table[(o, p)]);
        var state = PairingState.Start(own, opp);

        var path = advisor.Advise(state, topPicks: 1).TopPicks[0].Steps;

        foreach (var step in path)
        {
            var advice = advisor.Advise(state, topPicks: 0);
            var first = advice.Own[0];
            var equallySafe = advice.Own.Where(o => o.Top && Math.Round(o.Worst, 1) == Math.Round(first.Worst, 1));
            Assert.True(first.Average > equallySafe.Max(o => o.Average) - GameTreeAdvisor.EqualWithin);
            Assert.Equal(first.Players, step.Own);   // the path follows the recommendations
            state = state.Apply(PairingMove.Reveal(step.Step, step.Own, step.Opponent));
        }
    }

    /// <summary>
    /// B1: the path took the opponent's answer to the solver's first best row instead of to the row actually chosen,
    /// so picks ranked alike showed different (too good) worst cases. Along the whole path the opponent has to answer
    /// our move, and the games must be worth exactly what the option guarantees.
    /// </summary>
    [Fact]
    public void Play_safe_path_ends_at_the_worst_case_of_its_option()
    {
        int[,] m =
        {
            { 2, 2, 0, -2, -1 },
            { -2, 0, -1, 0, -2 },
            { 2, 0, -2, -1, -1 },
            { 0, 0, 0, 0, 0 },
            { 2, 2, 2, 2, 2 },
        };
        var own = Enumerable.Range(0, 5).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 5).Select(_ => PlayerId.New()).ToList();
        double Score(PlayerId o, PlayerId p) => m[own.IndexOf(o), opp.IndexOf(p)];

        AssertPathsKeepTheirWorstCase(own, opp, Score);
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(5, 7)]
    [InlineData(6, 3)]
    [InlineData(6, 4)]
    [InlineData(7, 5)]
    public void Play_safe_paths_of_random_matrices_end_at_the_worst_case(int n, int seed)
    {
        var rnd = new Random(seed);
        var own = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var table = own.SelectMany(o => opp.Select(p => (o, p))).ToDictionary(k => k, _ => (double)rnd.Next(-2, 3));

        AssertPathsKeepTheirWorstCase(own, opp, (o, p) => table[(o, p)]);
    }

    /// <summary>Checks every top pick of every step that the best picks lead through.</summary>
    private static void AssertPathsKeepTheirWorstCase(List<PlayerId> own, List<PlayerId> opp,
        Func<PlayerId, PlayerId, double> score)
    {
        var weight = AdviceModes.Lexicographic(own.SelectMany(o => opp.Select(p => score(o, p))).ToList());
        var session = AdviceModes.Create(AdviceMode.Safe).Start(own, opp, score);
        var start = PairingState.Start(own, opp);
        var steps = session.Advise(start, topPicks: 1).TopPicks[0].Steps;

        var state = start;
        foreach (var next in steps)
        {
            var advice = session.Advise(state, topPicks: int.MaxValue);
            foreach (var pick in advice.TopPicks)
            {
                var fixedWorth = state.Games.Sum(g => weight(score(g.Own, g.Opponent)));
                var worth = fixedWorth + pick.Games.Sum(g => weight(g.Score));

                Assert.Equal(pick.Option.Worst, worth, 6);
                // the numbers on the pick belong to the same games as the path
                Assert.Equal(state.Games.Sum(g => score(g.Own, g.Opponent)) + pick.Games.Sum(g => g.Score), pick.Final.Value, 6);
                Assert.Equal(pick.Games.Where(g => g.Round == state.Round).Sum(g => g.Score), pick.ThisRound.Value, 6);
                Assert.Equal(1, pick.Final.Probability, 6);
            }
            state = state.Apply(PairingMove.Reveal(next.Step, next.Own, next.Opponent));
        }
        Assert.Equal(PairingStep.Done, state.Step);
    }

    /// <summary>
    /// Real example (Austria vs Germany): Julian and Giulio have the same row, except vs Oskar – Julian "0/-",
    /// Giulio "-". Both are equally good defenders (they send Oskar plus a "0", we take the "0"), but defending
    /// Giulio leaves us the milder minus. Before, avoid minus showed Julian as the clear best (★ 100 %).
    /// </summary>
    [Theory]
    [InlineData(AdviceMode.AvoidMinus)]
    [InlineData(AdviceMode.Optimal)]
    [InlineData(AdviceMode.Safe)]
    public void Of_equally_good_options_the_one_that_gets_rid_of_the_worse_minus_comes_first(AdviceMode mode)
    {
        int[,] m =
        {
            { 1, 1, 0, 0, 0, -1, 0, 1 },     // Julian
            { 0, 1, 1, -2, -1, 0, -1, 1 },
            { 0, 0, -1, 1, 1, -1, 2, 0 },
            { 2, 2, -2, 1, 2, -1, -2, 0 },
            { 0, 0, 1, -1, -1, 0, 0, 0 },
            { 1, 1, 0, 0, 0, -2, 0, 1 },     // Giulio
            { 2, 0, 0, 1, 0, -1, 0, 2 },
            { 0, 0, -1, 1, 1, 0, 0, 0 },
        };
        var own = Enumerable.Range(0, 8).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 8).Select(_ => PlayerId.New()).ToList();
        double Score(PlayerId o, PlayerId p) => m[own.IndexOf(o), opp.IndexOf(p)];

        var advice = AdviceModes.Create(mode).Advise(PairingState.Start(own, opp), Score, topPicks: 1);

        Assert.Equal(own[5], advice.Own[0].Players[0]);
        Assert.True(advice.Own.Single(o => o.Players[0] == own[0]).Top);  // Julian: just as good
        Assert.True(advice.Own[0].Top);
        Assert.False(advice.Own.Single(o => o.Players[0] == own[3]).Top); // Theo is clearly worse
        Assert.Equal(own[5], advice.TopPicks[0].Option.Players[0]);
    }

    [Fact]
    public void Lexicographic_weights_make_every_minus_level_outweigh_all_milder_ones()
    {
        double[] scores = [.. Enumerable.Repeat(new double[] { 2, 1, 0, -1, -2 }, 13).SelectMany(x => x).Take(64)];
        var w = AdviceModes.Lexicographic(scores);

        Assert.Equal(2, w(2));
        Assert.Equal(0, w(0));
        Assert.Equal(-17, w(-1));                        // > 8 games × "+"
        Assert.Equal(-153, w(-2));                       // > 8 × "0/-" plus 8 × "+"
    }

    [Theory]
    [InlineData("safe", AdviceMode.Safe)]
    [InlineData("Optimal", AdviceMode.Optimal)]
    [InlineData("avoidminus", AdviceMode.AvoidMinus)]
    [InlineData("nash", null)]
    [InlineData("7", null)]
    public void Modes_parse_by_name(string text, AdviceMode? mode) => Assert.Equal(mode, AdviceModes.Parse(text));

    [Fact]
    public void Pessimistic_solver_gives_the_guaranteed_value()
    {
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        double[,] m = { { 2, -1, 0 }, { -2, 1, 1 }, { 0, 0, -1 } };
        double Score(PlayerId o, PlayerId p) => m[own.IndexOf(o), opp.IndexOf(p)];

        Assert.Equal(0, new GameTreeAdvisor(new PessimisticSolver()).Advise(PairingState.Start(own, opp), Score).Expected, 6);
        Assert.Equal(0.4, AdviceModes.Create(AdviceMode.Optimal).Advise(PairingState.Start(own, opp), Score).Expected, 6);
    }
}

public class OutcomeTests
{
    private static (List<PlayerId>, List<PlayerId>, Func<PlayerId, PlayerId, double>) Random(int n, int seed)
    {
        var rnd = new Random(seed);
        var own = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var table = own.SelectMany(o => opp.Select(p => (o, p))).ToDictionary(k => k, _ => (double)rnd.Next(-2, 3));
        return (own, opp, (o, p) => table[(o, p)]);
    }

    [Theory]
    [InlineData(5, 3)]
    [InlineData(5, 8)]
    [InlineData(8, 42)]
    public void Final_mean_of_a_played_option_is_the_game_value(int n, int seed)
    {
        var (own, opp, score) = Random(n, seed);
        var advice = AdviceModes.Create(AdviceMode.Optimal).Advise(PairingState.Start(own, opp), score);

        foreach (var pick in advice.TopPicks.Where(p => p.Option.Probability > 1e-6))
            Assert.Equal(advice.Expected, pick.Final.Mean, 5);
        Assert.All(advice.TopPicks, p =>
        {
            Assert.InRange(p.Final.Probability, 0, 1 + 1e-9);
            Assert.InRange(p.ThisRound.Probability, 0, 1 + 1e-9);
            Assert.Equal(p.Option.Expected, p.Final.Mean, 5); // mean against their strategy = option value
        });
    }

    [Fact]
    public void Readme_example_outcomes()
    {
        double[,] m = { { 2, -1, 0 }, { -2, 1, 1 }, { 0, 0, -1 } };
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        double Score(PlayerId o, PlayerId p) => m[own.IndexOf(o), opp.IndexOf(p)];

        var ben = AdviceModes.Create(AdviceMode.Optimal).Advise(PairingState.Start(own, opp), Score).TopPicks[0];

        Assert.Equal(own[1], ben.Option.Players[0]);
        Assert.Equal(0.4, ben.Final.Mean, 6);
        Assert.Equal(ben.Final.Value, ben.ThisRound.Value, 6); // 3v3: the only round is the whole pairing
    }

    [Fact]
    public void Weighted_mode_reports_real_points()
    {
        var (own, opp, score) = Random(5, 13);
        var real = AdviceModes.Create(AdviceMode.AvoidMinus).Advise(PairingState.Start(own, opp), score);

        // all reported totals must be reachable sums of real ratings (integers here), never weighted (x.5 / x.0 with 1.5 factors)
        Assert.All(real.TopPicks, p =>
        {
            Assert.Equal(Math.Round(p.Final.Value), p.Final.Value, 6);
            Assert.Equal(Math.Round(p.ThisRound.Value), p.ThisRound.Value, 6);
            Assert.Equal(p.Games.Sum(g => g.Score), p.Total, 6);
        });
    }
}

public class MinusFactorTests
{
    [Theory]
    [InlineData(-2, 1.5)]
    [InlineData(-1, 1.25)]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    public void Minus_counts_graduated(double score, double factor) =>
        Assert.Equal(factor, AdviceModes.MinusFactor(score), 9);
}

public class AdviceSessionTests
{
    private static (List<PlayerId>, List<PlayerId>, Func<PlayerId, PlayerId, double>) Random(int n, int seed)
    {
        var rnd = new Random(seed);
        var own = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, n).Select(_ => PlayerId.New()).ToList();
        var table = own.SelectMany(o => opp.Select(p => (o, p))).ToDictionary(k => k, _ => (double)rnd.Next(-2, 3));
        return (own, opp, (o, p) => table[(o, p)]);
    }

    private static void SameAdvice(PairingAdvice a, PairingAdvice b)
    {
        Assert.Equal(a.Expected, b.Expected, 9);
        Assert.Equal(a.Own.Select(o => o.Players), b.Own.Select(o => o.Players));
        Assert.Equal(a.Own.Select(o => Math.Round(o.Probability, 9)), b.Own.Select(o => Math.Round(o.Probability, 9)));
        Assert.Equal(a.TopPicks.Select(p => (p.Final.Value, Math.Round(p.Final.Probability, 9))),
            b.TopPicks.Select(p => (p.Final.Value, Math.Round(p.Final.Probability, 9))));
    }

    [Theory]
    [InlineData(AdviceMode.Optimal)]
    [InlineData(AdviceMode.AvoidMinus)]
    [InlineData(AdviceMode.Safe)]
    public void Precomputed_round_values_give_identical_advice(AdviceMode mode)
    {
        var (own, opp, score) = Random(8, 5);
        var advisor = AdviceModes.Create(mode);
        var values = advisor.Start(own, opp, score).ExportRoundValues();
        var state = PairingState.Start(own, opp);

        SameAdvice(advisor.Start(own, opp, score).Advise(state), advisor.Start(own, opp, score, values).Advise(state));
    }

    [Fact]
    public void Session_over_full_roster_matches_one_off_advice_mid_pairing()
    {
        var (own, opp, score) = Random(5, 9);
        var advisor = AdviceModes.Create(AdviceMode.Optimal);
        var state = PairingState.Start(own, opp)
            .Apply(new DefendersMove(own[0], opp[0]))
            .Apply(new AttackersMove(own[1], own[2], opp[1], opp[2]))
            .Apply(new ChoicesMove(opp[1], own[1]));      // round 2 starts with 3 players

        var session = advisor.Start(own, opp, score, advisor.Start(own, opp, score).ExportRoundValues());

        SameAdvice(advisor.Advise(state, score), session.Advise(state));
    }

    [Fact]
    public void Exported_values_are_compact()
    {
        var (own, opp, score) = Random(8, 3);
        var values = AdviceModes.Create(AdviceMode.Optimal).Start(own, opp, score).ExportRoundValues();

        Assert.InRange(values.Values.Count, 1, 1 + 784 + 4900); // round starts with 8, 6 and 4 players
    }

    [Fact]
    public void Session_replaces_moves_after_replay()
    {
        var own = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var opp = Enumerable.Range(0, 3).Select(_ => PlayerId.New()).ToList();
        var session = PairingSession.Start(PreparationId.New(), ParticipantId.New(), own, opp);

        Assert.True(session.TryReplaceMoves(
            [new DefendersMove(own[0], opp[0]), new AttackersMove(own[1], own[2], opp[1], opp[2])], basedOn: 0));
        Assert.Equal(PairingStep.Choices, session.State.Step);

        Assert.Throws<DomainException>(() => session.TryReplaceMoves([new ChoicesMove(opp[0], own[0])], session.Revision));
        Assert.Equal(2, session.Moves.Count); // invalid list leaves the session untouched
    }
}
