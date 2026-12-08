using ProPair.Contracts;
using ProPair.Domain.Melee;

namespace ProPair.Web.Services;

public sealed class MeleePicked
{
    private readonly Dictionary<MeleeUnit, (int Line, string Card)> _from = new(ReferenceEqualityComparer.Instance);
    private readonly ListRulesDto _rules;
    private readonly List<MeleeUnit> _units = [];

    private MeleePicked(PlayerDto player, ListRulesDto rules) => (Player, _rules) = (player, rules);

    public PlayerDto Player { get; }

    public IReadOnlyList<MeleeUnit> Units => _units;

    public int Line(MeleeUnit unit) => _from[unit].Line;

    public (ListRulesDto Rules, string Card) Card(MeleeUnit unit) => (_rules, _from[unit].Card);

    public static async Task<MeleePicked?> LoadAsync(ListRulesStore store, PlayerDto player, IEnumerable<int> lines)
    {
        if (await store.GetAsync(player) is not { } rules) return null;
        var picked = new MeleePicked(player, rules);
        foreach (var line in lines.Order())
        {
            if (MeleeInput.Find(rules, line) is not { } found) continue;
            picked._units.Add(found.Unit);
            picked._from[found.Unit] = (line, found.Card);
        }

        return picked._units.Count == 0 ? null : picked;
    }
}
