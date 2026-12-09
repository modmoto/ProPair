using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Pairing.Practice;
using ProPair.Domain.Pairing.Records;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

public class PracticeFlowTests
{
    private readonly InMemoryStore _store = new();

    [Fact]
    public async Task Fully_rated_matrices_of_my_teams_can_be_practised_to_the_end()
    {
        var user = await new SignInUser(_store).ExecuteAsync("sub-1", "Simon");
        var tournament = (await new ImportTournament(new FakeTournamentSource(), _store, new FixedClock()).ExecuteAsync("demo-trio-2026"))!;
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var started = await new StartPreparation(_store, _store, _store, _store, new FixedClock()).ExecuteAsync(tournament.Id, own.Id, user);
        var at = new PreparationRef(tournament.Slug, started.Own.Slug, null, user);
        var getMatrix = new GetMatrix(_store, _store, _store, new FixedClock());
        var rate = new SetRating(getMatrix, _store, new FixedClock());

        var list = new ListPracticeMatrices(_store, _store, _store);
        Assert.Empty(await list.ExecuteAsync(user));                          // nothing rated yet

        string[] levels = ["plus", "zero", "minus"];
        for (var i = 0; i < own.Roster.Count; i++)
        for (var j = 0; j < opp.Roster.Count; j++)
            await rate.ExecuteAsync(at, opp.Slug, new CellKey(own.Roster[i].Id, opp.Roster[j].Id), levels[(i + j) % 3], "Simon");

        var ready = Assert.Single(await list.ExecuteAsync(user));
        Assert.Equal(opp.Slug, ready.Opponent.Slug);

        var play = new PlayPractice(getMatrix, _store.Recorder);
        var picks = new List<IReadOnlyList<PlayerId>>();
        var view = await play.FromMatrixAsync(at, opp.Slug, seed: 4, picks);
        while (view.State.Step != PairingStep.Done)
        {
            var s = view.State;
            picks.Add(s.Step switch
            {
                PairingStep.Defenders => [s.RemainingOwn[0]],
                PairingStep.Attackers => s.RemainingOwn.Where(p => p != s.OwnDefender).Take(2).ToList(),
                _ => [s.OpponentAttackers[0]],
            });
            view = await play.FromMatrixAsync(at, opp.Slug, seed: 4, picks);
            Assert.Equal(picks.Count, view.Steps.Count);
            if (view.State.Step != PairingStep.Done) Assert.Empty(_store.Records); // half played runs are not kept
        }
        await play.FromMatrixAsync(at, opp.Slug, seed: 4, picks); // asked again: still one record

        var record = Assert.Single(_store.Records);
        Assert.True(record.IsPractice);
        Assert.Equal(PairingKind.PracticeMatrix, record.Kind);
        Assert.Equal(user.Id, record.Own.User);
        Assert.False(record.Own.HintsShown);
        Assert.Equal(9, record.Own.Ratings.Count);
        Assert.Equal(9, record.Opponent.Ratings.Count);
        Assert.Equal(picks.Count, record.Moves.Count);

        await play.FromMatrixAsync(at, opp.Slug, seed: 4, picks, hints: true); // replayed with hints
        Assert.Equal(2, _store.Records.Count);

        var result = Assert.IsType<Domain.Pairing.Practice.PracticeResult>(view.Result);
        Assert.True(result.Perfect >= result.Score);
        Assert.Equal(3, view.State.Games.Count);
    }

