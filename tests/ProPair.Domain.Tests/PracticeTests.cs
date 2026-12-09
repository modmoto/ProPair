using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Practice;

namespace ProPair.Domain.Tests;

public class PracticeTests
{
    private static (PracticeGame Game, List<PlayerId> Own, List<PlayerId> Opp, int[,] Ours) Setup(int seed, double noise = PracticeMatrix.DefaultNoise)
    {
        var (own, opp) = PracticeTeams.Create(seed);
        var ownIds = own.Roster.Select(p => p.Id).ToList();
        var oppIds = opp.Roster.Select(p => p.Id).ToList();
        var rnd = new Random(seed);
        var ours = PracticeMatrix.Random(8, 5, rnd);
        var theirs = PracticeMatrix.AsSeenByOpponent(ours, 5, noise, rnd);
        double Score(int level) => 2 - level; // + = 2 … - = −2
        var game = new PracticeGame(ownIds, oppIds,
            (o, p) => Score(ours[ownIds.IndexOf(o), oppIds.IndexOf(p)]),
            (p, o) => -Score(theirs[ownIds.IndexOf(o), oppIds.IndexOf(p)]));
        return (game, ownIds, oppIds, ours);
    }

    /// <summary>Plays a whole pairing with simple picks: first free player(s), first of their attackers.</summary>
    private static List<IReadOnlyList<PlayerId>> PlaySimply(PracticeGame game)
    {
        var picks = new List<IReadOnlyList<PlayerId>>();
        while (true)
        {
            var (s, _) = game.Replay(picks);
            if (s.Step == PairingStep.Done) return picks;
            picks.Add(s.Step switch
            {
                PairingStep.Defenders => [s.RemainingOwn[0]],
                PairingStep.Attackers => s.RemainingOwn.Where(p => p != s.OwnDefender).Take(2).ToList(),
                _ => [s.OpponentAttackers[0]],
            });
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void Perfect_is_at_least_the_score_and_the_losses_add_up(int seed)
    {
        var (game, _, _, _) = Setup(seed);
        var picks = PlaySimply(game);

        var result = game.Evaluate(picks);

        Assert.Equal(9, picks.Count);                 // 8 players: 3 rounds × 3 steps
        Assert.True(result.Perfect >= result.Score - 1e-9);
        Assert.Equal(result.Perfect - result.Score, result.Decisions.Sum(d => d.Loss), 6);
        Assert.All(result.Decisions, d => Assert.True(d.Loss >= 0));
        Assert.All(result.Decisions.Where(d => d.Loss == 0), d => Assert.Equal(d.Ours, d.Best));
    }

    [Fact]
    public void Playing_the_best_moves_reaches_perfect()
    {
        var (game, _, _, _) = Setup(3);
        var picks = PlaySimply(game);
        var perfect = game.Evaluate(picks).Perfect;

        // follow the best move step by step
        var best = new List<IReadOnlyList<PlayerId>>();
        while (best.Count < 9)
        {
            var completed = best.ToList();
            while (game.Replay(completed).State.Step != PairingStep.Done)
            {
                var (s, _) = game.Replay(completed);
                completed.Add(s.Step switch
                {
                    PairingStep.Defenders => [s.RemainingOwn[0]],
                    PairingStep.Attackers => s.RemainingOwn.Where(p => p != s.OwnDefender).Take(2).ToList(),
                    _ => [s.OpponentAttackers[0]],
                });
            }
            best.Add(game.Evaluate(completed).Decisions[best.Count].Best);
        }

        var result = game.Evaluate(best);
        Assert.Equal(perfect, result.Score, 6);
        Assert.All(result.Decisions, d => Assert.Equal(0, d.Loss, 9));
    }

    [Fact]
    public void Hints_give_every_strategy_a_legal_move_for_the_next_or_every_step()
    {
        var (game, _, _, _) = Setup(6);
        var picks = PlaySimply(game);

        var next = game.Hints(picks.Take(4).ToList(), everyStep: false);
        Assert.Equal(PracticeGame.HintModes.Length, next.Count);
        Assert.All(next, h => Assert.Equal(4, h.StepIndex));
        var state = game.Replay(picks.Take(4).ToList()).State;            // step 5 = round 2, attackers
        Assert.All(next, h => Assert.Equal(2, h.Players.Count));
        Assert.All(next, h => Assert.All(h.Players, p => Assert.Contains(p, state.RemainingOwn)));

        var all = game.Hints(picks, everyStep: true);
        Assert.Equal(9 * PracticeGame.HintModes.Length, all.Count);      // finished: no hint for "done"
    }

    [Fact]
    public void Replay_is_deterministic_and_checks_the_picks()
    {
        var (game, own, _, _) = Setup(5);
        var picks = PlaySimply(game);
        var (_, a) = game.Replay(picks);
        var (_, b) = Setup(5).Game.Replay(picks);

        Assert.Equal(a.Select(s => s.Theirs), b.Select(s => s.Theirs)); // same seed, same opponent
        Assert.Throws<DomainException>(() => game.Replay([[own[0], own[1]]]));   // defender step needs one player
    }

    [Fact]
    public void Opponent_misjudges_only_middle_levels_by_one()
    {
        var rnd = new Random(2);
        var ours = PracticeMatrix.Random(8, 5, rnd);
        var theirs = PracticeMatrix.AsSeenByOpponent(ours, 5, 1.0, rnd);

        for (var i = 0; i < 8; i++)
        for (var j = 0; j < 8; j++)
        {
            if (ours[i, j] is 0 or 4) Assert.Equal(ours[i, j], theirs[i, j]);   // + and - seen alike
            else
            {
                Assert.Equal(1, Math.Abs(ours[i, j] - theirs[i, j]));          // noise 1: every middle cell moves
                Assert.InRange(theirs[i, j], 1, 3);
            }
        }
    }

    [Fact]
    public void Random_matrices_lean_our_way_but_not_always()
    {
        var rnd = new Random(1);
        var sums = Enumerable.Range(0, 2000)
            .Select(_ => PracticeMatrix.Random(8, 5, rnd).Cast<int>().Sum(level => 2 - level)) // + = 2 … - = −2
            .ToList();

        Assert.InRange(sums.Average(), 5.0, 9.0);                    // about +7 over 64 games
        Assert.InRange(sums.Count(s => s > 0) / 2000.0, 0.70, 0.85); // mostly positive
        Assert.Contains(sums, s => s < 0);
    }

    [Theory]
    [InlineData(PracticeLevel.Easy, 0.15, 0.25)]
    [InlineData(PracticeLevel.Medium, 0.25, 0.35)]
    [InlineData(PracticeLevel.Hard, 0.40, 0.50)]
    public void Levels_set_the_share_of_bad_matchups_but_keep_every_kind(PracticeLevel level, double min, double max)
    {
        var rnd = new Random(3);
        var cells = Enumerable.Range(0, 400).SelectMany(_ => PracticeMatrix.Random(8, 5, rnd, level).Cast<int>()).ToList();

        Assert.InRange(cells.Count(c => c >= 3) / (double)cells.Count, min, max); // 0/- and -
        Assert.All(Enumerable.Range(0, 5), l => Assert.Contains(l, cells));        // green, middle and bad all appear
    }

    [Fact]
    public void Harder_levels_bring_less()
    {
        double Average(PracticeLevel level)
        {
            var rnd = new Random(5);
            return Enumerable.Range(0, 300).Average(_ => PracticeMatrix.Random(8, 5, rnd, level).Cast<int>().Average(c => 2 - c));
        }

        Assert.True(Average(PracticeLevel.Easy) > Average(PracticeLevel.Medium));
        Assert.True(Average(PracticeLevel.Medium) > Average(PracticeLevel.Hard));
    }

    [Fact]
    public void Random_teams_are_the_same_for_the_same_seed()
    {
        var a = PracticeTeams.Create(9);
        var b = PracticeTeams.Create(9);
        Assert.Equal(a.Own.Roster.Select(p => p.Id), b.Own.Roster.Select(p => p.Id));
        Assert.Equal(a.Opponent.Roster.Select(p => p.ArmyId), b.Opponent.Roster.Select(p => p.ArmyId));
    }
}
