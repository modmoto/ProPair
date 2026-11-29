using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Preparations;

public enum ToDoKind
{
    /// <summary>We don't know which player the user is.</summary>
    PickPlayer,
    /// <summary>An opponent has a different list than before and it is not rated yet.</summary>
    NewList,
    /// <summary>The user's row is incomplete against some opponents.</summary>
    Unrated,
    /// <summary>Nothing to rate yet: no lists known. Information only.</summary>
    ListsHidden,
}

/// <param name="Opponent">Where to continue: the team with the new list, or the first one still to rate.</param>
/// <param name="Opponents">Unrated: how many opponents are still open.</param>
public sealed record ToDo(ToDoKind Kind, ParticipantId? Opponent = null, int Opponents = 0)
{
    public bool IsActionable => Kind != ToDoKind.ListsHidden;
}

/// <summary>How far a preparation is, and what is left for one person to do.</summary>
/// <param name="Mine">Null when we don't know which player the person is.</param>
public sealed record PreparationStatus(RatingProgress Team, RatingProgress? Mine, IReadOnlyList<ToDo> ToDos)
{
    /// <param name="me">The person's own player, if known.</param>
    /// <param name="access">Without edit rights there is nothing to do.</param>
    /// <param name="rated">Rated cells per opposing team.</param>
    public static PreparationStatus Of(Tournament tournament, Participant own, PlayerId? me, AccessLevel access,
        IReadOnlyDictionary<ParticipantId, IReadOnlyCollection<CellKey>> rated)
    {
        var ownIds = own.Roster.Select(p => p.Id).ToList();
        var opponents = tournament.Participants.Where(p => p.Id != own.Id && p.Roster.Count > 0).ToList();
        if (ownIds.Count == 0 || opponents.Count == 0)
            return new PreparationStatus(default, null, [new ToDo(ToDoKind.ListsHidden)]);

        IReadOnlyCollection<CellKey> Cells(Participant p) => rated.GetValueOrDefault(p.Id) ?? [];

        RatingProgress Sum(IReadOnlyCollection<PlayerId> rows) => opponents
            .Select(o => RatingProgress.Of(Cells(o), rows, o.Roster.Select(p => p.Id).ToList()))
            .Aggregate(new RatingProgress(0, 0), (a, b) => new(a.Rated + b.Rated, a.Total + b.Total));

        var todos = new List<ToDo>();
        if (access == AccessLevel.Edit)
        {
            if (me is null) todos.Add(new ToDo(ToDoKind.PickPlayer));

            IReadOnlyCollection<PlayerId> rows = me is { } id ? [id] : ownIds;
            bool Untouched(Participant o, Player p) => !Cells(o).Any(c => c.OpponentPlayerId == p.Id && rows.Contains(c.OwnPlayerId));

            todos.AddRange(opponents
                .Where(o => o.Roster.Any(p => p.ListChangedAt is not null && Untouched(o, p)))
                .Select(o => new ToDo(ToDoKind.NewList, o.Id)));

            // without knowing the player there is no row to complete; new lists have their own entry,
            // and nobody has to rate a placeholder
            if (me is not null)
            {
                var open = opponents
                    .Where(o => o.Roster.Any(p => !p.IsDummy && p.ListChangedAt is null && Untouched(o, p)))
                    .ToList();
                if (open.Count > 0) todos.Add(new ToDo(ToDoKind.Unrated, open[0].Id, open.Count));
            }
        }

        return new PreparationStatus(Sum(ownIds), me is { } mine ? Sum([mine]) : null, todos);
    }
}
