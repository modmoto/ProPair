using System.Text.RegularExpressions;

namespace ProPair.Domain.Rules;

/// <summary>How names are compared between army lists and army books.</summary>
public static partial class RuleName
{
    /// <summary>Case, apostrophes and spacing do not count.</summary>
    public static string Of(string name) =>
        Spaces().Replace(name.Replace('’', '\'').Replace('‘', '\''), " ").Trim().ToLowerInvariant();

    /// <summary>Without a trailing value: "Stomp Attack (1)" → "Stomp Attack".</summary>
    public static string Base(string name) => TrailingValue().Replace(name, "").Trim();

    /// <summary>The name, then what its singular could look like: lists count units ("10 Greybeards", "3 Great Bats").</summary>
    public static IEnumerable<string> Forms(string name)
    {
        var key = Of(name);
        yield return key;
        foreach (var (ending, instead) in Plurals)
            if (key.Length > ending.Length && key.EndsWith(ending, StringComparison.Ordinal))
                yield return key[..^ending.Length] + instead;

        // "Knights of the Realm": the counted word is not the last one
        var words = key.Split(' ');
        for (var i = 0; i < words.Length - 1; i++)
            if (words[i].Length > 1 && words[i][^1] == 's')
                yield return string.Join(' ', words.Select((w, j) => j == i ? w[..^1] : w));
    }

    private static readonly (string, string)[] Plurals =
        [("ies", "y"), ("ves", "f"), ("men", "man"), ("es", ""), ("s", "")];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\([^()]*\)\s*$")]
    private static partial Regex TrailingValue();
}
