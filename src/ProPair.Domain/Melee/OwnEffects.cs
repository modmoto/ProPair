namespace ProPair.Domain.Melee;

// Items and rules that give their own model other rules. Their characteristics are in the army book data already.
public static class OwnEffects
{
    private sealed record Grant(string[]? Model = null, string[]? Attacks = null, string? Tag = null,
        Func<MeleeUnit, bool>? If = null);

    private static Grant Model(params string[] rules) => new(Model: rules);

    private static Grant Attacks(params string[] rules) => new(Attacks: rules);

    private const string RerollArmour = "Reroll Armour";
    private const string NoSpecialSaves = "No Aegis";

    private static readonly Dictionary<string, Grant[]> Grants = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Dragonforged Armour"] = [Model("Aegis (6+)", "Resistance (Flaming Attacks)")],
        ["Hell-Forged Armour"] = [Model("Resistance (Toxic Attacks)")],
        ["Infernal Armour"] = [Model("Resistance (Flaming Attacks)")],
        ["Clergy"] = [Model("Aegis (5+, against Magical Attacks)")],
        ["Ghostly Form"] = [Model("Aegis (3+, against non-Magical Attacks)", "Aegis (5+)")],
        ["Talisman of Shielding"] = [Model("Aegis (5+)")],
        ["Death Mask of Teput"] = [Model("Aegis (5+)")],
        ["Destiny's Call"] = [Model("Aegis (4+)")],
        ["Legend of the Black King"] = [Model("Aegis (4+)")],
        ["Gleaming Robe"] = [Model("Aegis (3+)")],
        ["Sloth"] = [Model("Aegis (6+)")],
        ["Rune of Resistance"] = [Model("Resistance")],
        ["Trickster's Cunning"] = [Model("Resistance")],
        ["Warding of Unity"] = [Model("Resistance")],
        ["Basalt Infusion"] = [Model("Aegis (3+, against Flaming Attacks)", "No Regeneration")],
        ["Rune of the Forge"] = [Model("Aegis (3+, against Flaming Attacks)")],
        ["Incendiary Ichor"] = [Model("Aegis (3+, against Flaming Attacks)", "No Regeneration"), Attacks("Flaming Attacks")],
        ["Winter Cloak"] = [Model("Aegis (3+, against Flaming Attacks)", "Aegis (5+)", "Distracting", "No Regeneration")],
        ["Death Cheater"] = [Model("Regeneration (4+)")],
        ["Aaghor's Affliction"] = [Model("Regeneration (4+)")],
        ["Jackal's Blessing"] = [Model("Regeneration (5+)")],
        ["Lich"] = [new Grant(["Regeneration (5+)"], If: u => u.Height <= 4)],
        ["Sun's Embrace"] = [Model("Distracting")],
        ["Mammoth-Hide Cloak"] = [Model("Max Strength 5")],
        ["Dusk Forged"] = [Model(RerollArmour, NoSpecialSaves, "No Regeneration")],
        ["Rune of Steel"] = [Model(RerollArmour)],
        ["Fortress of Faith"] = [Model("Reroll Armour Ones")],
        ["Prophet of Lugar"] = [Model("Aegis (4+)", "Aegis (3+, against Flaming Attacks)"),
            Attacks("Flaming Attacks", "Magical Attacks")],
        ["Sainted"] = [Model("Aegis (5+)", "Orison"), Attacks("Magical Attacks", "Ignore Parry")],
        ["Iron Fist"] = [Model("Parry")],
        ["Gladiator's Spirit"] = [Model("Parry")],
        ["Mask of Mindless Violence"] = [Model("Easy to Hit"), Attacks("Hit Bonus", "Rage")],
        ["Eldritch Inscriptions"] = [Attacks("First Strike (Hatred, Zeal)")],
        ["Bronze Backbone"] = [Attacks("First Strike (Hatred)")],
        ["Strigoi"] = [Attacks("First Strike (Hatred)"), new Grant(["Regeneration (4+)"], If: u => !u.Mounted)],
        ["Wrath"] = [new Grant(Attacks: ["First Strike (Hatred)"], Tag: "Path Of The Favoured")],
        ["Venom Sacs"] = [Attacks("Poison Attacks")],
        ["Eternal Duellist"] = [Attacks("Ignore Parry", "Reroll Ones")],
        ["True Thirst"] = [Attacks("Unholy Appetite")],
        ["Height of Hubris"] = [Attacks("First Strike (Hatred, Multiple Wounds (2))")],
        ["Monster Hunter"] = [Attacks("Multiple Wounds (2, towards Height 4-5)")],
        ["Monster Seeker"] = [Attacks("Multiple Wounds (2, towards Height 3-5)")],
        ["Trolleater"] = [Attacks("Multiple Wounds (2, towards Height 3-3)"), Model("Regeneration (5+)")],
        ["Tribal Warspear"] = [Attacks("Multiple Wounds (D3, towards Height 4-5)")],
        ["Khagadai's Legacy"] = [Attacks("Multiple Wounds (D3)")],
        ["Rune of Destruction"] = [Attacks("Multiple Wounds (D3)")],
        ["Heart-Ripper"] = [Attacks("Lethal Strike", "Hits At Least (3+)")],
        ["Horn of Bragh"] = [Model("Dying Blow"), Attacks("Fury")],
    };

    private static string Key(string name) => name.Replace('’', '\'');

    public static bool IsSource(string name) => Grants.ContainsKey(Key(name));

    public static MeleeUnit Apply(MeleeUnit unit)
    {
        var model = new List<RuleToken>();
        var rows = unit.Attacks.ToList();
        foreach (var name in unit.Rules.Select(r => Key(r.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            if (!Grants.TryGetValue(name, out var grants)) continue;
            // a weapon or ability written at one part is for that part, otherwise for all that are not the mount
            var written = rows.Any(r => r.Rules.Any(x => Key(x.Name).Equals(name, StringComparison.OrdinalIgnoreCase)));
            foreach (var grant in grants.Where(g => g.If?.Invoke(unit) != false))
            {
                model.AddRange((grant.Model ?? []).Select(RuleToken.Parse));
                if (grant.Attacks is null) continue;
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var mine = grant.Tag is { } tag ? row.Tagged(tag)
                        : written ? row.Rules.Any(x => Key(x.Name).Equals(name, StringComparison.OrdinalIgnoreCase))
                        : !row.Tagged("Mount");
                    if (mine) rows[i] = row with { Rules = [.. row.Rules, .. grant.Attacks.Select(RuleToken.Parse)] };
                }
            }
        }

        // Sainted: always under all Orisons – Discipline 9, +2 Offensive Skill
        var orison = model.Any(r => r.Is("Orison"));
        if (orison)
            rows = rows.Select(r => r.Tagged("Mount") ? r : r with { Off = Math.Min(10, r.Off + 2) }).ToList();

        return unit with
        {
            Attacks = rows,
            Dis = orison ? Math.Max(unit.Dis, 9) : unit.Dis,
            ModelRules = unit.ModelRules.Concat(model).ToList(),
            Rules = unit.Rules.Concat(model).Concat(rows.SelectMany(r => r.Rules).Except(unit.Rules)).ToList(),
        };
    }
}
