using System.Net.Http.Json;
using ProPair.Adapters.NewRecruit.Acl;
using ProPair.Application.Ports;
using ProPair.Domain.Rules;

namespace ProPair.Adapters.NewRecruit.Api;

/// <summary>
/// The French translation, read the way the New Recruit website reads it: without login, one request a day. It is
/// not part of the public data repository. An internal interface – if it changes, the stored copy stays.
/// </summary>
public sealed class TranslationClient(HttpClient http, RulesOptions options) : IForeignNamesSource
{
    private const string Method = "books_get_book_row";

    public async Task<ForeignNames> GetAsync(CancellationToken ct = default)
    {
        // system, book, and no date: the current one
        var body = new { method = Method, @params = new[] { $"{options.GameSystemId}", $"{options.FrenchBookId}", "" } };
        using var response = await http.PostAsJsonAsync($"{options.WebsiteUrl}?m={Method}", body, ct);
        response.EnsureSuccessStatusCode();
        return TranslationTranslator.Translate(await response.Content.ReadAsStringAsync(ct));
    }
}
