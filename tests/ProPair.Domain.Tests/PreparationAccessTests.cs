using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class PreparationAccessTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly UserId Starter = UserId.New();

    private static Preparation NewPreparation()
    {
        var team = new Participant(ParticipantId.New(), "A",
            [new(PlayerId.New(), "a", "x", "list"), new(PlayerId.New(), "b", "x", "list"), new(PlayerId.New(), "c", "x", "list")]);
        var tournament = new Tournament(TournamentId.New(), "x", "Cup", "t9a", null, null, [team]);
        return Preparation.Start(ProPair.Domain.Teams.Team.Create("A"), tournament, team.Id, Now, Starter);
    }

    private static Actor Admin(UserId user) => new(user, AccessLevel.Admin);

    [Fact]
    public void A_team_without_players_cannot_be_prepared()
    {
        var empty = new Participant(ParticipantId.New(), "B", []);
        var tournament = new Tournament(TournamentId.New(), "x", "Cup", "t9a", null, null, [empty]);

        var refused = Assert.Throws<DomainException>(
            () => Preparation.Start(ProPair.Domain.Teams.Team.Create("B"), tournament, empty.Id, Now, Starter));

        Assert.Equal(Preparation.TeamWithoutPlayers, refused.Message);
    }

    [Fact]
    public void Whoever_starts_is_admin_and_there_is_no_link_yet()
    {
        var preparation = NewPreparation();

        Assert.Equal(AccessLevel.Admin, preparation.AccessOf(Starter));
        Assert.Null(preparation.Invite);
        Assert.Equal(AccessLevel.None, preparation.AccessFor(null, Now));
        Assert.Equal(AccessLevel.None, preparation.AccessFor("", Now));
    }

    [Fact]
    public void The_link_makes_guests_until_it_is_reset()
    {
        var preparation = NewPreparation();
        var first = preparation.CreateInvite(Admin(Starter), Now);

        Assert.Equal(AccessLevel.Guest, preparation.AccessFor(first.Token.Value, Now.AddYears(5)));

        var second = preparation.CreateInvite(Admin(Starter), Now);

        Assert.Equal(AccessLevel.None, preparation.AccessFor(first.Token.Value, Now));
        Assert.Equal(AccessLevel.Guest, preparation.AccessFor(second.Token.Value, Now));
    }

    [Fact]
    public void A_link_can_be_given_an_end_and_get_it_taken_away_again()
    {
        var preparation = NewPreparation();
        var link = preparation.CreateInvite(Admin(Starter), Now, TimeSpan.FromDays(7));

        Assert.Equal(AccessLevel.Guest, preparation.AccessFor(link.Token.Value, Now.AddDays(6)));
        Assert.Equal(AccessLevel.None, preparation.AccessFor(link.Token.Value, Now.AddDays(7)));

        preparation.SetInviteExpiry(Admin(Starter), null, Now);

        Assert.Equal(AccessLevel.Guest, preparation.AccessFor(link.Token.Value, Now.AddDays(70)));
        Assert.Throws<DomainException>(() => preparation.SetInviteExpiry(Admin(Starter), TimeSpan.Zero, Now));
        Assert.Throws<DomainException>(() => NewPreparation().SetInviteExpiry(Admin(Starter), null, Now));
    }

    [Fact]
    public void Only_admins_manage()
    {
        var preparation = NewPreparation();
        var member = UserId.New();
        preparation.Join(member, Now);

        foreach (var actor in new[] { new Actor(member, AccessLevel.Member), new Actor(null, AccessLevel.Guest) })
        {
            Assert.False(preparation.CanBeDeleted(actor));
            Assert.Throws<DomainException>(() => preparation.CreateInvite(actor, Now));
            Assert.Throws<DomainException>(() => preparation.SetMember(UserId.New(), false, actor, Now));
            Assert.Throws<DomainException>(() => preparation.Remove(Starter, actor));
        }

        preparation.Remove(member, new Actor(member, AccessLevel.Member)); // but one may leave
    }

    [Fact]
    public void Admins_are_all_equal_and_one_of_them_stays()
    {
        var preparation = NewPreparation();
        var other = UserId.New();

        Assert.False(preparation.CanRemove(Starter, Admin(Starter))); // the only admin
        Assert.Throws<DomainException>(() => preparation.SetMember(Starter, false, Admin(Starter), Now));

        preparation.SetMember(other, true, Admin(Starter), Now);
        preparation.Remove(Starter, Admin(other)); // the starter is nobody special

        Assert.Equal(AccessLevel.None, preparation.AccessOf(Starter));
        Assert.False(preparation.CanRemove(other, Admin(other)));
    }

    [Fact]
    public void Joining_changes_nothing_for_members()
    {
        var preparation = NewPreparation();
        var user = UserId.New();

        Assert.True(preparation.Join(user, Now));
        Assert.False(preparation.Join(user, Now));
        Assert.False(preparation.Join(Starter, Now));
        Assert.Equal(AccessLevel.Admin, preparation.AccessOf(Starter));
        Assert.Equal(AccessLevel.Member, preparation.AccessOf(user));
    }
}
