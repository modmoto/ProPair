namespace ProPair.Domain.Tournaments;

/// <summary>What the tournament page does for someone, given the teams they are a member of there.</summary>
/// <param name="OpenDirectly">The one team that is theirs: it opens straight away.</param>
/// <param name="CanPickTeam">"Create pairing matrix" is offered: they have no team in this tournament yet.</param>
public sealed record TeamChoice(string? OpenDirectly, bool CanPickTeam);

/// <summary>One team per tournament. Teams one only visits as a guest are not one's own.</summary>
public static class OwnTeams
{
    public static TeamChoice Of(IEnumerable<string> memberOf)
    {
        var own = memberOf.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new TeamChoice(own.Count == 1 ? own[0] : null, own.Count == 0);
    }

    public static IReadOnlyList<T> WithPlayer<T>(string? name, IEnumerable<T> teams, Func<T, IEnumerable<string>> players) =>
        string.IsNullOrWhiteSpace(name)
            ? []
            : teams.Where(t => players(t).Any(p => p.Trim().Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();

    public static bool CanCreate<T>(T team, IReadOnlyList<T> withMe, bool isSingle, bool showAll) =>
        isSingle || showAll || withMe.Count == 0 || withMe.Contains(team);

    public static T? OpensItself<T>(IReadOnlyList<T> withMe, bool isSingle) where T : class =>
        isSingle && withMe.Count == 1 ? withMe[0] : null;
}
