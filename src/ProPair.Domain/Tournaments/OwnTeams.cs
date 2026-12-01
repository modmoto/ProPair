namespace ProPair.Domain.Tournaments;

/// <summary>What the tournament page does for someone, given the teams they are a member of there.</summary>
/// <param name="OpenDirectly">The one team that is theirs: it opens straight away.</param>
/// <param name="CanPickTeam">"That's us" is offered: they have no team in this tournament yet.</param>
public sealed record TeamChoice(string? OpenDirectly, bool CanPickTeam);

/// <summary>One team per tournament. Teams one only visits as a guest are not one's own.</summary>
public static class OwnTeams
{
    public static TeamChoice Of(IEnumerable<string> memberOf)
    {
        var own = memberOf.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new TeamChoice(own.Count == 1 ? own[0] : null, own.Count == 0);
    }
}
