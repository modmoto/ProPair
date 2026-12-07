using System.Globalization;
using System.Text.RegularExpressions;

namespace ProPair.Domain.Melee;

// Afflict (X): what units in contact with such a model suffer; each X once, different ones add up.
public static partial class Afflict
{
    public static MeleeUnit Apply(MeleeUnit unit, IEnumerable<RuleToken> afflictions)
    {
        var changes = afflictions
            .DistinctBy(r => r.Args.Replace(" ", ""), StringComparer.OrdinalIgnoreCase)
            .SelectMany(r => Change().Matches(r.Args.Replace('−', '-')))
            .GroupBy(m => m.Groups[2].Value.ToLowerInvariant(),
                m => int.Parse(m.Groups[1].Value.Replace(" ", ""), CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.Sum());
        if (changes.Count == 0) return unit;

        int With(int value, string stat) => value > 0 ? Math.Max(0, value + changes.GetValueOrDefault(stat)) : value;
        return unit with
        {
            Def = With(unit.Def, "df"),
            Arm = With(unit.Arm, "arm"),
            Dis = With(unit.Dis, "di"),
            Attacks = unit.Attacks.Select(a => a with
            {
                Off = With(a.Off, "of"),
                Agi = With(a.Agi, "ag"),
                PrintedAgi = With(a.PrintedAgi, "ag"),
            }).ToList(),
        };
    }

    [GeneratedRegex(@"([+-]\s*\d+)\s*(Di|Df|Of|Ag|Arm)", RegexOptions.IgnoreCase)]
    private static partial Regex Change();
}
