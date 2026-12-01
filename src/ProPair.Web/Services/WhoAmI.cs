using Microsoft.JSInterop;
using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>
/// Who is using this device, per own team: the chosen player of the team, stored in the browser. Their name is the
/// author of a guest's ratings, notes and marks; an account takes the choice over, so it is forgotten on sign out.
/// </summary>
public sealed class WhoAmI(IJSRuntime js)
{
    private const string Prefix = "propair.me.";

    private static string Key(Guid teamId) => $"{Prefix}{teamId}";

    /// <summary>The stored choice of somebody who does not play: coach, NPC.</summary>
    public static readonly Guid NotPlaying = Guid.Empty;

    /// <summary>Who signs the changes of somebody who does not play. Stored with the data, so not translated.</summary>
    public const string NotPlayingName = "NPC / Coach";

    public async Task<Guid?> GetAsync(Guid teamId)
    {
        try { return Guid.TryParse(await js.InvokeAsync<string?>("localStorage.getItem", Key(teamId)), out var id) ? id : null; }
        catch (JSException) { return null; }
    }

    /// <summary>The stored choice, following a player who got a new id.</summary>
    public async Task<Guid?> GetFollowingAsync(ParticipantDto own)
    {
        var stored = await GetAsync(own.Id);
        // the player kept their place but got a new id with a new list
        if (own.Players.FirstOrDefault(p => stored is { } old && p.FormerIds?.Contains(old) == true) is { } moved)
        {
            await SetAsync(own.Id, moved.Id);
            return moved.Id;
        }
        return stored;
    }

    /// <summary>All choices of this device: they were the user's who leaves, not the next one's.</summary>
    public async Task ForgetAllAsync()
    {
        try { await js.InvokeVoidAsync("proPair.forgetKeys", Prefix); }
        catch (JSException) { /* storage unavailable: nothing was kept */ }
    }

    public async Task SetAsync(Guid teamId, Guid playerId)
    {
        try { await js.InvokeVoidAsync("localStorage.setItem", Key(teamId), playerId.ToString()); }
        catch (JSException) { /* storage unavailable: the choice lasts for this page only */ }
    }
}
