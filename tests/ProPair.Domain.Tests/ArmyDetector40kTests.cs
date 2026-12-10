using ProPair.Domain.GameSystems;

namespace ProPair.Domain.Tests;

public class ArmyDetector40kTests
{
    [Theory]
    [InlineData("+ FACTION KEYWORD: Imperium - Adeptus Astartes - Dark Angels", "dark-angels")]
    [InlineData("My list (2000 points)\n\nSpace Marines\nBlood Angels\nStrike Force", "blood-angels")]
    [InlineData("Shalaxi [2000 points]\nEmperor's Children\nStrike Force", "emperors-children")]
    [InlineData("R3bb (2000 points)\n\nTyranides\nForce de Frappe", "tyranids")]
    [InlineData("Char1: 1x Boss Snikrot (80 pts)\nChar2: 2x Ghazghkull Thraka (300pts)", "orks")]
    [InlineData("hello", "unknown")]
    public void Recognises_the_army(string list, string expected) =>
        Assert.Equal(expected, ArmyDetector.Detect(list, GameSystem.Warhammer40k.Id));

    [Fact]
    public void Finds_the_game_system_of_a_tournament()
    {
        Assert.Equal("wh40k", ArmyDetector.SystemOf(["Necrons\nStrike Force", "Orks\nStrike Force"]));
        Assert.Equal("t9a", ArmyDetector.SystemOf(["Ogre Khans\n500 - Great Khan"]));
        Assert.Equal("t9a", ArmyDetector.SystemOf([]));
    }
}
