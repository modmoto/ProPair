using System.Text.Json;
using ProPair.Domain.Rules;

namespace ProPair.Adapters.NewRecruit.Acl;

/// <summary>
/// Anti-corruption layer for the translation of New Recruit: one dictionary "English text → translation" with names
/// and whole rules mixed, wrapped as text inside the answer. Only what can be a name is kept.
/// </summary>
public static class TranslationTranslator
{
    private const int MaxNameLength = 60;

    /// <summary>Empty if the answer is not what we know (an error, another shape).</summary>
    public static ForeignNames Translate(string answer)
    {
        using var outer = JsonDocument.Parse(answer);
        if (outer.RootElement.ValueKind != JsonValueKind.Object
            || !outer.RootElement.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
            return ForeignNames.None;

        using var inner = JsonDocument.Parse(content.GetString()!);
        if (!inner.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            return ForeignNames.None;

        return ForeignNames.From(data.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.String)
            .Select(p => (English: p.Name.Trim(), Foreign: p.Value.GetString()!.Trim()))
            .Where(t => IsName(t.English) && IsName(t.Foreign))
            .ToList());
    }

    private static bool IsName(string text) =>
        text.Length is > 0 and <= MaxNameLength && !text.Contains('<') && text.Any(char.IsLetter);
}
