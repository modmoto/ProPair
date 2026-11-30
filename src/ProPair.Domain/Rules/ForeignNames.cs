using System.Globalization;
using System.Text;

namespace ProPair.Domain.Rules;

/// <summary>
/// Names of units and upgrades in another language (French), to recognise lists written in it. The rules shown stay
/// the English ones.
/// </summary>
/// <param name="English">Foreign name as in <see cref="Key"/> → the English names it can stand for.</param>
public sealed record ForeignNames(IReadOnlyDictionary<string, IReadOnlyList<string>> English)
{
    public static readonly ForeignNames None = new(new Dictionary<string, IReadOnlyList<string>>());

    /// <param name="translations">English name and its translation.</param>
    public static ForeignNames From(IEnumerable<(string English, string Foreign)> translations) => new(translations
        .GroupBy(t => Key(t.Foreign), t => t.English)
        .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Distinct().ToList()));

    /// <summary>Lists are typed with and without accents.</summary>
    public static string Key(string name) => string.Concat(RuleName.Of(name).Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    /// <summary>The English names behind a foreign one, also behind its plural; empty if it is none.</summary>
    public IReadOnlyList<string> Find(string name)
    {
        foreach (var form in RuleName.Forms(name))
            if (English.TryGetValue(Key(form), out var english))
                return english;
        return [];
    }
}
