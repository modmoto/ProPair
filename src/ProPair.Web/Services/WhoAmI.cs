using Microsoft.JSInterop;
using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>
/// Who is using this device, per own team (no login yet): the chosen player of the team, stored in the browser.
/// Their name is the author of ratings, notes and marks.
/// </summary>
public sealed class WhoAmI(IJSRuntime js)
{
    private static string Key(Guid teamId) => $"propair.me.{teamId}";

    /// <summary>The stored choice of somebody who does not play: coach, NPC.</summary>
    public static readonly Guid NotPlaying = Guid.Empty;

    /// <summary>Who signs the changes of somebody who does not play. Stored with the data, so not translated.</summary>
    public const string NotPlayingName = "NPC / Coach";

    public async Task<Guid?> GetAsync(Guid teamId)
    {
        try { return Guid.TryParse(await js.InvokeAsync<string?>("localStorage.getItem", Key(teamId)), out var id) ? id : null; }
        catch (JSException) { return null; }
    }

    /// <summary>The stored choice. In the demo nobody has to pick first: without one you are the first player.</summary>
    public async Task<Guid?> GetOrPickForDemoAsync(ParticipantDto own, bool isDemo)
    {
        var stored = await GetAsync(own.Id);
        // the player kept their place but got a new id with a new list
        if (own.Players.FirstOrDefault(p => stored is { } old && p.FormerIds?.Contains(old) == true) is { } moved)
        {
            await SetAsync(own.Id, moved.Id);
            return moved.Id;
        }
        if (!isDemo || stored == NotPlaying || own.Players.Any(p => p.Id == stored)
            || own.Players.FirstOrDefault() is not { } first) return stored;
        await SetAsync(own.Id, first.Id);
        return first.Id;
    }

    public async Task SetAsync(Guid teamId, Guid playerId)
    {
        try { await js.InvokeVoidAsync("localStorage.setItem", Key(teamId), playerId.ToString()); }
        catch (JSException) { /* storage unavailable: the choice lasts for this page only */ }
    }
}
