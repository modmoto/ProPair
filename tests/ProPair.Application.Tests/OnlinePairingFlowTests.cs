using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Online;
using ProPair.Domain.Pairing.Records;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

public class OnlinePairingFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly MovingClock _clock = new();
    private readonly InMemoryPresence _presence;
    private readonly OnlinePairings _online;

    public OnlinePairingFlowTests()
    {
        _presence = new InMemoryPresence(_clock);
        _online = new OnlinePairings(_store, _store, _presence, _clock,
            new OnlineResults(_store, _store, _store, _store, _clock), _store);
    }

    private sealed class MovingClock : IClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    }

    private GetMatrix GetMatrix => new(_store, _store, _store, _clock);
    private HostOnlinePairing Host => new(GetMatrix, _store, _online, _presence);
    private GuestOnlinePairing Guest => new(_store, _store, _store, _online, DemoTeam, _clock);
    private OpenDemo Demo => new(new FakeTournamentSource(), _store, _clock);
    private OpenDemoTeam DemoTeam => new(Demo, new DemoSeed(_store, _store, _store, _clock));

    private async Task<(Tournament Tournament, TestPreparation Prep, string Opp)> SetUpAsync()
    {
        var tournament = (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        return (tournament, prep, tournament.Participants[1].Slug);
    }

    [Fact]
    public async Task Creating_the_link_again_gives_the_same_pairing()
    {
        var (_, prep, opp) = await SetUpAsync();

        var first = await Host.CreateAsync(prep.Edit, opp);
        var second = await Host.CreateAsync(prep.Edit, opp);

        Assert.Equal(first.Pairing.InviteCode, second.Pairing.InviteCode);
        await Assert.ThrowsAsync<ForbiddenException>(() => Host.CreateAsync(prep.Guest, opp));
    }

    [Fact]
    public async Task The_guest_joins_by_code_and_never_sees_the_hosts_pick()
    {
        var (_, prep, opp) = await SetUpAsync();
        var host = await Host.CreateAsync(prep.Edit, opp);
        var code = host.Pairing.InviteCode.Value;
        Assert.Equal(OpponentConnection.Waiting, host.Connection);

        var joined = await Guest.JoinAsync(code.ToUpperInvariant(), null, null, null);
        Assert.Equal(host.Opponent.Id, joined.View.Own.Id);
        Assert.Null(joined.View.Pairing.GuestPreparationId); // the code opens nothing of their preparation
        Assert.Equal(OpponentConnection.Joined, joined.View.Connection);
        Assert.Equal(OpponentConnection.Joined, (await Host.GetAsync(prep.Edit, opp)).Connection);

        var run = host.Pairing.RunId;
        await Host.LockInAsync(prep.Edit, opp, run, 0, [host.Own.Roster[0].Id]);
        var seen = await Guest.GetAsync(code, joined.SeatKey);
        Assert.Empty(seen.Pairing.Moves);
        Assert.Null(seen.Pairing.PickOf(seen.Side));
        Assert.NotNull(seen.Pairing.PickOf(seen.Other)); // locked – the DTO only ever says that much

        var after = await Guest.LockInAsync(code, joined.SeatKey, run, 0, [joined.View.Own.Roster[1].Id]);
        Assert.Equal(new DefendersMove(joined.View.Own.Roster[1].Id, host.Own.Roster[0].Id),
            Assert.Single(after.Pairing.MovesFor(PairingSide.Guest)));
    }

    [Fact]
    public async Task Only_the_seat_holder_gets_in()
    {
        var (_, prep, opp) = await SetUpAsync();
        var code = (await Host.CreateAsync(prep.Edit, opp)).Pairing.InviteCode.Value;
        var joined = await Guest.JoinAsync(code, null, null, null);

        await Assert.ThrowsAsync<ForbiddenException>(() => Guest.GetAsync(code, null));
        await Assert.ThrowsAsync<ForbiddenException>(() => Guest.GetAsync(code, "guess"));
        await Assert.ThrowsAsync<DomainException>(() => Guest.JoinAsync(code, null, null, null));

        var reset = await Host.ResetSeatAsync(prep.Edit, opp);
        await Assert.ThrowsAsync<ForbiddenException>(() => Guest.GetAsync(code, joined.SeatKey)); // old link is dead
        await Guest.JoinAsync(reset.Pairing.InviteCode.Value, null, null, null);
    }

    [Fact]
    public async Task The_host_sees_who_claimed_the_link()
    {
        var (_, prep, opp) = await SetUpAsync();
        var host = await Host.CreateAsync(prep.Edit, opp);
        var code = host.Pairing.InviteCode.Value;
        var user = await new SignInUser(_store).ExecuteAsync("sub-2", "Franz");
        Assert.Null(host.Claim);
        Assert.False((await Guest.InviteAsync(code)).SeatTaken);

        var joined = await Guest.JoinAsync(code, null, null, null);
        Assert.Null(joined.View.Claim); // the host's business only
        Assert.Equal(new SeatClaim(null), (await Host.GetAsync(prep.Edit, opp)).Claim);

        await Guest.JoinAsync(code, joined.SeatKey, null, user); // signed in afterwards
        Assert.Equal(new SeatClaim("Franz"), (await Host.GetAsync(prep.Edit, opp)).Claim);
        Assert.True((await Guest.InviteAsync(code, user)).YourSeat);
        Assert.False((await Guest.InviteAsync(code)).YourSeat);

        Assert.Null((await Host.ResetSeatAsync(prep.Edit, opp)).Claim);
    }

    [Fact]
    public async Task A_team_member_cannot_take_the_seat_of_their_own_invite()
    {
        var (tournament, _, _) = await SetUpAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub-1", "Simon");
        var started = await new StartPreparation(_store, _store, _store, _store, _clock)
            .ExecuteAsync(tournament.Id, tournament.Participants[2].Id, user);
        var at = new PreparationRef(tournament.Slug, started.Own.Slug, null, user);
        var host = await Host.CreateAsync(at, tournament.Participants[1].Slug);

        await Assert.ThrowsAsync<DomainException>(() => Guest.JoinAsync(host.Pairing.InviteCode.Value, null, null, user));
        Assert.False(host.Pairing.IsSeatTaken);
    }

    [Fact]
    public async Task The_invite_tells_a_member_of_the_inviting_team_that_it_is_their_own()
    {
        var (_, prep, opp) = await SetUpAsync();
        var code = (await Host.CreateAsync(prep.Edit, opp)).Pairing.InviteCode.Value;
        var stranger = await new SignInUser(_store).ExecuteAsync("sub-2", "Franz");

        Assert.True((await Guest.InviteAsync(code, prep.Captain)).OwnLink);
        Assert.False((await Guest.InviteAsync(code, stranger)).OwnLink);
        Assert.False((await Guest.InviteAsync(code)).OwnLink);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task In_the_demo_the_result_reaches_the_invited_team_without_link_or_account(bool openedBefore)
    {
        var demo = await Demo.ExecuteAsync();
        var (germany, austria) = (demo.Participants[0], demo.Participants[1]);
        await DemoTeam.ExecuteAsync(germany.Id);
        if (openedBefore) await DemoTeam.ExecuteAsync(austria.Id);
        var at = new PreparationRef(demo.Slug, germany.Slug, null);
        var host = await Host.CreateAsync(at, austria.Slug);
        var code = host.Pairing.InviteCode.Value;
        var joined = await Guest.JoinAsync(code, null, null, null);

        var pairing = host.Pairing;
        while (pairing.State.Step != PairingStep.Done)
        {
            var step = pairing.Moves.Count;
            var ours = pairing.OptionsFor(PairingSide.Host);
            await Host.LockInAsync(at, austria.Slug, pairing.RunId, step, ours.Players.Take(ours.Count).ToList());
            var theirs = pairing.OptionsFor(PairingSide.Guest);
            await Guest.LockInAsync(code, joined.SeatKey, pairing.RunId, step, theirs.Players.Take(theirs.Count).ToList());
        }

        var copy = Assert.Single(await _store.ListByParticipantAsync(demo.Id, austria.Id));
        IPairingSessionRepository sessions = _store;
        var result = await sessions.FindAsync(copy.Id, germany.Id);
        Assert.Equal(pairing.MovesFor(PairingSide.Guest), result!.Moves);
        Assert.Empty(_store.Records); // demo pairings are not collected
    }

    [Fact]
    public async Task The_invited_teams_link_connects_its_preparation()
    {
        var (tournament, prep, opp) = await SetUpAsync();
        var theirs = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[1].Id);
        var code = (await Host.CreateAsync(prep.Edit, opp)).Pairing.InviteCode.Value;

        var simple = await Guest.JoinAsync(code, null, "not-their-link", null);
        Assert.Null(simple.View.Pairing.GuestPreparationId);

        var full = await Guest.JoinAsync(code, simple.SeatKey, theirs.Edit.Key, null);
        Assert.Equal(theirs.Preparation.Id, full.View.Pairing.GuestPreparationId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_finished_pairing_reaches_both_teams_and_is_recorded_once(bool guestHasPreparation)
    {
        var (tournament, prep, opp) = await SetUpAsync();
        var theirs = guestHasPreparation
            ? await TestPreparation.StartAsync(_store, tournament, tournament.Participants[1].Id)
            : null;
        var host = await Host.CreateAsync(prep.Edit, opp);
        var code = host.Pairing.InviteCode.Value;
        var joined = await Guest.JoinAsync(code, null, theirs?.Edit.Key, null);

        var pairing = host.Pairing;
        while (pairing.State.Step != PairingStep.Done)
        {
            Assert.Empty(_store.Records);
            var step = pairing.Moves.Count;
            var mine = pairing.OptionsFor(PairingSide.Host);
            await Host.LockInAsync(prep.Edit, opp, pairing.RunId, step, mine.Players.Take(mine.Count).ToList());
            var his = pairing.OptionsFor(PairingSide.Guest);
            await Guest.LockInAsync(code, joined.SeatKey, pairing.RunId, step, his.Players.Take(his.Count).ToList());
        }
        await Host.GetAsync(prep.Edit, opp); // polled again: still one record

        var record = Assert.Single(_store.Records);
        Assert.False(record.IsPractice);
        Assert.Equal(PairingKind.Online, record.Kind);
        Assert.Equal(pairing.Moves, record.Moves);
        Assert.Equal(guestHasPreparation ? theirs!.Preparation.Id : null, record.Opponent.Preparation);

        IPairingSessionRepository sessions = _store;
        var ours = await sessions.FindAsync(prep.Preparation.Id, tournament.Participants[1].Id);
        Assert.Equal(pairing.Moves, ours!.Moves);
        if (theirs is null) return;
        var mirrored = await sessions.FindAsync(theirs.Preparation.Id, tournament.Participants[0].Id);
        Assert.Equal(pairing.MovesFor(PairingSide.Guest), mirrored!.Moves);

        // opening their own pairing afterwards does not record it a second time
        var getPairing = new GetPairing(GetMatrix, _store, new DefaultPairingAdvisorProvider());
        var saved = await new SyncPairingMoves(getPairing, _store, _store.Recorder)
            .ExecuteAsync(theirs.Edit, tournament.Participants[0].Slug, mirrored.Moves.ToList(), mirrored.Revision);
        Assert.False(saved.Refused);
        Assert.Single(_store.Records);
    }

    /// <summary>Both sides lock in until the pairing is finished, always their first options.</summary>
    private async Task PlayToTheEndAsync(TestPreparation prep, string opp, string code, string seat)
    {
        var pairing = (await Host.GetAsync(prep.Edit, opp)).Pairing;
        while (pairing.State.Step != PairingStep.Done)
        {
            var step = pairing.Moves.Count;
            var ours = pairing.OptionsFor(PairingSide.Host);
            await Host.LockInAsync(prep.Edit, opp, pairing.RunId, step, ours.Players.Take(ours.Count).ToList());
            var theirs = pairing.OptionsFor(PairingSide.Guest);
            await Guest.LockInAsync(code, seat, pairing.RunId, step, theirs.Players.Take(theirs.Count).ToList());
        }
    }

    [Fact]
    public async Task A_new_link_lets_another_guest_continue_where_it_stopped()
    {
        var (_, prep, opp) = await SetUpAsync();
        var host = await Host.CreateAsync(prep.Edit, opp);
        var code = host.Pairing.InviteCode.Value;
        var first = await Guest.JoinAsync(code, null, null, null);
        await Host.LockInAsync(prep.Edit, opp, host.Pairing.RunId, 0, [host.Own.Roster[0].Id]);
        await Guest.LockInAsync(code, first.SeatKey, host.Pairing.RunId, 0, [first.View.Own.Roster[0].Id]);

        var reset = await Host.ResetSeatAsync(prep.Edit, opp);
        var second = await Guest.JoinAsync(reset.Pairing.InviteCode.Value, null, null, null);

        Assert.Single(second.View.Pairing.Moves);
        await PlayToTheEndAsync(prep, opp, reset.Pairing.InviteCode.Value, second.SeatKey);
        Assert.Equal(PairingStep.Done, second.View.Pairing.State.Step);
    }

    [Fact]
    public async Task A_member_of_the_invited_team_connects_its_preparation_by_signing_in_even_after_the_end()
    {
        var (tournament, prep, opp) = await SetUpAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub-2", "Franz");
        var theirs = await new StartPreparation(_store, _store, _store, _store, _clock)
            .ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user);
        var code = (await Host.CreateAsync(prep.Edit, opp)).Pairing.InviteCode.Value;
        var joined = await Guest.JoinAsync(code, null, null, null);
        await PlayToTheEndAsync(prep, opp, code, joined.SeatKey);
        IPairingSessionRepository sessions = _store;
        Assert.Null(await sessions.FindAsync(theirs.Preparation.Id, tournament.Participants[0].Id));

        var signedIn = await Guest.JoinAsync(code, joined.SeatKey, null, user);

        Assert.Equal(theirs.Preparation.Id, signedIn.View.Pairing.GuestPreparationId);
        var delivered = await sessions.FindAsync(theirs.Preparation.Id, tournament.Participants[0].Id);
        Assert.Equal(signedIn.View.Pairing.MovesFor(PairingSide.Guest), delivered!.Moves);
        Assert.Single(_store.Records);
    }

    [Fact]
    public async Task The_result_replaces_a_running_live_pairing()
    {
        var (tournament, prep, opp) = await SetUpAsync();
        var host = await Host.CreateAsync(prep.Edit, opp);
        var code = host.Pairing.InviteCode.Value;
        var getPairing = new GetPairing(GetMatrix, _store, new DefaultPairingAdvisorProvider());
        await new PlayPairingMove(getPairing, _store, _store.Recorder).ExecuteAsync(prep.Edit, opp,
            new DefendersMove(host.Own.Roster[2].Id, host.Opponent.Roster[2].Id));

        var joined = await Guest.JoinAsync(code, null, null, null);
        await PlayToTheEndAsync(prep, opp, code, joined.SeatKey);

        var live = await getPairing.ExecuteAsync(prep.Edit, opp);
        Assert.Equal(host.Pairing.Moves, live.Session.Moves);
        Assert.True(live.Session.FromOnline);
    }

    [Fact]
    public async Task A_list_entered_before_the_result_took_over_is_refused()
    {
        var (_, prep, opp) = await SetUpAsync();
        var host = await Host.CreateAsync(prep.Edit, opp);
        var code = host.Pairing.InviteCode.Value;
        var getPairing = new GetPairing(GetMatrix, _store, new DefaultPairingAdvisorProvider());
        var before = (await getPairing.ExecuteAsync(prep.Edit, opp)).Session.Revision;

        var joined = await Guest.JoinAsync(code, null, null, null);
        await PlayToTheEndAsync(prep, opp, code, joined.SeatKey);
        var late = await new SyncPairingMoves(getPairing, _store, _store.Recorder).ExecuteAsync(prep.Edit, opp,
            [new DefendersMove(host.Own.Roster[2].Id, host.Opponent.Roster[2].Id)], before);

        Assert.True(late.Refused);
        Assert.Equal(host.Pairing.Moves, late.View.Session.Moves);
    }

    [Fact]
    public async Task Deleting_the_host_preparation_ends_the_pairing_for_the_guest()
    {
        var (_, prep, opp) = await SetUpAsync();
        var code = (await Host.CreateAsync(prep.Edit, opp)).Pairing.InviteCode.Value;
        var joined = await Guest.JoinAsync(code, null, null, null);

        await new DeletePreparation(_store, _store, _store, _store, _store, _store, _clock).ExecuteAsync(prep.Edit);

        await Assert.ThrowsAsync<ForbiddenException>(() => Guest.GetAsync(code, joined.SeatKey));
        await Assert.ThrowsAsync<ForbiddenException>(() => Guest.InviteAsync(code));
    }

    [Fact]
    public async Task A_side_that_goes_quiet_counts_as_lost()
    {
        var (_, prep, opp) = await SetUpAsync();
        var code = (await Host.CreateAsync(prep.Edit, opp)).Pairing.InviteCode.Value;
        await Guest.JoinAsync(code, null, null, null);

        _clock.Now += TimeSpan.FromSeconds(30);

        Assert.Equal(OpponentConnection.Lost, (await Host.GetAsync(prep.Edit, opp)).Connection);
    }
}
