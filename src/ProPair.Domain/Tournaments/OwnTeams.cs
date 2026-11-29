namespace ProPair.Domain.Tournaments;

/// <summary>What the tournament page does for someone, given the teams they can open there.</summary>
/// <param name="OpenDirectly">The one team that is theirs: it opens straight away.</param>
/// <param name="CanPickTeam">"That's us" is offered: they have no team in this tournament yet.</param>
public sealed record TeamChoice(string? OpenDirectly, bool CanPickTeam);

/// <summary>One team per tournament: a team one can edit is one's own; a team one can only read is not.</summary>
public static class OwnTeams
{
    public static TeamChoice Of(IEnumerable<(string Team, bool CanEdit)> open)
    {
        var own = open.Where(t => t.CanEdit).Select(t => t.Team).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new TeamChoice(own.Count == 1 ? own[0] : null, own.Count == 0);
    }
}
