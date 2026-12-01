using System.Text.Json;
using Microsoft.AspNetCore.Components;
using ProPair.Web.Services.Auth;

namespace ProPair.Web.Services;

public sealed record KnownPreparation(
    string Tournament, string Team, string Key, string TournamentName, string TeamName, DateTimeOffset OpenedAt,
    Guid PreparationId = default);

/// <summary>
/// The preparations this device visits as a guest, and the link token that opens each. Members need nothing here:
/// their account knows their teams.
/// </summary>
public sealed class KnownPreparations(Preferences store, Session session)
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

    /// <summary>After a successful load: a guest's way back is remembered, a member's is dropped.</summary>
    public async Task TrackAsync(PrepAddress at, bool isGuest, string tournamentName, string teamName, Guid preparationId)
    {
        if (isGuest) await RememberAsync(at, tournamentName, teamName, preparationId);
        else await ForgetPreparationAsync(preparationId, at);
    }

    public async Task RememberAsync(PrepAddress at, string tournamentName, string teamName, Guid preparationId = default)
    {
        if (at.Key is null) return;
        var all = (await AllAsync()).ToList();
        all.RemoveAll(p => Is(p, at.Tournament, at.Team));
        all.Add(new KnownPreparation(at.Tournament, at.Team, at.Key, tournamentName, teamName, DateTimeOffset.UtcNow,
            preparationId));
        await SaveAsync(all);
    }

    /// <summary>The token no longer opens the preparation.</summary>
    public async Task ForgetAsync(PrepAddress at)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => Is(p, at.Tournament, at.Team) && p.Key == at.Key) > 0) await SaveAsync(all);
    }

    /// <summary>The invite link is dead.</summary>
    public async Task ForgetKeyAsync(string key)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => p.Key == key) > 0) await SaveAsync(all);
    }

    /// <summary>Drops whatever opens this team's preparation.</summary>
    public async Task ForgetTeamAsync(string tournament, string team)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => Is(p, tournament, team)) > 0) await SaveAsync(all);
    }

    /// <summary>The copy needs no link here any more; a link to another copy of the same team stays.</summary>
    public async Task ForgetPreparationAsync(Guid preparationId, PrepAddress at)
    {
        var all = (await AllAsync()).ToList();
        if (all.RemoveAll(p => (preparationId != default && p.PreparationId == preparationId)
                               || (Is(p, at.Tournament, at.Team) && p.Key == at.Key)) > 0)
            await SaveAsync(all);
    }

    /// <summary>
    /// A guest's page opened without ?k= gets the token this device remembers. True when it navigates: the page is
    /// called again with the token. Signed in, the address stays: it means one's own team.
    /// </summary>
    public async Task<bool> AddKeyAsync(NavigationManager nav, string tournament, string team, string? key)
    {
        if (key is not null || await session.WasSignedInAsync()
            || await FindAsync(tournament, team) is not { } known) return false;
        nav.NavigateTo(nav.GetUriWithQueryParameter("k", known.Key), replace: true);
        return true;
    }

    private static bool Is(KnownPreparation p, string tournament, string team) =>
        p.Tournament.Equals(tournament, StringComparison.OrdinalIgnoreCase)
        && p.Team.Equals(team, StringComparison.OrdinalIgnoreCase);

    private Task SaveAsync(List<KnownPreparation> all) =>
        store.SetStringAsync(StorageKey, JsonSerializer.Serialize(all, Json));
}
