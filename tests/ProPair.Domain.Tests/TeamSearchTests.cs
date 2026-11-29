using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class TeamSearchTests
{
    private static readonly string[] Players = ["Lukas Gruber", "Felix Huber"];

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("aus")]
    [InlineData(" Austria ")]
    public void Finds_the_team_by_name(string query) =>
        Assert.Equal(new TeamSearchHit(), TeamSearch.Match(query, "Austria", Players));

    [Fact]
    public void Finds_the_team_by_a_player_and_says_which() =>
        Assert.Equal("Felix Huber", TeamSearch.Match("felix", "Austria", Players)!.PlayerName);

    [Fact]
    public void Finds_nothing() => Assert.Null(TeamSearch.Match("poland", "Austria", Players));
}
