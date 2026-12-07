using System.Globalization;
using System.Text.RegularExpressions;

namespace ProPair.Domain.Melee;

/// <summary>A rule as an army list writes it: "Aegis (5+, against Flaming Attacks)" → name and bracket.</summary>
public sealed partial record RuleToken(string Name, string Args)
{
    public static RuleToken Parse(string text)
    {
        var open = text.IndexOf('(');
        if (open < 0) return new RuleToken(text.Trim(), "");
        var close = text.LastIndexOf(')');
        return new RuleToken(text[..open].Trim(), text[(open + 1)..(close > open ? close : text.Length)].Trim());
    }

    public bool Is(string name) => string.Equals(Name, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Bracket parts split at commas outside inner brackets.</summary>
    public IEnumerable<string> Parts()
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i <= Args.Length; i++)
        {
            if (i < Args.Length && Args[i] == '(') depth++;
            if (i < Args.Length && Args[i] == ')') depth--;
            if (i < Args.Length && (Args[i] != ',' || depth > 0)) continue;
            var part = Args[start..i].Trim();
            if (part.Length > 0) yield return part;
            start = i + 1;
        }
    }

    public bool Conditional => Args.Contains("against", StringComparison.OrdinalIgnoreCase)
        || Args.Contains("towards", StringComparison.OrdinalIgnoreCase)
        || Args.Contains("Shooting", StringComparison.OrdinalIgnoreCase)
        || Args.Contains(" if ", StringComparison.OrdinalIgnoreCase)
        || Args.StartsWith("if ", StringComparison.OrdinalIgnoreCase);

    public bool CountsAgainst(MeleeUnit target)
    {
        if (!Conditional) return true;
        var characters = Args.Contains("Characters", StringComparison.OrdinalIgnoreCase) && target.Character;
        var fly = Args.Contains("against Fly", StringComparison.OrdinalIgnoreCase) && target.Has("Fly");
        var height = HeightRange().Match(Args) is { Success: true } m
            && target.Height >= int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)
            && target.Height <= int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        return characters || fly || height;
    }

    /// <summary>"Aegis (5+, against Flaming Attacks)" → "Flaming Attacks"; empty without a condition.</summary>
    public string Against()
    {
        var at = Args.IndexOf("against", StringComparison.OrdinalIgnoreCase);
        return at < 0 ? "" : Args[(at + 7)..].Trim().TrimEnd(')').Trim();
    }

    /// <summary>"5+" → 5.</summary>
    public int? SaveValue()
    {
        var m = Save().Match(Args);
        return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The average of a number or dice in brackets: "2", "D3", "D6", "D6+1", "2D6".</summary>
    public double? Average()
    {
        var m = Dice().Match(Args.Split(',')[0].Trim());
        if (!m.Success) return null;
        var count = m.Groups[1].Length == 0 ? 1 : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (m.Groups[2].Length == 0) return count;
        var sides = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var plus = m.Groups[3].Length == 0 ? 0 : int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return count * (sides + 1) / 2.0 + plus;
    }

    /// <summary>The average of the number or dice when no result counts for more than <paramref name="cap"/>.</summary>
    public double? CappedAverage(int cap) => Outcomes(cap)?.Average();

    public IReadOnlyList<int>? Outcomes(int cap = int.MaxValue)
    {
        var m = Dice().Match(Args.Split(',')[0].Trim());
        if (!m.Success) return null;
        var count = m.Groups[1].Length == 0 ? 1 : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (m.Groups[2].Length == 0) return [Math.Min(count, cap)];
        var sides = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var plus = m.Groups[3].Length == 0 ? 0 : int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        var sums = new List<int> { plus };
        for (var i = 0; i < count; i++) sums = sums.SelectMany(s => Enumerable.Range(1, sides).Select(face => s + face)).ToList();
        return sums.Select(s => Math.Min(s, cap)).ToList();
    }

    public bool Bounded
    {
        get
        {
            var m = Dice().Match(Args.Split(',')[0].Trim());
            if (!m.Success) return true;
            bool Within(int group, int max) => m.Groups[group].Length == 0
                || (int.TryParse(m.Groups[group].Value, CultureInfo.InvariantCulture, out var n) && n <= max);
            return Within(1, m.Groups[2].Length == 0 ? 50 : 3) && Within(2, 12) && Within(3, 50);
        }
    }

    [GeneratedRegex(@"Height\s*\(?(\d)\s*[-–]+\s*(\d)", RegexOptions.IgnoreCase)]
    private static partial Regex HeightRange();

    [GeneratedRegex(@"^(\d+)\+")]
    private static partial Regex Save();

    [GeneratedRegex(@"^(\d*)(?:D(\d+))?(?:\s*\+\s*(\d+))?$", RegexOptions.IgnoreCase)]
    private static partial Regex Dice();
}
