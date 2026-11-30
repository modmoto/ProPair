namespace ProPair.Domain.Rules;

/// <summary>Rules of one army, as far as an army list can point at them. Reference data, replaced as a whole.</summary>
/// <param name="Cards">Everything with something to read (rules, equipment, items, spells, mounts), by key.</param>
/// <param name="Names">Name as in <see cref="RuleName.Of"/> → card key, for names a unit does not carry itself.</param>
public sealed record ArmyRules(
    string ArmyId,
    IReadOnlyList<UnitRules> Units,
    IReadOnlyDictionary<string, RuleCard> Cards,
    IReadOnlyDictionary<string, string> Names);

/// <param name="Models">Profiles the unit always has; mounts and the like come with their option.</param>
public sealed record UnitRules(string Name, IReadOnlyList<ModelProfile> Models, IReadOnlyList<UnitOption> Options);

/// <summary>Something a unit can be given. Options below it belong to it ("Standard Bearer (Rending Banner)").</summary>
/// <param name="Card">Null: nothing to read, e.g. a group of spells.</param>
/// <param name="Models">Profiles the option brings along (mounts).</param>
public sealed record UnitOption(string Name, string? Card, IReadOnlyList<ModelProfile> Models, IReadOnlyList<UnitOption> Options);

public sealed record RuleCard(string Name, IReadOnlyList<RuleSection> Sections, IReadOnlyList<ModelProfile> Models);

/// <param name="Kind">What it is in the army book, e.g. "Rule", "Melee Weapon", "Spell".</param>
public sealed record RuleSection(string Title, string Kind, IReadOnlyList<RuleField> Fields);

/// <param name="Label">Empty for the plain description.</param>
public sealed record RuleField(string Label, IReadOnlyList<TextRun> Text);

/// <summary>A piece of formatted text; "\n" alone is a line break.</summary>
/// <param name="Card">The rule this piece names.</param>
public sealed record TextRun(string Text, bool Bold = false, bool Italic = false, string? Card = null);

/// <summary>Characteristics and special rules of one model of a unit.</summary>
public sealed record ModelProfile(string Name, IReadOnlyList<StatLine> Lines, IReadOnlyList<RuleRef> Rules);

/// <param name="Kind">"Global", "Defensive", "Offensive" or "Size".</param>
public sealed record StatLine(string Kind, string Name, IReadOnlyList<Stat> Stats);

public sealed record Stat(string Label, string Value);

/// <param name="Name">As written where it is used, e.g. "Stomp Attack (1)".</param>
public sealed record RuleRef(string Name, string? Card);
