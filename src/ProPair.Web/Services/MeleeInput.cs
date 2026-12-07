using ProPair.Contracts;
using ProPair.Domain.Melee;
using ProPair.Domain.Rules;

namespace ProPair.Web.Services;

/// <summary>Reads the unit of a list line out of the rules the server sent for the list.</summary>
public static class MeleeInput
{
    /// <summary>Lines of the list that name a unit the comparison can use.</summary>
    public static IEnumerable<int> Selectable(ListRulesDto? rules) => rules?.Lines
        .Where(l => l.Terms.Any(t => Unit(rules, t.Card) is not null))
        .Select(l => l.Index) ?? [];

    /// <summary>The unit of a line and the card that shows its profile.</summary>
    public static (MeleeUnit Unit, string Card)? Find(ListRulesDto rules, int line)
    {
        foreach (var term in rules.Lines.FirstOrDefault(l => l.Index == line)?.Terms ?? [])
            if (Unit(rules, term.Card) is { } unit) return (unit, term.Card);
        return null;
    }

    private static MeleeUnit? Unit(ListRulesDto rules, string card) =>
        card.StartsWith('@') && rules.Cards.TryGetValue(card, out var dto) && dto.Unit is { } facts
            ? MeleeUnit.From(new ListCard(dto.Name, [], dto.Profile.Select(Section).ToList(),
                new UnitFacts(facts.Character, facts.Models, facts.Base)))
            : null;

    private static ProfileSection Section(ProfileSectionDto s) => new(s.Kind,
        s.Rows.Select(r => new ProfileRow(r.Name, r.Mount is { } m ? new MountRef(m.Name, m.Card, m.Upgrade) : null,
            r.Cells.Select(c => new ProfileCell(c.Label, c.Value, c.Now, c.Conditional)).ToList(),
            r.Rules.Select(Rule).ToList(), r.Tags, r.OpenWeapon)).ToList(),
        s.Rules.Select(Rule).ToList());

    private static RuleRef Rule(RuleRefDto r) => new(r.Name, r.Card, r.Upgrade);
}
