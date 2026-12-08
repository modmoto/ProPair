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
    public void Whoever_does_not_play_has_no_row_whatever_the_names_say()
    {
        var team = Team("Florian", "Dana");
        var user = User.Register("s", "Florian");

        user.LinkNonPlaying(Prep);

        Assert.True(user.IsNonPlaying(Prep));
        Assert.Null(user.PlayerIn(Prep, team));
        user.LinkPlayer(Prep, team, team.Roster[1].Id);
        Assert.False(user.IsNonPlaying(Prep));
    }

    [Fact]
    public void A_new_recruit_name_replaces_the_display_name_and_has_to_match_completely()
    {
        var team = Team("Florian C.", "Dana");
        var user = User.Register("s", "Dana");

        user.PlayAs("  florian c. ");
        Assert.Equal("Florian C.", user.PlayerIn(Prep, team)!.Name);
        user.PlayAs("Florian");
        Assert.Null(user.PlayerIn(Prep, team));
        user.PlayAs(" ");
        Assert.Equal("Dana", user.PlayerIn(Prep, team)!.Name);
        Assert.Throws<DomainException>(() => user.PlayAs(new string('x', User.MaxNameLength + 1)));
    }

    [Fact]
    public void Picking_a_player_remembers_the_name_and_disowning_forgets_only_that_one()
    {
        var user = User.Register("s", "Dana");

        user.PickedAs("Zwase");
        user.PickedAs(new string('x', User.MaxNameLength + 1));
        user.Disown("Scrub");
        Assert.Equal("Zwase", user.NewRecruitName);
        user.Disown("zwase");
        Assert.Null(user.NewRecruitName);
    }
}
