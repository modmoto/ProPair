using System.Net.Http.Json;
using System.Text.Json.Serialization;
using ProPair.Application.Ports;

namespace ProPair.Adapters.NewRecruit.Api;

/// <summary>
/// The tournament ranking, read the way the New Recruit website reads it: without login, once a day. An internal
/// interface – if it changes, the stored MMR stays.
/// </summary>
public sealed class LadderClient(HttpClient http, RulesOptions options) : IMmrSource
{
    private const string Method = "ladder_get_paginated";
    private const int PageSize = 1000;

    public async Task<IReadOnlyList<SourceMmr>> GetAsync(string gameSystemId, CancellationToken ct = default)
    {
        var result = new List<SourceMmr>();
        if (!NewRecruitSystems.Ids.TryGetValue(gameSystemId, out var system)) return result;
        for (var offset = 0; ;)
        {
            // system, ranking, page size, country, offset, search
            var body = new { method = Method, @params = new object?[] { system, "tourny", PageSize, null, offset, "" } };
            using var response = await http.PostAsJsonAsync($"{options.WebsiteUrl}?m={Method}", body, ct);
            response.EnsureSuccessStatusCode();
            var page = await response.Content.ReadFromJsonAsync<Page>(ct);
            var entries = page?.Entries ?? [];

            foreach (var e in entries)
                if (e.Login is { } login && e.Elo?.GetValueOrDefault($"{system}")?.Tourny?.Elo is { } elo)
                    result.Add(new SourceMmr(login, elo));

            offset += entries.Count;
            if (entries.Count == 0 || offset >= page!.Total) return result;
            await Task.Delay(400, ct);
        }
    }

    private sealed record Page(
        [property: JsonPropertyName("entries")] List<Entry>? Entries,
        [property: JsonPropertyName("total")] int Total);

    private sealed record Entry(
        [property: JsonPropertyName("login")] string? Login,
        [property: JsonPropertyName("elo")] Dictionary<string, Rankings>? Elo);

    private sealed record Rankings([property: JsonPropertyName("tourny")] Ranking? Tourny);

    private sealed record Ranking([property: JsonPropertyName("elo")] double? Elo);
}
