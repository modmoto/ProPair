using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class OwnTeamsTests
{
    [Fact]
    public void Only_the_team_with_my_name_offers_a_matrix_unless_all_are_asked_for()
    {
        string[][] teams = [["Scrub", "Zwase"], ["Dana"]];
        var withMe = OwnTeams.WithPlayer(" zwase ", teams, t => t);

        Assert.Same(teams[0], Assert.Single(withMe));
        Assert.True(OwnTeams.CanCreate(teams[0], withMe, isSingle: false, showAll: false));
        Assert.False(OwnTeams.CanCreate(teams[1], withMe, isSingle: false, showAll: false));
        Assert.True(OwnTeams.CanCreate(teams[1], withMe, isSingle: false, showAll: true));
        Assert.Empty(OwnTeams.WithPlayer(null, teams, t => t));
        Assert.Null(OwnTeams.OpensItself(withMe, isSingle: false));
        Assert.Same(teams[0], OwnTeams.OpensItself(withMe, isSingle: true));
    }

    [Fact]
    public void Without_a_team_one_can_be_picked() =>
        Assert.Equal(new TeamChoice(null, true), OwnTeams.Of([]));

    [Fact]
    public void The_own_team_opens_and_no_second_one_is_offered() =>
        Assert.Equal(new TeamChoice("austria", false), OwnTeams.Of(["austria"]));

    [Fact]
    public void With_several_teams_one_chooses_which_to_open() =>
        Assert.Equal(new TeamChoice(null, false), OwnTeams.Of(["austria", "poland"]));
}
