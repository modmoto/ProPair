using ProPair.Domain.GameSystems;

namespace ProPair.Domain.Tests;

public class GameSystemTests
{
    [Theory]
    [InlineData("app")]
    [InlineData("print")]
    public void Every_army_icon_exists_as_a_file(string size)
    {
        var missing = GameSystem.All.SelectMany(s => s.Armies)
            .Where(a => a.Icon is not null && !File.Exists(Path.Combine(AppContext.BaseDirectory, "armies", size, a.Icon)))
            .Select(a => a.Icon);

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_9th_Age_army_has_an_icon() =>
        Assert.All(GameSystem.NinthAge.Armies, a => Assert.NotNull(a.Icon));
}
