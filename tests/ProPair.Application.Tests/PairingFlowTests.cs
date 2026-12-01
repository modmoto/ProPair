using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Pairing.Records;

namespace ProPair.Application.Tests;

public class PairingFlowTests
{
    private readonly InMemoryStore _store = new();

    private async Task<(PreparationRef Edit, PreparationRef Guest, string Opp, MatrixView View)> SetUpAsync()
    {
        var tournament = (await new ImportTournament(new FakeTournamentSource(), _store, new FixedClock()).ExecuteAsync("demo-trio-2026"))!;
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var prep = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var getMatrix = new GetMatrix(_store, _store, _store, new FixedClock());
        // own[0] wins every game: defending with him guarantees +2
        var setRating = new SetRating(getMatrix, _store, new FixedClock());
        foreach (var o in opp.Roster)
            await setRating.ExecuteAsync(prep.Edit, opp.Slug, new CellKey(own.Roster[0].Id, o.Id), "plus", "Captain");
        return (prep.Edit, prep.Guest, opp.Slug, await getMatrix.ExecuteAsync(prep.Edit, opp.Slug));
    }

    private GetPairing GetPairing => new(new GetMatrix(_store, _store, _store, new FixedClock()), _store, new DefaultPairingAdvisorProvider());

    [Fact]
    public async Task Pairing_runs_to_the_end_with_recommendations()
    {
        var (edit, _, oppId, view) = await SetUpAsync();
        var play = new PlayPairingMove(GetPairing, _store, _store.Recorder);
        var own = view.Own.Roster.Select(p => p.Id).ToList();
        var opp = view.Opponent.Roster.Select(p => p.Id).ToList();

        var withoutAdvice = await GetPairing.ExecuteAsync(edit, oppId);
        Assert.Null(withoutAdvice.Advice); // advice only on request

        var start = await GetPairing.ExecuteAsync(edit, oppId, AdviceMode.Optimal);
        Assert.Equal(2, start.Advice!.Expected, 6);
        Assert.Equal(3, start.Advice.Own.Count);
        Assert.Equal(6, start.UnratedCells);

        var avoid = await GetPairing.ExecuteAsync(edit, oppId, AdviceMode.AvoidMinus);
        Assert.Equal(AdviceMode.AvoidMinus, avoid.Mode);
        Assert.Equal(0, avoid.FixedScore); // standings never weighted

        await play.ExecuteAsync(edit, oppId, new DefendersMove(own[0], opp[0]));
        await play.ExecuteAsync(edit, oppId, new AttackersMove(own[1], own[2], opp[1], opp[2]));
        var done = await play.ExecuteAsync(edit, oppId, new ChoicesMove(opp[1], own[1]));

        Assert.Equal(PairingStep.Done, done.Session.State.Step);
        Assert.Equal(3, done.Session.State.Games.Count);
        Assert.Equal(2, done.FixedScore);

        var undone = await new UndoPairingMove(GetPairing, _store).ExecuteAsync(edit, oppId);
        Assert.Equal(PairingStep.Choices, undone.Session.State.Step);

        var restarted = await new RestartPairing(GetPairing, _store).ExecuteAsync(edit, oppId);
        Assert.Empty(restarted.Session.Moves);
    }

    [Fact]
    public async Task Only_finished_real_pairings_are_recorded_once_per_run()
    {
        var (edit, _, oppId, view) = await SetUpAsync();
        var sync = new SyncPairingMoves(GetPairing, _store, _store.Recorder);
        var own = view.Own.Roster.Select(p => p.Id).ToList();
        var opp = view.Opponent.Roster.Select(p => p.Id).ToList();
        PairingMove[] moves =
        [
            new DefendersMove(own[0], opp[0]),
            new AttackersMove(own[1], own[2], opp[1], opp[2]),
            new ChoicesMove(opp[1], own[1]),
        ];

        await sync.ExecuteAsync(edit, oppId, moves.Take(2).ToList(), hintsShown: true);
        Assert.Empty(_store.Records); // half played

        await sync.ExecuteAsync(edit, oppId, moves);
        var record = Assert.Single(_store.Records);
        Assert.False(record.IsPractice);
        Assert.Equal(PairingKind.Live, record.Kind);
        Assert.Equal(moves, record.Moves);
        Assert.True(record.Own.HintsShown);
        Assert.Equal(3, record.Own.Ratings.Count);
        Assert.Empty(record.Opponent.Ratings);

        // a corrected last step is the same pairing
        await sync.ExecuteAsync(edit, oppId, [moves[0], moves[1], new ChoicesMove(opp[2], own[2])]);
        record = Assert.Single(_store.Records);
        Assert.Equal(new ChoicesMove(opp[2], own[2]), record.Moves[2]);

        // everything taken back and entered again: another pairing
        await sync.ExecuteAsync(edit, oppId, []);
        await sync.ExecuteAsync(edit, oppId, moves);
        Assert.Equal(2, _store.Records.Count);
        Assert.False(_store.Records[1].Own.HintsShown);
    }

