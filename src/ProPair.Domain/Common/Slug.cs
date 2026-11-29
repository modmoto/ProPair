using System.Globalization;
using System.Text;

namespace ProPair.Domain.Common;

/// <summary>Readable URL part: lower case latin letters and digits, words separated by single hyphens.</summary>
public static class Slug
{
    public const int MaxLength = 60;

    /// <summary>Letters that do not decompose into a latin letter plus accents.</summary>
    private static readonly Dictionary<char, string> Special = new()
    {
        ['ß'] = "ss", ['æ'] = "ae", ['œ'] = "oe", ['ø'] = "o", ['ł'] = "l", ['đ'] = "d", ['ð'] = "d", ['þ'] = "th", ['ı'] = "i",
    };

    /// <param name="fallback">Used when the text has no latin letter or digit at all.</param>
    public static string From(string text, string fallback)
    {
        var slug = new StringBuilder();
        var gap = false;
        foreach (var raw in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark) continue; // accents
            var part = Special.TryGetValue(raw, out var special) ? special
                : char.IsAsciiLetterOrDigit(raw) ? raw.ToString()
                : null;
            if (part is null)
            {
                gap = slug.Length > 0;
                continue;
            }
            if (gap) slug.Append('-');
            gap = false;
            slug.Append(part);
        }
        if (slug.Length > MaxLength) slug.Length = MaxLength;
        var result = slug.ToString().TrimEnd('-');
        return result.Length > 0 ? result : fallback;
    }

    /// <summary>The wanted slug, or "wanted-2", "wanted-3", … until one is free.</summary>
    public static string Numbered(string wanted, int attempt) => attempt <= 1 ? wanted : $"{wanted}-{attempt}";

    public static string Unique(string wanted, Func<string, bool> taken)
    {
        var attempt = 1;
        while (taken(Numbered(wanted, attempt))) attempt++;
        return Numbered(wanted, attempt);
    }
}