    [Fact]
    public async Task Finished_practice_pairings_are_exported_with_the_strategies_picks()
    {
        var play = new PlayPractice(new GetMatrix(_store, _store, _store, new FixedClock()), _store.Recorder);
        var anna = UserId.New();
        var ben = UserId.New();
        // 8 v 8: Anna follows the "Avoid minus" hint at every step, Ben takes the first legal pick
        var followed = await PlayToEndAsync(play, seed: 7, anna, hints: true);
        await PlayToEndAsync(play, seed: 8, ben, hints: false);

        var export = await new ExportPracticePairings(_store).ExecuteAsync();

        Assert.Equal(2, export.Count);
        Assert.Equal([1, 2], export.Select(e => e.Captain!.Value).Order());
        var mine = export.Single(e => e.Record.Own.User == anna);
        Assert.Equal(followed.Steps.Count, mine.Decisions.Count);
        Assert.Equal(8, mine.Record.Games.Count);
        foreach (var (decision, step) in mine.Decisions.Zip(followed.Steps))
        {
            Assert.Equal(step.Step, decision.Step);
            Assert.Equal(step.Ours, decision.Pick);
            Assert.Equal(step.Theirs, decision.OpponentPick);
            Assert.Equal(PracticeGame.HintModes, decision.Strategies.Select(s => s.Mode));
            // the same picks the practice pairing showed as hints
            foreach (var strategy in decision.Strategies)
            {
                var index = mine.Decisions.ToList().IndexOf(decision);
                Assert.Equal(followed.Hints.Single(h => h.StepIndex == index && h.Mode == strategy.Mode).Players, strategy.Pick);
                Assert.Contains(strategy.Top, top => top.SequenceEqual(strategy.Pick));
            }
            Assert.Equal(decision.Strategies.Single(s => s.Mode == AdviceMode.AvoidMinus).Pick, decision.Pick);
        }
    }

    private static async Task<PracticeView> PlayToEndAsync(PlayPractice play, int seed, UserId user, bool hints)
    {
        var picks = new List<IReadOnlyList<PlayerId>>();
        var view = await play.RandomAsync(seed, picks, hints, user);
        while (view.State.Step != PairingStep.Done)
        {
            var s = view.State;
            picks.Add(hints
                ? view.Hints.Single(h => h.StepIndex == picks.Count && h.Mode == AdviceMode.AvoidMinus).Players
                : s.Step switch
                {
                    PairingStep.Defenders => [s.RemainingOwn[0]],
                    PairingStep.Attackers => s.RemainingOwn.Where(p => p != s.OwnDefender).Take(2).ToList(),
                    _ => [s.OpponentAttackers[0]],
                });
            view = await play.RandomAsync(seed, picks, hints, user);
        }
        return view;
    }

    [Theory]
    [InlineData(3, PracticeLevel.Easy)]
    [InlineData(5, PracticeLevel.Medium)]
    [InlineData(8, PracticeLevel.Hard)]
    public async Task Random_practice_has_the_chosen_size_and_can_be_played_to_the_end(int players, PracticeLevel level)
    {
        var play = new PlayPractice(new GetMatrix(_store, _store, _store, new FixedClock()), _store.Recorder);
        var view = await play.RandomAsync(7, [], players: players, level: level);
        Assert.Equal(players, view.Own.Roster.Count);
        Assert.Equal(players, view.Opponent.Roster.Count);

        var picks = new List<IReadOnlyList<PlayerId>>();
        while (view.State.Step != PairingStep.Done)
        {
            var s = view.State;
            picks.Add(s.Step switch
            {
                PairingStep.Defenders => [s.RemainingOwn[0]],
                PairingStep.Attackers => s.RemainingOwn.Where(p => p != s.OwnDefender).Take(2).ToList(),
                _ => [s.OpponentAttackers[0]],
            });
            view = await play.RandomAsync(7, picks, players: players, level: level);
        }
        Assert.NotNull(view.Result);
    }

    [Fact]
    public async Task Random_practice_refuses_other_sizes()
    {
        var play = new PlayPractice(new GetMatrix(_store, _store, _store, new FixedClock()), _store.Recorder);
        await Assert.ThrowsAsync<DomainException>(() => play.RandomAsync(1, [], players: 4));
    }

    [Fact]
    public async Task Random_practice_gives_the_same_matrix_for_the_same_seed()
    {
        var play = new PlayPractice(new GetMatrix(_store, _store, _store, new FixedClock()), _store.Recorder);
        var a = await play.RandomAsync(11, []);
        var b = await play.RandomAsync(11, []);

        Assert.Equal(a.Ours.Cast<int>(), b.Ours.Cast<int>());
        Assert.Equal(a.Theirs.Cast<int>(), b.Theirs.Cast<int>());
        Assert.Equal(8, a.Own.Roster.Count);
        Assert.Null(a.Result);
    }
}
