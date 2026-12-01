using System.Text.Json;
using ProPair.Contracts;

namespace ProPair.Web.Services;

public sealed record OpponentEntry(string Slug, string Name, ProgressDto Team, ProgressDto? Mine);

/// <summary>
/// The opponents of a preparation with their progress, for switching between them. The last answer is kept on the
/// device so the switch also works without network.
/// </summary>
public sealed class Overviews(ProPairApi api, Preferences store)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string Key(PrepAddress at) => $"opponents.{at.Tournament}.{at.Team}";

    /// <summary>Server first, otherwise the copy on the device; null when there is neither or no access.</summary>
    public async Task<IReadOnlyList<OpponentEntry>?> OpponentsAsync(PrepAddress at, Guid? me)
    {
        try { return await RememberAsync(at, await api.GetPreparationAsync(at, me)); }
        catch (ApiException e) when (e.IsNoAccess) { return null; }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            return await CachedAsync(at);
        }
    }

    public Task ForgetAsync(PrepAddress at) => store.RemoveAsync(Key(at));

    public async Task<IReadOnlyList<OpponentEntry>?> CachedAsync(PrepAddress at)
    {
        var json = await store.GetStringAsync(Key(at));
        try { return json is null ? null : JsonSerializer.Deserialize<List<OpponentEntry>>(json, Json); }
        catch (JsonException) { return null; }
    }

    public async Task<IReadOnlyList<OpponentEntry>> RememberAsync(PrepAddress at, PreparationDto preparation)
    {
        var entries = preparation.Opponents
            .Select(o => new OpponentEntry(o.Participant.Slug, o.Participant.Name, o.Team, o.Mine)).ToList();
        await store.SetStringAsync(Key(at), JsonSerializer.Serialize(entries, Json));
        return entries;
    }
}
