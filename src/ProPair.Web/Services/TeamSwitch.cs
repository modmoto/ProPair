namespace ProPair.Web.Services;

/// <summary>What the pages tell each other when somebody takes or gives up a team.</summary>
public sealed class TeamSwitch(KnownPreparations known, Preferences store, Overviews overviews)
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

    /// <summary>Drops the link and the offline copies, which belong to the page and would show up in the next copy.</summary>
    public async Task ForgetAsync(PrepAddress at, Guid preparationId, IEnumerable<string> opponents)
    {
        await known.ForgetPreparationAsync(preparationId, at);
        await overviews.ForgetAsync(at);
        foreach (var opponent in opponents) await LocalPairing.ForgetAsync(store, at, opponent);
    }
}
