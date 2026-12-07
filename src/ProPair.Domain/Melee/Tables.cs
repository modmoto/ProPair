namespace ProPair.Domain.Melee;

/// <summary>The dice tables of the rules (to-hit, to-wound, saves) and the chances they give.</summary>
public static class Tables
{
    /// <summary>Needed roll to hit: Offensive Skill minus Defensive Skill.</summary>
    public static int ToHit(int off, int def) => (off - def) switch
    {
        >= 4 => 2,
        >= 1 => 3,
        >= -3 => 4,
        _ => 5,
    };

    /// <summary>Needed roll to wound: Strength minus Resilience.</summary>
    public static int ToWound(int strength, int resilience) => (strength - resilience) switch
    {
        >= 2 => 2,
        1 => 3,
        0 => 4,
        -1 => 5,
        _ => 6,
    };

    /// <summary>Needed roll of an Armour Save: Armour minus Armour Penetration; 7 = cannot be passed.</summary>
    public static int ArmourSave(int armour, int armourPenetration) => (armour - armourPenetration) switch
    {
        <= 0 => 7,
        >= 5 => 2,
        var v => 7 - v,
    };

    /// <summary>A roll of 1 fails and a roll of 6 succeeds, whatever the modifiers (to-hit and to-wound).</summary>
    public static double RollChance(int needed) => needed <= 2 ? 5 / 6.0 : needed >= 6 ? 1 / 6.0 : (7 - needed) / 6.0;

    /// <summary>Saves: a roll of 1 always fails; there is no automatic success.</summary>
    public static double SaveChance(int needed) => needed <= 2 ? 5 / 6.0 : needed >= 7 ? 0 : (7 - needed) / 6.0;

    /// <summary>Special Saves: a natural 1 or 2 always fails.</summary>
    public static double SpecialSaveChance(int needed) => needed >= 7 ? 0 : SaveChance(Math.Max(3, needed));

    public static double Reroll(double chance) => chance + (1 - chance) * chance;

    /// <summary>Chance that 2D6 is at most <paramref name="value"/> (a Courage Test).</summary>
    public static double TwoDiceAtMost(int value)
    {
        if (value < 2) return 0;
        if (value >= 12) return 1;
        var ways = 0;
        for (var a = 1; a <= 6; a++)
            for (var b = 1; b <= 6; b++)
                if (a + b <= value) ways++;
        return ways / 36.0;
    }

    // 3D6, the highest discarded
    public static double MinimisedAtMost(int value)
    {
        var ways = 0;
        for (var a = 1; a <= 6; a++)
            for (var b = 1; b <= 6; b++)
                for (var c = 1; c <= 6; c++)
                    if (a + b + c - Math.Max(a, Math.Max(b, c)) <= value) ways++;
        return ways / 216.0;
    }

    /// <summary>Models needed side by side for a Proper Rank, by Height (0–5).</summary>
    public static int FullRankWidth(int height) => height <= 2 ? 5 : height <= 4 ? 3 : 1;

    /// <summary>Proper Ranks a unit of this Height needs to be Solid.</summary>
    public static int SolidRanks(int height) => height switch { <= 1 => 4, 2 => 3, _ => 2 };

    /// <summary>Standard Melee Attacks a model in a supporting rank can make.</summary>
    public static int RestrictedAttacks(int height) => height switch { 0 => 3, var h => Math.Clamp(h, 1, 5) };
}