    private static PairingMove[] FullPairing(MatrixView view)
    {
        var own = view.Own.Roster.Select(p => p.Id).ToList();
        var opp = view.Opponent.Roster.Select(p => p.Id).ToList();
        return
        [
            new DefendersMove(own[0], opp[0]),
            new AttackersMove(own[1], own[2], opp[1], opp[2]),
            new ChoicesMove(opp[1], own[1]),
        ];
    }

    private SyncPairingMoves Sync => new(GetPairing, _store, _store.Recorder);

    [Fact]
    public async Task A_guest_cannot_change_the_pairing_in_any_way()
    {
        var (edit, guest, oppId, view) = await SetUpAsync();
        var moves = FullPairing(view);
        await Sync.ExecuteAsync(edit, oppId, moves.Take(1).ToList());

        await Assert.ThrowsAsync<ForbiddenException>(() => Sync.ExecuteAsync(guest, oppId, []));
        await Assert.ThrowsAsync<ForbiddenException>(() => new UndoPairingMove(GetPairing, _store).ExecuteAsync(guest, oppId));
        await Assert.ThrowsAsync<ForbiddenException>(() => new RestartPairing(GetPairing, _store).ExecuteAsync(guest, oppId));

        Assert.Equal(moves.Take(1), (await GetPairing.ExecuteAsync(guest, oppId)).Session.Moves);
    }

    [Fact]
    public async Task A_removed_member_cannot_save_moves_any_more()
    {
        var (edit, _, oppId, view) = await SetUpAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub-2", "Anna");
        var preparation = view.Preparation;
        preparation.Join(user.Id, new FixedClock().Now);
        var member = edit with { Key = null, Caller = user };
        await Sync.ExecuteAsync(member, oppId, FullPairing(view).Take(1).ToList());

        await new RemoveMember(_store, _store, new FixedClock()).ExecuteAsync(edit, user.Id);

        await Assert.ThrowsAsync<ForbiddenException>(() => Sync.ExecuteAsync(member, oppId, FullPairing(view)));
        Assert.Single((await GetPairing.ExecuteAsync(edit, oppId)).Session.Moves);
    }

    [Fact]
    public async Task An_illegal_move_list_is_refused_as_a_whole()
    {
        var (edit, _, oppId, view) = await SetUpAsync();
        var moves = FullPairing(view);
        await Sync.ExecuteAsync(edit, oppId, moves.Take(2).ToList());

        await Assert.ThrowsAsync<DomainException>(() => Sync.ExecuteAsync(edit, oppId, [moves[0], moves[2]]));

        Assert.Equal(moves.Take(2), (await GetPairing.ExecuteAsync(edit, oppId)).Session.Moves);
    }

    [Fact]
    public async Task The_list_sent_last_replaces_what_another_device_entered()
    {
        var (edit, _, oppId, view) = await SetUpAsync();
        var moves = FullPairing(view);
        await Sync.ExecuteAsync(edit, oppId, moves.Take(2).ToList());

        await Sync.ExecuteAsync(edit, oppId, moves.Take(1).ToList());

        Assert.Equal(moves.Take(1), (await GetPairing.ExecuteAsync(edit, oppId)).Session.Moves);
    }

    [Fact]
    public async Task Read_link_can_watch_but_not_play()
    {
        var (_, read, oppId, view) = await SetUpAsync();

        var watched = await GetPairing.ExecuteAsync(read, oppId);
        Assert.Equal(PairingStep.Defenders, watched.Session.State.Step);

        await Assert.ThrowsAsync<ForbiddenException>(() => new PlayPairingMove(GetPairing, _store, _store.Recorder).ExecuteAsync(read, oppId,
            new DefendersMove(view.Own.Roster[0].Id, view.Opponent.Roster[0].Id)));
    }
}
