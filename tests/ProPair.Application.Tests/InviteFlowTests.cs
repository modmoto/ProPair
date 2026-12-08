using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

/// <summary>The invite link: what it says, accepting it, and what happens to a team one already has.</summary>
public class InviteFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new();

    private GetInvite Invite => new(_store, _store, _store, _store, _clock);
    private AcceptInvite Accept => new(_store, _store, _store, _store,
        new DeletePreparation(_store, _store, _store, _store, _store, _store, _clock), _clock);
    private StartPreparation Start => new(_store, _store, _store, _store, _clock);
    private GetPreparation Overview => new(_store, _store, _store, _clock);
    private GetMatrix Matrices => new(_store, _store, _store, _clock);

    private async Task<Tournament> TournamentAsync() =>
        (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;

    private async Task<User> UserAsync(string name) => await new SignInUser(_store).ExecuteAsync($"sub-{name}", name);

    [Fact]
    public async Task The_link_says_who_invites_to_which_team_and_accepting_makes_a_member()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var user = await UserAsync("Simon");

        var invite = await Invite.ExecuteAsync(prep.Guest.Key!);
        Assert.Equal(("Captain", tournament.Participants[0].Name, false), (invite.InvitedBy, invite.Team.Name, invite.IsMember));

        await Accept.ExecuteAsync(prep.Guest.Key!, user);
        await Accept.ExecuteAsync(prep.Guest.Key!, user); // tapping twice changes nothing

        Assert.Equal(AccessLevel.Member, (await Overview.ExecuteAsync(prep.Guest with { Key = null, Caller = user })).Access);
        Assert.True((await Invite.ExecuteAsync(prep.Guest.Key!, user)).IsMember);
        Assert.Equal(2, prep.Preparation.Members.Count);
    }

    [Fact]
    public async Task A_dead_link_says_nothing()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var user = await UserAsync("Simon");
        await new SetInviteExpiry(_store, _store, _clock).ExecuteAsync(prep.Edit, TimeSpan.FromDays(1));
        _clock.Now = _clock.Now.AddDays(1);

        await Assert.ThrowsAsync<NotFoundException>(() => Invite.ExecuteAsync(prep.Guest.Key!));
        await Assert.ThrowsAsync<NotFoundException>(() => Accept.ExecuteAsync(prep.Guest.Key!, user));
        await Assert.ThrowsAsync<NotFoundException>(() => Invite.ExecuteAsync("nothing"));
    }

    [Fact]
    public async Task Resetting_the_link_keeps_those_who_joined_with_the_old_one()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var user = await UserAsync("Simon");
        await Accept.ExecuteAsync(prep.Guest.Key!, user);

        await new CreateInviteLink(_store, _store, _clock).ExecuteAsync(prep.Edit);

        await Assert.ThrowsAsync<NotFoundException>(() => Invite.ExecuteAsync(prep.Guest.Key!));
        Assert.Equal(AccessLevel.Member, (await Overview.ExecuteAsync(prep.Guest with { Key = null, Caller = user })).Access);
    }

    [Fact]
    public async Task An_untouched_own_copy_goes_without_a_question()
    {
        var tournament = await TournamentAsync();
        var user = await UserAsync("Simon");
        var own = await Start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user);
        var mates = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);

        var invite = await Invite.ExecuteAsync(mates.Guest.Key!, user);
        Assert.True(invite.Other is { Deletes: true, HasWork: false, GoesSilently: true });
        await Accept.ExecuteAsync(mates.Guest.Key!, user);

        Assert.Null(await _store.GetAsync(own.Preparation.Id));
        Assert.Equal(mates.Preparation.Id, Assert.Single(await _store.ListByMemberAsync(user.Id)).Id);
    }

    [Fact]
    public async Task An_own_copy_with_ratings_is_only_deleted_after_asking()
    {
        var tournament = await TournamentAsync();
        var user = await UserAsync("Simon");
        var (us, them) = (tournament.Participants[1], tournament.Participants[2]);
        var own = await Start.ExecuteAsync(tournament.Id, us.Id, user);
        await new SetRating(Matrices, _store, _clock).ExecuteAsync(new PreparationRef(tournament.Slug, own.Own.Slug, null, user),
            them.Slug, new CellKey(us.Roster[0].Id, them.Roster[0].Id), "plus", "");
        var mates = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);

        var refused = await Assert.ThrowsAsync<ConflictException>(() => Accept.ExecuteAsync(mates.Guest.Key!, user));
        Assert.Equal(AcceptInvite.AskFirst, refused.Message);
        Assert.Equal(AccessLevel.None, mates.Preparation.AccessOf(user.Id));

        await Accept.ExecuteAsync(mates.Guest.Key!, user, switchTeams: true);

        Assert.Null(await _store.GetAsync(own.Preparation.Id));
        Assert.Equal(AccessLevel.Member, mates.Preparation.AccessOf(user.Id));
    }

    [Fact]
    public async Task A_copy_with_others_is_left_once_somebody_else_can_run_it()
    {
        var tournament = await TournamentAsync();
        var user = await UserAsync("Simon");
        var own = await Start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user);
        var friend = await UserAsync("Anna");
        own.Preparation.Join(friend.Id, _clock.Now);
        var mates = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);

        Assert.False((await Invite.ExecuteAsync(mates.Guest.Key!, user)).Other!.CanRelease);
        await Assert.ThrowsAsync<ConflictException>(() => Accept.ExecuteAsync(mates.Guest.Key!, user, switchTeams: true));

        own.Preparation.SetMember(friend.Id, true, new Actor(user.Id, AccessLevel.Admin), _clock.Now);
        await Accept.ExecuteAsync(mates.Guest.Key!, user, switchTeams: true);

        Assert.Equal(AccessLevel.None, own.Preparation.AccessOf(user.Id));
        Assert.NotNull(await _store.GetAsync(own.Preparation.Id));
    }
}
