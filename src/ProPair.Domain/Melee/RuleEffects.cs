using System.Text.RegularExpressions;

namespace ProPair.Domain.Melee;

/// <summary>
/// What the melee calculation knows about rules, by name. A rule is <b>modelled</b> (the calculation changes with it),
/// <b>without effect</b> in one round of melee, or unknown – unknown rules are listed as "not considered" and never
/// guessed. Written for the rules text of the current T9A edition.
/// </summary>
public static partial class RuleEffects
{
    private static readonly HashSet<string> Modelled = new(StringComparer.OrdinalIgnoreCase)
    {
        "Hatred", "Zeal", "Fury", "Poison Attacks", "Lethal Strike", "Multiple Wounds", "Divine Attacks",
        "Flaming Attacks", "Toxic Attacks", "Impact Hits", "Stomp Attack", "Devastating Charge",
        "First Strike", "Lance", "Light Lance", "Lance Formation", "Shield", "Spear and Shield", "Parry", "Aegis", "Regeneration", "Standard Bearer", "Battle Standard Bearer",
        "Stubborn", "Unstable", "Light Troops", "Fight in Extra Rank", "Spear", "Distracting", "Courageous", "Battle Fever", "Beacon of Courage", "Commanding Presence", "Bodyguard",
        "Crush Attack", "Giant Slayer", "Repent!", "Grind Attack", "Extra Support", "Artistry of Death", "Bastard Sword",
        "Sylvan Blades", "Guardian Patu", "Elven Finesse", "Attached", "Unholy Appetite", "Spiked Shield", "Resistance",
        "Weakness", "Life is Cheap", "Shield Wall", "Sheltering Standard", "Pride", "Knight Banneret", "Weapon Master",
        "Dying Blow", "Rage", "Afflict", "Nobility", "Acid Blood", "Diseased",
        "Sacred Aquila", "Mirror Scales", "Burning Armour", "Fire Rats", "Furs on Fire!", "Rune of Retribution",
    };

    /// <summary>Rules that have no effect on the numbers of one round of melee (movement, shooting, magic, panic, …).</summary>
    private static readonly HashSet<string> WithoutEffect = new(StringComparer.OrdinalIgnoreCase)
    {
        "Fearless", "Swiftstride", "Strider", "Solitary", "Undead", "Disciplined", "Terror", "Horror", "Fly",
        "Vanguard", "Scout", "Skirmisher", "Insignificant", "Unruly", "Magical Attacks", "Great Weapon", "Hand Weapon",
        "Paired Weapons", "Halberd", "Two-Handed", "Hand-and-a-Half", "Hard Target", "Halberd and Shield", "Primal Instinct", "Pack Tactics",
        "Feigned Flight", "Hit and Run", "Ghost Step", "Autonomous", "General", "Attached", "Supernal", "Communal Bond",
        "Ambush", "Accurate", "Quick to Fire", "Stand and Shoot", "March and Shoot", "Wizard Apprentice",
        "Wizard Adept", "Wizard Master", "Mount", "Musician", "Champion", "War Platform", "Unmodifiable", "Bow",
        "Crossbow", "Sling", "Shield", "Innate Weapons", "Spear and Shield", "Longbow", "Sylvan Bow", "Throwing Weapons", "Press of Ranks", "Shoot in Extra Rank", "Artillery", "Psychic Attacks",
        // pursuit, charge range, Panic Tests
        "Frenzy", "Scent of Blood", "Banner of Courage",
    };

    // without its value the list line does not say what it gives
    private static readonly HashSet<string> NeedsValue = new(StringComparer.OrdinalIgnoreCase)
    {
        "Impact Hits", "Stomp Attack", "Grind Attack", "Devastating Charge", "First Strike", "Multiple Wounds", "Extra Support",
        "Aegis", "Regeneration", "Afflict",
    };

    /// <summary>Conditions of a Special Save the calculation can read.</summary>
    public static bool Understands(string against) => against.Length == 0 || against.ToLowerInvariant() is
        "melee attacks" or "magical attacks" or "non-magical attacks" or "flaming attacks" or "non-flaming attacks";

    /// <summary>Does a Special Save with this condition work against an attack with these attributes?</summary>
    public static bool Applies(string against, bool magical, bool flaming) => against.ToLowerInvariant() switch
    {
        "" or "melee attacks" => true,
        "magical attacks" => magical,
        "non-magical attacks" => !magical,
        "flaming attacks" => flaming,
        "non-flaming attacks" => !flaming,
        _ => false,
    };

    public static bool IsKnown(string name) =>
        Modelled.Contains(name) || WithoutEffect.Contains(name) || JoinedEffects.IsSource(name) || OwnEffects.IsSource(name);

    public static bool GivesCrush(RuleToken rule) =>
        rule.Is("Crush Attack") || rule.Is("Giant Slayer") || rule.Is("Repent!");

    /// <summary>Rules of the unit that the calculation does not consider (unknown, or with a condition it does not read).</summary>
    public static IReadOnlyList<string> NotConsidered(MeleeUnit unit) => unit.Rules
        .Where(r => !IsKnown(r.Name) || (r.Conditional && !(r.Is("Aegis") || r.Is("Regeneration")) && Modelled.Contains(r.Name))
            || ((r.Is("Aegis") || r.Is("Regeneration")) && !Understands(r.Against()))
            || (r.Args.Length == 0 && NeedsValue.Contains(r.Name)))
        .Select(r => r.Args.Length == 0 ? r.Name : $"{r.Name} ({r.Args})")
        .Concat(unit.Unmodelled)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>Characteristic changes in a bracket: "+2 Str, +2 AP, +1 Agi" or "1 St, 1 AP"; plain rule names are returned as rules.</summary>
    public static (IReadOnlyList<(string Stat, int By)> Changes, IReadOnlyList<RuleToken> Rules) Granted(RuleToken token)
    {
        var changes = new List<(string, int)>();
        var rules = new List<RuleToken>();
        foreach (var part in token.Parts())
        {
            if (Change().Match(part) is { Success: true } m)
            {
                var stat = m.Groups[2].Value.ToLowerInvariant() switch
                {
                    "st" => "Str", "at" => "Att", "of" => "Off", "ag" => "Agi", "df" => "Def", _ => m.Groups[2].Value,
                };
                changes.Add((stat, int.Parse(m.Groups[1].Value.Replace("−", "-").Replace("+", "").Replace(" ", ""))));
            }
            else
                rules.Add(RuleToken.Parse(part));
        }

        return (changes, rules);
    }

    /// <summary>What a charging weapon gives, where the weapon's own text calls it Devastating Charge.</summary>
    public static RuleToken? WeaponCharge(RuleToken weapon) => weapon.Name.ToLowerInvariant() switch
    {
        "lance" => new RuleToken("Devastating Charge", "+2 Str, +2 AP, +1 Agi"),
        "light lance" => new RuleToken("Devastating Charge", "+1 Str, +1 AP"),
        "bastard sword" => new RuleToken("Devastating Charge", "+1 AP"),
        _ => null,
    };

    [GeneratedRegex(@"^([+\-−]?\s*\d+)\s*(Str|St|AP|Agi|Ag|Att|At|Off|Of|Def|Df)$", RegexOptions.IgnoreCase)]
    private static partial Regex Change();
}
