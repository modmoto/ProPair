using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class ShareLinkTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly Actor Anonymous = new(null, AccessLevel.Edit);

    private static Preparation NewPreparation(UserId? creator = null)
    {
        var team = new Participant(ParticipantId.New(), "A",
            [new(PlayerId.New(), "a", "x", ""), new(PlayerId.New(), "b", "x", ""), new(PlayerId.New(), "c", "x", "")]);
        var tournament = new Tournament(TournamentId.New(), "x", "Cup", "t9a", null, null, [team]);
        return Preparation.Start(Teams.Team.Create("A"), tournament, team.Id, Now, creator);
    }

    [Fact]
    public void Every_link_has_its_own_token_and_level()
    {
        var preparation = NewPreparation();

        var coach = preparation.CreateLink(AccessLevel.Read, "  Coach ", null, Now);

        Assert.Equal("Coach", coach.Label);
        Assert.Equal(2, preparation.Links.Select(l => l.Token).Distinct().Count());
        Assert.Equal(AccessLevel.Read, preparation.AccessFor(coach.Token.Value));
        Assert.Throws<DomainException>(() => preparation.CreateLink(AccessLevel.None, null, null, Now));
        Assert.Throws<DomainException>(() => preparation.CreateLink(AccessLevel.Read, new string('x', 41), null, Now));
    }

    [Fact]
    public void A_revoked_token_opens_nothing()
    {
        var preparation = NewPreparation();
        var coach = preparation.CreateLink(AccessLevel.Read, null, null, Now);

        preparation.RevokeLink(coach.Id, Anonymous, preparation.Links[0].Token.Value);

        Assert.Equal(AccessLevel.None, preparation.AccessFor(coach.Token.Value));
        Assert.Throws<DomainException>(() => preparation.RevokeLink(coach.Id, Anonymous, null));
    }

    [Fact]
    public void The_last_way_to_edit_stays()
    {
        var preparation = NewPreparation();
        var only = preparation.Links[0];

        Assert.False(preparation.CanRevokeLink(only.Id, Anonymous, null));

        preparation.Join(UserId.New(), AccessLevel.Edit, Now); // a member can edit: the link may go
        Assert.True(preparation.CanRevokeLink(only.Id, Anonymous, null));
    }

    [Fact]
    public void Nobody_locks_themselves_out_with_the_link_they_use()
    {
        var preparation = NewPreparation();
        var mine = preparation.Links[0];
        preparation.CreateLink(AccessLevel.Edit, null, null, Now);
        var member = UserId.New();

        Assert.False(preparation.CanRevokeLink(mine.Id, Anonymous, mine.Token.Value));
        preparation.Join(member, AccessLevel.Edit, Now);
        Assert.True(preparation.CanRevokeLink(mine.Id, new Actor(member, AccessLevel.Edit), mine.Token.Value));
        Assert.False(preparation.CanRevokeLink(mine.Id, new Actor(null, AccessLevel.Read), null));
    }

    [Fact]
    public void A_signed_in_creator_is_a_member_and_gets_no_link()
    {
        var user = UserId.New();
        var preparation = NewPreparation(user);

        Assert.Equal(user, preparation.CreatedBy);
        Assert.Equal(AccessLevel.Edit, preparation.AccessOf(user));
        Assert.Empty(preparation.Links);

        preparation.SetMember(UserId.New(), AccessLevel.Edit, new Actor(user, AccessLevel.Edit), Now);
        Assert.Empty(preparation.Links); // adding a user adds the user, nothing else
    }

    [Fact]
    public void Taking_back_needs_edit_rights_and_nobody_else_in_the_team()
    {
        Assert.True(NewPreparation().CanBeTakenBack(Anonymous));
        Assert.False(NewPreparation().CanBeTakenBack(new Actor(null, AccessLevel.Read)));

        var creator = UserId.New();
        var preparation = NewPreparation(creator);
        var byCreator = new Actor(creator, AccessLevel.Edit);

        Assert.True(preparation.CanBeTakenBack(byCreator));
        Assert.False(preparation.CanBeTakenBack(Anonymous)); // somebody's team, whatever link one holds

        preparation.Join(UserId.New(), AccessLevel.Read, Now);
        Assert.Throws<DomainException>(() => preparation.EnsureCanBeTakenBack(byCreator));
    }

    [Fact]
    public void Links_are_limited()
    {
        var preparation = NewPreparation();
        for (var i = 1; i < Preparation.MaxLinks; i++) preparation.CreateLink(AccessLevel.Read, null, null, Now);

        Assert.Throws<DomainException>(() => preparation.CreateLink(AccessLevel.Read, null, null, Now));
    }
}
