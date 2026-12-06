namespace ProPair.Domain.Rules;

/// <summary>Rules of one army, as far as an army list can point at them. Reference data, replaced as a whole.</summary>
/// <param name="Cards">Everything with something to read (rules, equipment, items, spells, mounts), by key.</param>
/// <param name="Names">Name as in <see cref="RuleName.Of"/> → card key, for names a unit does not carry itself.</param>
/// <param name="Format">Shape of this record when it was built: stored rules of another one are not used.</param>
public sealed record ArmyRules(
    string ArmyId,
    IReadOnlyList<UnitRules> Units,
    IReadOnlyDictionary<string, RuleCard> Cards,
    IReadOnlyDictionary<string, string> Names,
    int Format = 0)
{
    public const int CurrentFormat = 3;
}

/// <param name="Models">Profiles the unit always has; mounts and the like come with their option.</param>
/// <param name="Character">An attachable model (character): it joins other units.</param>
public sealed record UnitRules(string Name, IReadOnlyList<ModelProfile> Models, IReadOnlyList<UnitOption> Options,
    bool Character = false);

/// <summary>Something a unit can be given. Options below it belong to it ("Standard Bearer (Rending Banner)").</summary>
/// <param name="Card">Null: nothing to read, e.g. a group of spells.</param>
/// <param name="Models">Profiles the option brings along (mounts).</param>
/// <param name="Changes">What taking it does to characteristics.</param>
public sealed record UnitOption(string Name, string? Card, IReadOnlyList<ModelProfile> Models, IReadOnlyList<UnitOption> Options,
    IReadOnlyList<StatChange>? Changes = null);

public sealed record RuleCard(string Name, IReadOnlyList<RuleSection> Sections, IReadOnlyList<ModelProfile> Models);

/// <param name="Kind">What it is in the army book, e.g. "Rule", "Melee Weapon", "Spell".</param>
public sealed record RuleSection(string Title, string Kind, IReadOnlyList<RuleField> Fields);

/// <param name="Label">Empty for the plain description.</param>
public sealed record RuleField(string Label, IReadOnlyList<TextRun> Text);

/// <summary>A piece of formatted text; "\n" alone is a line break.</summary>
/// <param name="Card">The rule this piece names.</param>
public sealed record TextRun(string Text, bool Bold = false, bool Italic = false, string? Card = null);

/// <summary>Characteristics, special rules and equipment of one model of a unit, as printed in the army book.</summary>
/// <param name="Mount">The mount this belongs to (rider models: null).</param>
/// <param name="Changes">What the equipment it always has does to its characteristics.</param>
public sealed record ModelProfile(string Name, IReadOnlyList<StatLine> Lines, string? Mount = null,
    IReadOnlyList<StatChange>? Changes = null)
{
    public IEnumerable<RuleRef> AllRules() => Lines.SelectMany(l => l.Rules);
}

/// <param name="Kind">"Global", "Defensive", "Offensive" or "Size".</param>
/// <param name="Rules">Special rules, weapons and attack attributes that belong to these characteristics.</param>
/// <param name="Tags">Words without a rule, e.g. "Mount, Construct".</param>
/// <param name="Carries">What the army book writes at exactly these characteristics, as in <see cref="RuleName.Of"/>.</param>
public sealed record StatLine(string Kind, string Name, IReadOnlyList<Stat> Stats, IReadOnlyList<RuleRef> Rules,
    string Tags = "", IReadOnlyList<string>? Carries = null);

public sealed record Stat(string Label, string Value);

/// <param name="Name">As written where it is used, e.g. "Stomp Attack (1)".</param>
/// <param name="Upgrade">The unit only has it because of its upgrades.</param>
public sealed record RuleRef(string Name, string? Card, bool Upgrade = false);

public enum ChangeKind { Set, Add, AtMost, AtLeast }

/// <summary>What a weapon, item or other upgrade does to one characteristic of the model that carries it.</summary>
/// <param name="Source">The upgrade or weapon, as in <see cref="RuleName.Of"/>: it counts only once per model.</param>
/// <param name="Line">"Global", "Defensive", "Offensive" or "Size".</param>
/// <param name="Weapon">A close combat weapon: with several to choose from, none can be assumed.</param>
/// <param name="ToRider">Changes the rider, not the mount that brings it.</param>
/// <param name="Needs">Only if the model has this many of the source.</param>
/// <param name="Conditional">Only sometimes, e.g. on the charge; the army books mark these.</param>
public sealed record StatChange(string Source, string Line, string Stat, ChangeKind Kind, string Value,
    bool Weapon = false, bool ToRider = false, int Needs = 1, bool Conditional = false);
