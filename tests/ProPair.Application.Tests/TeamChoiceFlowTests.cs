using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

/// <summary>"That's us", deleting a copy and leaving it.</summary>
public class TeamChoiceFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new();

    private StartPreparation Start => new(_store, _store, _store, _store, _clock);
    private DeletePreparation Delete => new(_store, _store, _store, _store, _store, _store, _clock);
    private GetPreparation Overview => new(_store, _store, _store, _clock);
    private GetMatrix Matrices => new(_store, _store, _store, _clock);

    private async Task<Tournament> TournamentAsync() =>
        (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;

    private async Task<User> UserAsync(string name) => await new SignInUser(_store).ExecuteAsync($"sub-{name}", name);

    [Fact]
    public async Task An_admin_deletes_a_copy_with_everything_even_with_others_in_it()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var prep = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var cell = new CellKey(own.Roster[0].Id, opp.Roster[0].Id);
        await new SetRating(Matrices, _store, _clock).ExecuteAsync(prep.Guest, opp.Slug, cell, "plus", "Simon");
        var member = await UserAsync("B");
        prep.Preparation.Join(member.Id, _clock.Now);
        var asMember = prep.Edit with { Caller = member };

        Assert.True((await Overview.ExecuteAsync(prep.Edit)).Exit is { CanDelete: true, CanLeave: false });
        Assert.True((await Overview.ExecuteAsync(asMember)).Exit is { CanDelete: false, CanLeave: true });
        Assert.True((await Overview.ExecuteAsync(prep.Guest)).Exit is { CanDelete: false, CanLeave: true });
        await Assert.ThrowsAsync<ForbiddenException>(() => Delete.ExecuteAsync(asMember));
        await Assert.ThrowsAsync<ForbiddenException>(() => Delete.ExecuteAsync(prep.Guest));

        await Delete.ExecuteAsync(prep.Edit);

        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(prep.Edit));
        Assert.Empty(await _store.ListAsync(prep.Preparation.Id));
    }

    [Fact]
    public async Task Deleting_a_copy_leaves_the_other_copies_alone()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var mine = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var theirs = await TestPreparation.StartAsync(_store, tournament, own.Id);

        await Delete.ExecuteAsync(mine.Edit);

        Assert.Equal(theirs.Preparation.Id, (await Overview.ExecuteAsync(theirs.Edit)).Preparation.Id);
    }

    [Fact]
    public async Task Signed_in_a_link_picks_its_copy_and_without_it_the_membership_counts()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var user = await UserAsync("Simon");
        var mine = await Start.ExecuteAsync(tournament.Id, own.Id, user);
        var mates = await TestPreparation.StartAsync(_store, tournament, own.Id);

        var opened = await Overview.ExecuteAsync(mates.Guest with { Caller = user });
        var plain = await Overview.ExecuteAsync(mates.Guest with { Key = null, Caller = user });

        Assert.Equal(mates.Preparation.Id, opened.Preparation.Id);
        Assert.Equal(AccessLevel.Guest, opened.Access);
        Assert.Equal(mine.Preparation.Id, plain.Preparation.Id);
        Assert.Equal(AccessLevel.Admin, plain.Access);
    }

    [Fact]
    public async Task Claims_tell_who_is_at_work_and_forget_untouched_copies_after_a_day()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var claims = new ListTeamClaims(_store, _store, _store, _store, _clock);
        var max = await UserAsync("Max");
        await Start.ExecuteAsync(tournament.Id, own.Id, max);
        var rated = await TestPreparation.StartAsync(_store, tournament, own.Id);
        _clock.Now = _clock.Now.AddMinutes(5);
        await new SetRating(Matrices, _store, _clock).ExecuteAsync(rated.Edit, opp.Slug,
            new CellKey(own.Roster[0].Id, opp.Roster[0].Id), "plus", "");

        Assert.Equal(["Captain", "Max"], (await claims.ExecuteAsync(tournament.Id, own.Id)).Select(c => c.Name));
        Assert.Equal(["Captain"], (await claims.ExecuteAsync(tournament.Id, own.Id, max)).Select(c => c.Name));
        Assert.Empty(await claims.ExecuteAsync(tournament.Id, opp.Id));

        _clock.Now = _clock.Now.AddDays(2);
        Assert.Equal(["Captain"], (await claims.ExecuteAsync(tournament.Id, own.Id)).Select(c => c.Name));
    }

    [Fact]
    public async Task Claims_name_somebody_who_is_still_in_the_copy()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var claims = new ListTeamClaims(_store, _store, _store, _store, _clock);
        var max = await UserAsync("Max");
        var eva = await UserAsync("Eva");
        var started = await Start.ExecuteAsync(tournament.Id, own.Id, max);
        var copy = started.Preparation;
        var admin = new Actor(max.Id, AccessLevel.Admin);
        copy.Join((await UserAsync("Tom")).Id, _clock.Now);
        copy.SetMember(eva.Id, true, admin, _clock.Now.AddMinutes(1));

        Assert.Equal(["Max"], (await claims.ExecuteAsync(tournament.Id, own.Id)).Select(c => c.Name));

        copy.Remove(max.Id, admin);

        Assert.Equal(["Eva"], (await claims.ExecuteAsync(tournament.Id, own.Id)).Select(c => c.Name)); // the admin
    }

    [Fact]
    public async Task The_same_thats_us_sent_several_times_at_once_makes_one_copy()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var user = await UserAsync("Simon");
        var start = new StartPreparation(_store, _store, new SlowPreparations(_store), _store, _clock);

        var calls = Enumerable.Range(0, 4)
            .Select(_ => Task.Run(() => start.ExecuteAsync(tournament.Id, own.Id, user)))
            .ToList();
        try { await Task.WhenAll(calls); }
        catch (ConflictException) { /* the later ones are told they have a team */ }

        _ = Assert.Single(calls, c => c.IsCompletedSuccessfully);
        Assert.All(calls.Where(c => c.IsFaulted),
            c => Assert.Equal(StartPreparation.AlreadyInATeam, c.Exception!.InnerException!.Message));
        Assert.Single(await _store.ListByMemberAsync(user.Id));
    }

    /// <summary>A database that takes its time to answer: the other calls arrive before anything is saved.</summary>
    private sealed class SlowPreparations(InMemoryStore store) : IPreparationRepository
    {
        public async Task<IReadOnlyList<Preparation>> ListByMemberAsync(UserId user, CancellationToken ct = default)
        {
            var found = await store.ListByMemberAsync(user, ct);
            await Task.Delay(50, ct);
            return found;
        }

        public Task<Preparation?> GetAsync(PreparationId id, CancellationToken ct = default) => store.GetAsync(id, ct);
        public Task<Preparation?> FindByInviteTokenAsync(string token, CancellationToken ct = default) =>
            store.FindByInviteTokenAsync(token, ct);
        public Task<IReadOnlyList<Preparation>> ListByParticipantAsync(TournamentId tournamentId,
            ParticipantId ownParticipantId, CancellationToken ct = default) =>
            store.ListByParticipantAsync(tournamentId, ownParticipantId, ct);
        public Task SaveAsync(Preparation preparation, CancellationToken ct = default) => store.SaveAsync(preparation, ct);
        public Task DeleteAsync(Preparation preparation, CancellationToken ct = default) =>
            store.DeleteAsync(preparation, ct);
    }

    [Fact]
    public async Task One_prepares_one_team_per_tournament()
    {
        var tournament = await TournamentAsync();
        var user = await UserAsync("Simon");
        var first = await Start.ExecuteAsync(tournament.Id, tournament.Participants[0].Id, user);
        var at = new PreparationRef(tournament.Slug, first.Own.Slug, null, user);

        var second = await Assert.ThrowsAsync<ConflictException>(
            () => Start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user));
        Assert.Equal(StartPreparation.AlreadyInATeam, second.Message);
        Assert.Null(first.Preparation.Invite); // the link exists only once somebody asks for it

        await Delete.ExecuteAsync(at);

        await Start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user);
    }

    [Fact]
    public async Task A_team_in_another_tournament_does_not_stand_in_the_way()
    {
        var first = await TournamentAsync();
        var second = (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-stm-2026"))!;
        var user = await UserAsync("Simon");

        await Start.ExecuteAsync(first.Id, first.Participants[0].Id, user);
        await Start.ExecuteAsync(second.Id, second.Participants[0].Id, user);

        Assert.Equal(2, (await _store.ListByMemberAsync(user.Id)).Count);
    }

    [Fact]
    public async Task The_demo_cannot_be_deleted()
    {
        var open = new OpenDemo(new FakeTournamentSource(), _store, _clock);
        var team = (await open.ExecuteAsync()).Participants[0].Id;
        var demo = await new OpenDemoTeam(open, new DemoSeed(_store, _store, _store, _clock)).ExecuteAsync(team);
        var at = new PreparationRef(demo.Tournament.Slug, demo.Own.Slug, null);

        Assert.True((await Overview.ExecuteAsync(at)).Exit is { CanDelete: false, CanLeave: false });
        await Assert.ThrowsAsync<ForbiddenException>(() => Delete.ExecuteAsync(at));
    }
}
