using System.Globalization;
using System.Text.RegularExpressions;
using ProPair.Domain.Rules;

namespace ProPair.Domain.Melee;

/// <param name="Width">Front width × side length in mm.</param>
public readonly record struct ModelBase(int Width, int Length)
{
    public bool Known => Width > 0 && Length > 0;

    public int Wide() => Known ? Width : 25;

    public int Deep() => Known ? Length : 25;

    /// <summary>"25×25", "25x50"; anything else is unknown.</summary>
    public static ModelBase Parse(string text)
    {
        var parts = text.Split('×', 'x', 'X');
        return parts.Length == 2
            && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var w)
            && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)
            ? new ModelBase(w, l)
            : default;
    }

    /// <summary>Same size or a multiple of the rank-and-file base (rules text "Matching Bases").</summary>
    public bool Matches(ModelBase rankAndFile) =>
        !Known || !rankAndFile.Known || (Width % rankAndFile.Width == 0 && Length % rankAndFile.Length == 0);
}

/// <summary>One attacking part of a model: a rider, a mount, a weapon row.</summary>
public sealed record MeleeAttackRow(string Name, int Att, int Off, int Str, int AP, int Agi,
    IReadOnlyList<RuleToken> Rules)
{
    /// <summary>Agility before weapons and upgrades.</summary>
    public int PrintedAgi { get; init; } = Agi;
    public int PrintedStr { get; init; } = Str;
    public int PrintedAP { get; init; } = AP;
    public bool OpenWeapon { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public bool Tagged(string tag) => Tags.Contains(tag, StringComparer.OrdinalIgnoreCase);

    /// <summary>Several identical parts of one model share a row, counted in its name: "Wretched One (2)".</summary>
    public int Parts { get; } = CountIn(Name);

    private static int CountIn(string name) =>
        Regex.Match(name, @"\((\d{1,2})\)$") is { Success: true } count
            ? Math.Clamp(int.Parse(count.Groups[1].Value, CultureInfo.InvariantCulture), 1, 12)
            : 1;
}

/// <summary>What the melee needs of a unit or character of an army list, as the list makes it.</summary>
/// <param name="Models">Number of models (a character: 1).</param>
/// <param name="ModelRules">Rules of the whole model (blocks Global, Defensive, Offensive); attack rules sit at their row.</param>
/// <param name="Rules">Every rule of the model, including those of the attack rows.</param>
/// <param name="Unmodelled">Rules and values that are not considered in the calculation.</param>
public sealed record MeleeUnit(string Name, bool Character, int Models, int Height, ModelBase Base, int Hp, int Def,
    int Res, int Arm, int Dis, IReadOnlyList<MeleeAttackRow> Attacks, IReadOnlyList<RuleToken> ModelRules,
    IReadOnlyList<RuleToken> Rules, IReadOnlyList<string> Unmodelled)
{
    // Sylvan Blades are Paired Weapons
    private static readonly string[] TwoHanded = ["Great Weapon", "Halberd", "Paired Weapons", "Sylvan Blades"];

    public bool Has(string rule) => Rules.Any(r => r.Is(rule));

    /// <summary>Centauroid or Mount.</summary>
    public bool Mounted { get; init; }

    public bool ShieldAddsArmour { get; init; }

    /// <summary>The upgrade, also by the names army books give it (Bannerman, Anurarch Destined).</summary>
    public bool BattleStandard => Has("Bannerman") || Has("Like the Tyrants of Old")
        || Rules.Any(r => r.Name.StartsWith("Battle Standard Bearer", StringComparison.OrdinalIgnoreCase));

    /// <summary>Lance Formation: three files form a Proper Rank.</summary>
    public bool LanceFormation => Has("Lance Formation");

    public bool StandsAlone => Has("Solitary") || Has("Towering Presence");

    public bool Joins => (Character || Has("Attached")) && !StandsAlone;

    public bool IsMainUnit => !Character && !Has("Attached") && !StandsAlone;

    public bool CanCrush => Attacks.Any(a => a.Att > 0 && a.Rules.Concat(ModelRules).Any(RuleEffects.GivesCrush));

    public int DefaultWidth => LanceFormation ? 3 : Tables.FullRankWidth(Height);

    /// <summary>"Shield", also written together with the weapon: "Spear and Shield".</summary>
    public bool HasShield => Has("Shield") || Rules.Any(r => r.Name.EndsWith(" and Shield", StringComparison.OrdinalIgnoreCase));

    /// <summary>No Shield against Melee Attacks with a Two-Handed weapon.</summary>
    public bool UsesShield => HasShield && (Has("Hand-and-a-Half") || !Wields(TwoHanded));

    /// <summary>Parry: by rule, or a Hand Weapon with a Shield at Height 1–3.</summary>
    // Hand-and-a-Half: its weapons count as a Hand Weapon for the Shield
    public bool Parry => Has("Parry") || (UsesShield && Height is >= 1 and <= 3
        && (Has("Hand-and-a-Half") || (!Wields(TwoHanded) && !Wields("Spear", "Lance", "Light Lance"))));

    private bool Wields(params string[] weapons) => Rules.Any(r => !r.Is("Lance Formation")
        && weapons.Any(w => r.Is(w) || r.Name.StartsWith(w + " and ", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The best Special Save of this name against an attack with these attributes, 7 if none.</summary>
    public int Save(string name, bool magical = false, bool flaming = false) => Rules
        .Where(r => r.Is(name) && r.SaveValue() is not null && RuleEffects.Applies(r.Against(), magical, flaming))
        .Select(r => r.SaveValue()!.Value).DefaultIfEmpty(7).Min();

    /// <summary>
    /// Army books name a Great Weapon together with something else ("Crossbow (4+) and Great Weapon"): each counts.
    /// </summary>
    private static IEnumerable<RuleToken> Tokens(RuleRef rule) =>
        (rule.Name.Contains("Great Weapon", StringComparison.OrdinalIgnoreCase) ? rule.Name.Split(" and ") : [rule.Name])
        .Select(RuleToken.Parse);

    /// <summary>Builds the melee view from the card of a list line. Null: the card has no fighting profile.</summary>
    public static MeleeUnit? From(ListCard card)
    {
        if (card.Unit is not { } facts) return null;
        var global = card.Profile.FirstOrDefault(s => s.Kind == "Global");
        var defensive = card.Profile.FirstOrDefault(s => s.Kind == "Defensive");
        var offensive = card.Profile.FirstOrDefault(s => s.Kind == "Offensive");
        if (defensive?.Rows.Count is not > 0 || offensive?.Rows.Count is not > 0) return null;

        var unmodelled = new List<string>();
        int Number(IEnumerable<ProfileRow> rows, string label)
        {
            var cell = rows.SelectMany(r => r.Cells).FirstOrDefault(c => c.Label == label);
            var text = cell is null ? "" : cell.Now ?? cell.Value;
            if (int.TryParse(text.TrimEnd('"'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return n;
            if (text.Length > 0 && text != "-" && text != "–") unmodelled.Add($"{label} {text}");
            return 0;
        }

        static int Printed(ProfileRow row, string label) =>
            int.TryParse(row.Cells.FirstOrDefault(c => c.Label == label)?.Value, out var n) ? n : 0;

        var attacks = offensive.Rows.Select(r => new MeleeAttackRow(r.Name,
            Number([r], "Att"), Number([r], "Off"), Number([r], "Str"), Number([r], "AP"), Number([r], "Agi"),
            r.Rules.SelectMany(Tokens).ToList())
        {
            PrintedAgi = Printed(r, "Agi"),
            PrintedStr = Printed(r, "Str"),
            PrintedAP = Printed(r, "AP"),
            OpenWeapon = r.OpenWeapon,
            Tags = r.Tags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
        }).ToList();
        var modelRules = card.Profile.SelectMany(s => s.Rules).SelectMany(Tokens).ToList();
        // the army books give the Aegis of a model as a value of its profile ("Aeg 5+")
        var aegis = defensive.Rows.SelectMany(r => r.Cells).FirstOrDefault(c => c.Label == "Aeg");
        if ((aegis?.Now ?? aegis?.Value) is { } save && Regex.IsMatch(save, @"^[1-6]\+$"))
            modelRules.Add(new RuleToken("Aegis", save));
        var rules = modelRules.Concat(attacks.SelectMany(a => a.Rules)).ToList();
        var height = global is null ? 1 : Number(global.Rows, "Hgt");

        var unit = new MeleeUnit(card.Name, facts.Character, Math.Max(1, facts.Models), height,
            ModelBase.Parse(facts.Base), Math.Max(1, Number(defensive.Rows, "HP")), Number(defensive.Rows, "Def"),
            Number(defensive.Rows, "Res"), Number(defensive.Rows, "Arm"),
            global is null ? 0 : Number(global.Rows, "Dis"), attacks, modelRules, rules, unmodelled)
        {
            Mounted = attacks.Any(a => a.Tagged("Mount") || a.Tagged("Centauroid")),
        };
        // the army books mark the +1 of a Shield as conditional, so it is not in the value yet
        unit = unit with
        {
            ShieldAddsArmour = defensive.Rows.SelectMany(r => r.Cells)
                .Any(c => c.Label == "Arm" && c.Conditional is not null),
        };
        return unit.UsesShield && unit.ShieldAddsArmour ? unit with { Arm = unit.Arm + 1 } : unit;
    }
}
