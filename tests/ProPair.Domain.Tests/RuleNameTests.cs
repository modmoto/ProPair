using ProPair.Domain.Rules;

namespace ProPair.Domain.Tests;

public class RuleNameTests
{
    [Theory]
    [InlineData("Fury", "Fury")]
    [InlineData("Stomp Attack (1)", "Stomp Attack")]
    [InlineData("Multiple Wounds (2, towards Height (4-5))", "Multiple Wounds")]
    [InlineData("Aegis (4+, against (Flaming) Attacks) ", "Aegis")]
    [InlineData("Acolyte (8) Guard", "Acolyte (8) Guard")]
    [InlineData("Broken)", "Broken)")]
    public void The_base_of_a_name_leaves_its_value_away(string name, string expected) =>
        Assert.Equal(expected, RuleName.Base(name));
}
