namespace ProPair.Domain.Melee;

public static class CoreRules
{
    public static readonly IReadOnlyDictionary<string, string> BreakTest = new Dictionary<string, string>
    {
        ["Steady"] = "More Proper Ranks than every enemy unit it fights: the Break Test modifier is at most −2.",
        ["Steadfast"] = "Steady with enough ranks to be Solid: no modifier on the Break Test.",
        ["Solid"] = "Enough Proper Ranks for its Height.",
        ["Battle Fever"] = "A failed test is rolled again.",
    };
}
