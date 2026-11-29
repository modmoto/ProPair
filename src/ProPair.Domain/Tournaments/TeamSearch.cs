namespace ProPair.Domain.Tournaments;

/// <param name="PlayerName">Set when the team was found through one of its players, not by its own name.</param>
public sealed record TeamSearchHit(string? PlayerName = null);

/// <summary>Finds a team by its name or by the name of one of its players.</summary>
public static class TeamSearch
{
    /// <summary>Null when the team does not match. An empty query matches every team.</summary>
    public static TeamSearchHit? Match(string? query, string teamName, IEnumerable<string> playerNames)
    {
        var text = query?.Trim() ?? "";
        if (Contains(teamName, text)) return new TeamSearchHit();
        return playerNames.FirstOrDefault(n => Contains(n, text)) is { } player ? new TeamSearchHit(player) : null;
    }

    private static bool Contains(string name, string text) => name.Contains(text, StringComparison.OrdinalIgnoreCase);
}
