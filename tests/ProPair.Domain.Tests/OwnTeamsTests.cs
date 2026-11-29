using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class OwnTeamsTests
{
    [Fact]
    public void Without_a_team_one_can_be_picked() =>
        Assert.Equal(new TeamChoice(null, true), OwnTeams.Of([]));

    [Fact]
    public void The_own_team_opens_and_no_second_one_is_offered() =>
        Assert.Equal(new TeamChoice("austria", false), OwnTeams.Of([("austria", true), ("poland", false)]));

    [Fact]
    public void A_team_one_only_reads_is_not_ones_own() =>
        Assert.Equal(new TeamChoice(null, true), OwnTeams.Of([("poland", false)]));

    [Fact]
    public void With_several_teams_one_chooses_which_to_open() =>
        Assert.Equal(new TeamChoice(null, false), OwnTeams.Of([("austria", true), ("poland", true)]));
}
