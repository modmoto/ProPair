namespace ProPair.Domain.Melee;

// A part that may fight with one of several weapons: its characteristics are without any of them.
public static class Weapons
{
    private sealed record Weapon(int Att = 0, int Off = 0, int Str = 0, int AP = 0, int Agi = 0, bool NotMounted = false);

    private static readonly Dictionary<string, Weapon> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hand Weapon"] = new(),
        ["Great Weapon"] = new(Str: 2, AP: 2),
        ["Halberd"] = new(Str: 1, AP: 1),
        ["Paired Weapons"] = new(Att: 1, Off: 1),
        ["Sylvan Blades"] = new(Att: 1, Off: 1, AP: 1),
        ["Spear"] = new(Agi: 1, AP: 1, NotMounted: true),
        ["Lance"] = new(),
        ["Light Lance"] = new(),
    };

    // the weapons to choose from; empty if there is nothing to choose
    public static IReadOnlyList<string> Options(MeleeAttackRow row, bool mounted)
    {
        if (!row.OpenWeapon) return [];
        var master = row.Rules.Any(r => r.Is("Weapon Master"));
        var options = row.Rules.Select(r => r.Name)
            .Where(n => Known.TryGetValue(n, out var w) && !(w.NotMounted && mounted))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // a Hand Weapon only without another one, or for a Weapon Master
        if (!master && options.Count > 1) options.RemoveAll(n => n.Equals("Hand Weapon", StringComparison.OrdinalIgnoreCase));
        return options.Count > 1 ? options : [];
    }

    public static MeleeAttackRow With(MeleeAttackRow row, string weapon)
    {
        var w = Known[weapon];
        return row with
        {
            Name = $"{row.Name} · {weapon}",
            Att = row.Att + w.Att,
            Off = Math.Min(10, row.Off + w.Off),
            Str = Math.Min(10, row.Str + w.Str),
            AP = Math.Min(10, row.AP + w.AP),
            Agi = Math.Min(10, row.Agi + w.Agi),
            Rules = row.Rules.Where(r => !Known.ContainsKey(r.Name) || r.Is(weapon)).ToList(),
            OpenWeapon = false,
        };
    }
}
