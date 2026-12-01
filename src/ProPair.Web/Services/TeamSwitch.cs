using ProPair.Contracts;
using ProPair.Web.Services.Auth;

namespace ProPair.Web.Services;

/// <summary>The team someone already prepares in a tournament while opening another one.</summary>
/// <param name="Mine">They started this copy themselves.</param>
public sealed record OtherTeam(PrepAddress At, PreparationDto Prep, bool Mine)
{
    /// <summary>Leaving it means deleting it: their own copy that nobody else is a member of.</summary>
    public bool Deletes => Mine && Prep.CanTakeBack;

    public bool CanRelease => Deletes || Prep.CanLeave;

    /// <summary>Nothing would be lost, so nothing needs to be asked.</summary>
    public bool SwitchesSilently => Deletes && !Prep.HasWork;
}

/// <summary>
/// One team per tournament: finds the other one, and gives a copy up. Anybody can start a copy, so this is kept by
/// the app (signed in, the server also refuses a second "That's us").
/// </summary>
public sealed class TeamSwitch(ProPairApi api, KnownPreparations known, Session session, Preferences store, Overviews overviews)
{
    private (string Tournament, string Team)? _justClaimed;

    /// <summary>"That's us" was just tapped: the team page says so once.</summary>
    public void Claimed(PrepAddress at) => _justClaimed = (at.Tournament, at.Team);

    public bool TakeClaimed(PrepAddress at)
    {
        if (_justClaimed != (at.Tournament, at.Team)) return false;
        _justClaimed = null;
        return true;
    }

    public async Task<bool> IsMineAsync(PreparationDto prep, PrepAddress at) =>
        prep.IsCreator || (await known.AllAsync()).Any(k => k.Created && Same(k.Tournament, at.Tournament)
            && (k.PreparationId == prep.PreparationId || k.Key == at.Key));

    /// <summary>
    /// Another preparation of this tournament that this person can edit, from the links of the device and, signed in,
    /// from the profile. Null when there is none, or when it cannot be told (no network).
    /// </summary>
    public async Task<OtherTeam?> OtherAsync(PreparationDto current)
    {
        var onDevice = (await known.AllAsync())
            .Where(k => k.CanEdit && Same(k.Tournament, current.TournamentSlug)).ToList();
        var candidates = onDevice.Where(k => k.PreparationId != current.PreparationId)
            .Select(k => new PrepAddress(k.Tournament, k.Team, k.Key)).ToList();
        try
        {
            if (await session.UserAsync() is not null)
                candidates.AddRange((await api.GetMeAsync()).Teams
                    .Where(t => Same(t.TournamentSlug, current.TournamentSlug) && t.Access == "edit"
                                && t.PreparationId != current.PreparationId
                                && onDevice.All(k => k.PreparationId != t.PreparationId))
                    .Select(t => new PrepAddress(t.TournamentSlug, t.TeamSlug, null)));
        }
        catch (Exception e) when (e is ApiException or HttpRequestException) { /* the device's links are enough */ }

        foreach (var at in candidates)
        {
            try
            {
                var prep = await api.GetPreparationAsync(at);
                if (prep.PreparationId != current.PreparationId && prep.CanEdit && !prep.IsShowcase)
                    return new OtherTeam(at, prep, await IsMineAsync(prep, at));
            }
            catch (ApiException e) when (e.IsNoAccess) { await known.ForgetAsync(at); } // deleted or link revoked
            catch (Exception e) when (e is ApiException or HttpRequestException) { /* try the next one */ }
        }
        return null;
    }

    /// <summary>
    /// A matrix or pairing opened with a new link must not make a second team unnoticed: true when the team page has
    /// to ask first.
    /// </summary>
    public async Task<bool> MustAskFirstAsync(PrepAddress at)
    {
        if (at.Key is null) return false;
        var all = await known.AllAsync();
        if (all.Any(k => Same(k.Tournament, at.Tournament) && Same(k.Team, at.Team) && k.Key == at.Key)) return false;
        if (!all.Any(k => k.CanEdit && Same(k.Tournament, at.Tournament)) && await session.UserAsync() is null) return false;
        try
        {
            var prep = await api.GetPreparationAsync(at);
            return prep.CanEdit && !prep.IsShowcase && await OtherAsync(prep) is not null;
        }
        catch (Exception e) when (e is ApiException or HttpRequestException) { return false; }
    }

    /// <summary>Deletes one's own copy, or leaves somebody else's, which stays.</summary>
    public async Task ReleaseAsync(OtherTeam team)
    {
        if (team.Deletes) await api.TakeBackPreparationAsync(team.At);
        else if (team.Prep.CallerName is not null) await api.LeaveTeamAsync(team.Prep.PreparationId);
        await ForgetAsync(team.At, team.Prep);
    }

    /// <summary>Drops the link and the offline copies, which belong to the page and would show up in the next copy.</summary>
    public async Task ForgetAsync(PrepAddress at, PreparationDto prep)
    {
        await known.ForgetPreparationAsync(prep.PreparationId, at);
        await overviews.ForgetAsync(at);
        foreach (var opponent in prep.Opponents)
            await LocalPairing.ForgetAsync(store, at, opponent.Participant.Slug);
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}
