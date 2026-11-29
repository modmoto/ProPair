using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Domain.Tests;

public class UserTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly PreparationId Prep = PreparationId.New();

    private static Participant Team(params string[] names) => new(ParticipantId.New(), "A",
        names.Select(n => new Player(PlayerId.New(), n, "x", "list")).ToList());

    [Theory]
    [InlineData("  Simon ", "Simon")]
    [InlineData("simon@example.org", "simon")] // never an e-mail address
    [InlineData("", User.NoName)]
    [InlineData(null, User.NoName)]
    public void Display_name_is_cleaned(string? name, string expected) =>
        Assert.Equal(expected, User.Register("sub", name).DisplayName);

    [Fact]
    public void Player_is_found_by_name_when_unambiguous()
    {
        var team = Team("Simon A.", "Simon B.", "Florian C.", "Dana");

        Assert.Equal("Florian C.", User.Register("s", "florian").PlayerIn(Prep, team)!.Name);
        Assert.Equal("Simon B.", User.Register("s", "Simon B.").PlayerIn(Prep, team)!.Name);
        Assert.Null(User.Register("s", "Simon").PlayerIn(Prep, team)); // two of them
        Assert.Null(User.Register("s", "Eve").PlayerIn(Prep, team));
        Assert.Null(User.Register("s", null).PlayerIn(Prep, Team("Unnamed X", "Dana"))); // no name matches nobody
    }

    [Fact]
    public void A_link_wins_over_the_name_and_survives_a_changed_list()
    {
        var team = Team("Florian", "Dana");
        var user = User.Register("s", "Florian");

        user.LinkPlayer(Prep, team, team.Roster[1].Id);
        var changed = new Participant(team.Id, "A", team.Roster.Select(p => p with { Id = PlayerId.New() }).ToList());

        Assert.Equal("Dana", user.PlayerIn(Prep, changed)!.Name);
        user.UnlinkPlayer(Prep);
        Assert.Equal("Florian", user.PlayerIn(Prep, changed)!.Name);
        Assert.Throws<DomainException>(() => user.LinkPlayer(Prep, team, PlayerId.New()));
    }

    [Fact]
    public void Creator_and_last_editor_stay()
    {
        UserId creator = UserId.New(), editor = UserId.New(), reader = UserId.New();
        var preparation = NewPreparation(creator);
        Actor ByCreator = Edits(creator), ByEditor = Edits(editor), ByReader = new(reader, AccessLevel.Read);

        Assert.False(preparation.CanRemove(creator, ByCreator)); // the only editor
        preparation.Join(editor, AccessLevel.Edit, Now);
        preparation.Join(reader, AccessLevel.Read, Now);

        Assert.Throws<DomainException>(() => preparation.Remove(creator, ByEditor));
        Assert.Throws<DomainException>(() => preparation.Remove(creator, new Actor(null, AccessLevel.Edit)));
        Assert.Throws<DomainException>(() => preparation.SetMember(creator, AccessLevel.Read, ByEditor, Now));
        Assert.Throws<DomainException>(() => preparation.Remove(editor, ByReader));
        preparation.Remove(reader, ByReader);
        preparation.Remove(creator, ByCreator); // may leave, another editor remains
        Assert.False(preparation.CanRemove(editor, ByEditor));
        Assert.False(preparation.CanRemove(editor, new Actor(null, AccessLevel.Edit)));
        Assert.Throws<DomainException>(() => preparation.SetMember(editor, AccessLevel.Read, ByEditor, Now));
    }

    private static Actor Edits(UserId user) => new(user, AccessLevel.Edit);

    [Fact]
    public void Joining_never_takes_rights_away()
    {
        var preparation = NewPreparation();
        var user = UserId.New();

        Assert.True(preparation.Join(user, AccessLevel.Read, Now));
        Assert.True(preparation.Join(user, AccessLevel.Edit, Now));
        Assert.False(preparation.Join(user, AccessLevel.Read, Now));
        Assert.False(preparation.Join(user, AccessLevel.None, Now));
        Assert.Equal(AccessLevel.Edit, preparation.AccessOf(user));
    }

    private static Preparation NewPreparation(UserId? creator = null)
    {
        var tournament = new Tournament(TournamentId.New(), "x", "Cup", "t9a", null, null, [Team("a", "b", "c")]);
        return Preparation.Start(ProPair.Domain.Teams.Team.Create("A"), tournament, tournament.Participants[0].Id, Now,
            creator);
    }
}
