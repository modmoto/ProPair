using System.Text.Json;
using ProPair.Contracts;

namespace ProPair.Web.Services;

public sealed record OpponentEntry(Guid Id, string Name, ProgressDto Team, ProgressDto? Mine);

/// <summary>
/// The opponents of a preparation with their progress, for switching between them. The last answer is kept on the
/// device so the switch also works without network.
/// </summary>
public sealed class Overviews(ProPairApi api, Preferences store)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string Key(string token) => $"opponents.{token}";

    /// <summary>Server first, otherwise the copy on the device; null when there is neither.</summary>
    public async Task<IReadOnlyList<OpponentEntry>?> OpponentsAsync(string token, Guid? me)
    {
        try { return await RememberAsync(token, await api.GetPreparationAsync(token, me)); }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            return await CachedAsync(token);
        }
    }

    public async Task<IReadOnlyList<OpponentEntry>?> CachedAsync(string token)
    {
        var json = await store.GetStringAsync(Key(token));
        try { return json is null ? null : JsonSerializer.Deserialize<List<OpponentEntry>>(json, Json); }
        catch (JsonException) { return null; }
    }

    public async Task<IReadOnlyList<OpponentEntry>> RememberAsync(string token, PreparationDto preparation)
    {
        var entries = preparation.Opponents
            .Select(o => new OpponentEntry(o.Participant.Id, o.Participant.Name, o.Team, o.Mine)).ToList();
        await store.SetStringAsync(Key(token), JsonSerializer.Serialize(entries, Json));
        return entries;
    }
}
