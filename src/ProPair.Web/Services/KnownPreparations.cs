using System.Text.Json;
using Microsoft.AspNetCore.Components;

namespace ProPair.Web.Services;

public sealed record KnownPreparation(
    string Tournament, string Team, string Key, bool CanEdit, string TournamentName, string TeamName, DateTimeOffset OpenedAt,
    Guid PreparationId = default, bool Created = false);

/// <summary>The preparations opened on this device and the token that opened each (there is no login yet).</summary>
public sealed class KnownPreparations(Preferences store)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string StorageKey = "preparations";

    /// <summary>Most recently opened first.</summary>
    public async Task<IReadOnlyList<KnownPreparation>> AllAsync()
    {
        var json = await store.GetStringAsync(StorageKey);
        try
        {
            return json is null ? [] : (JsonSerializer.Deserialize<List<KnownPreparation>>(json, Json) ?? [])
                .OrderByDescending(p => p.OpenedAt).ToList();
        }
        catch (JsonException) { return []; }
    }

    public async Task<KnownPreparation?> FindAsync(string tournament, string team) =>
        (await AllAsync()).FirstOrDefault(p => Is(p, tournament, team));

    /// <summary>After a successful load. An edit token is not replaced by a read-only one.</summary>
    /// <param name="created">"That's us" was tapped on this device: this copy is ours.</param>
    public async Task RememberAsync(PrepAddress at, bool canEdit, string tournamentName, string teamName,
        Guid preparationId = default, bool created = false)
    {
        if (at.Key is null) return;
        var all = (await AllAsync()).ToList();
        var known = all.FirstOrDefault(p => Is(p, at.Tournament, at.Team));
        var keep = known is { CanEdit: true } && !canEdit;
        var key = keep ? known!.Key : at.Key;
        var sameCopy = known is not null
                       && (known.Key == key || (preparationId != default && known.PreparationId == preparationId));
        var id = keep || (preparationId == default && sameCopy) ? known!.PreparationId : preparationId;
        all.RemoveAll(p => Is(p, at.Tournament, at.Team));
        all.Add(new KnownPreparation(at.Tournament, at.Team, key, keep || canEdit,
            tournamentName, teamName, DateTimeOffset.UtcNow, id, created || (sameCopy && known!.Created)));
        await SaveAsync(all);
    }

    /// <summary>The token no longer opens the preparation.</summary>
    public async Task ForgetAsync(PrepAddress at)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => Is(p, at.Tournament, at.Team) && p.Key == at.Key) > 0) await SaveAsync(all);
    }

    /// <summary>Drops whatever opens this team's preparation.</summary>
    public async Task ForgetTeamAsync(string tournament, string team)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => Is(p, tournament, team)) > 0) await SaveAsync(all);
    }

    /// <summary>The copy was given up; a link to another copy of the same team stays.</summary>
    public async Task ForgetPreparationAsync(Guid preparationId, PrepAddress at)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => p.PreparationId == preparationId || (Is(p, at.Tournament, at.Team) && p.Key == at.Key)) > 0)
            await SaveAsync(all);
    }

    /// <summary>
    /// A page opened without ?k= gets the token this device remembers, so its address can be copied.
    /// True when it navigates: the page is called again with the token.
    /// </summary>
    public async Task<bool> AddKeyAsync(NavigationManager nav, string tournament, string team, string? key)
    {
        if (key is not null || await FindAsync(tournament, team) is not { } known) return false;
        nav.NavigateTo(nav.GetUriWithQueryParameter("k", known.Key), replace: true);
        return true;
    }

    private static bool Is(KnownPreparation p, string tournament, string team) =>
        p.Tournament.Equals(tournament, StringComparison.OrdinalIgnoreCase)
        && p.Team.Equals(team, StringComparison.OrdinalIgnoreCase);

    private Task SaveAsync(List<KnownPreparation> all) =>
        store.SetStringAsync(StorageKey, JsonSerializer.Serialize(all, Json));
}
