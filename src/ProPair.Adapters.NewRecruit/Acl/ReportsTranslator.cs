using System.Text.Json.Nodes;
using ProPair.Domain.Accuracy;

namespace ProPair.Adapters.NewRecruit.Acl;

/// <summary>
/// Turns the answer of the New Recruit endpoint <c>reports</c> into played games.
///
/// UNVERIFIED SHAPE: the endpoint was seen to return one record per game with both players, their scores (VP, BPObj,
/// Turns, …), the round (sometimes missing, then -1), the date and the player aliases (design: list-analysis.md,
/// "Data"), but the exact field names were never written down. This translator assumes
/// <c>[{ "round": 2, "date": "…", "players": [{ "alias": "Name", "score": { "VP": 1500 } }, { … }] }]</c>, also
/// wrapped in an object (<c>{ "reports": [ … ] }</c>). Check it with
/// <c>dotnet run --project src/ProPair.Adapters.Sync -- explore-call &lt;folder&gt; reports '{"id":"…"}'</c> and fix
/// this one class. Points are the victory points (VP); only their share counts, see ResultBands.
/// </summary>
public static class ReportsTranslator
{
    public static IReadOnlyList<GameResult> Translate(JsonNode? response)
    {
        var records = response switch
        {
            JsonArray array => array,
            JsonObject obj => (obj["reports"] ?? obj["games"] ?? obj["matches"]) as JsonArray ?? [],
            _ => [],
        };

        var games = new List<GameResult>();
        foreach (var record in records.OfType<JsonObject>())
        {
            if (record["players"] is not JsonArray { Count: 2 } players) continue;
            if (players[0] is not JsonObject a || players[1] is not JsonObject b) continue;
            var nameA = Name(a);
            var nameB = Name(b);
            if (nameA is null || nameB is null) continue;
            if (Points(a) is not { } pointsA || Points(b) is not { } pointsB) continue;

            var round = record["round"]?.GetValueKind() == System.Text.Json.JsonValueKind.Number ? record["round"]!.GetValue<int>() : -1;
            games.Add(new GameResult(round > 0 ? round : null, nameA, nameB, pointsA, pointsB, Date(record["date"])));
        }
        return games;
    }

    private static string? Name(JsonObject player) =>
        (player["alias"] ?? player["name"])?.ToString() is { } name && name.Trim().Length > 0 ? name.Trim() : null;

    private static decimal? Points(JsonObject player) =>
        player["score"] is JsonObject score && (score["VP"] ?? score["vp"]) is { } vp
        && decimal.TryParse(vp.ToString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value : null;

    private static DateTimeOffset? Date(JsonNode? node) =>
        node is not null && DateTimeOffset.TryParse(node.ToString(), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var date) ? date : null;
}
