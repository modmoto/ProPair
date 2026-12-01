using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

public enum NextStepKind { OpenTournament, PickPlayer, CheckNewList, Rate, Open }

/// <param name="Opponent">Set for CheckNewList and Rate.</param>
public sealed record NextStep(NextStepKind Kind, Participant? Opponent = null);

/// <param name="IsPinned">Chosen by the user; otherwise the most urgent one.</param>
/// <param name="DaysUntil">Days until the first day; negative once begun, null without a date.</param>
public sealed record FeaturedTeam(
    Tournament Tournament, Participant Own, PreparationStatus Status, bool IsPinned, int? DaysUntil, bool Running,
    bool Over, NextStep Next);

public sealed record StartToDo(Tournament Tournament, Participant Own, ToDo ToDo, Participant? Opponent);

public sealed record StartPage(bool HasTeams, FeaturedTeam? Featured, IReadOnlyList<StartToDo> ToDos);

/// <summary>
/// What a signed-in user sees first: one tournament on top (pinned, otherwise the most urgent) and what is left to do
/// across all teams, soonest tournament first. Finished tournaments ask for nothing.
/// </summary>
public sealed class GetStartPage(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices, IClock clock)
{
    private sealed record Team(Tournament Tournament, Participant Own, PreparationStatus Status, bool Over);

    public async Task<StartPage> ExecuteAsync(User user, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(clock.Now.UtcDateTime);
        var teams = new List<Team>();
        foreach (var preparation in await preparations.ListByMemberAsync(user.Id, ct))
        {
            var tournament = await tournaments.GetAsync(preparation.TournamentId, ct);
            var own = tournament?.Participants.FirstOrDefault(p => p.Id == preparation.OwnParticipantId);
            if (own is null) continue; // the team is gone from the tournament

            var over = (tournament!.EndDate ?? tournament.StartDate) < today;
            var rated = (await matrices.ListFollowingAsync(preparation, own, ct)).ToDictionary(
                m => m.OpponentParticipantId, IReadOnlyCollection<CellKey> (m) => m.Cells.Keys.ToList());
            var status = PreparationStatus.Of(tournament, own, user.PlayerIn(preparation.Id, own)?.Id, rated,
                plays: !user.IsNonPlaying(preparation.Id));
            teams.Add(new Team(tournament, own, over ? status with { ToDos = [] } : status, over));
        }

        teams = teams.OrderBy(t => t.Tournament.StartDate ?? DateOnly.MaxValue)
            .ThenBy(t => t.Tournament.Name).ThenBy(t => t.Own.Name).ToList();
        var todos = teams
            .SelectMany(t => t.Status.ToDos.Select(todo => new StartToDo(t.Tournament, t.Own, todo, Find(t, todo.Opponent))))
            .ToList();
        return new StartPage(teams.Count > 0, Feature(teams, user.PinnedTournamentId, today), todos);
    }

    private static FeaturedTeam? Feature(List<Team> teams, TournamentId? pinned, DateOnly today)
    {
        bool HasWork(Team t) => t.Status.ToDos.Any(d => d.IsActionable);

        var chosen = teams.Where(t => t.Tournament.Id == pinned).OrderByDescending(HasWork).FirstOrDefault();
        var team = chosen
                   ?? teams.FirstOrDefault(HasWork) // the soonest with something to do
                   ?? teams.FirstOrDefault(t => !t.Over);
        if (team is null) return null;

        var start = team.Tournament.StartDate;
        var running = start <= today && !team.Over;
        return new FeaturedTeam(team.Tournament, team.Own, team.Status, chosen is not null,
            start is { } day ? day.DayNumber - today.DayNumber : null, running, team.Over, Next(team, running));
    }

    private static NextStep Next(Team team, bool running)
    {
        // tournament day: the opponent is picked there (round pairings from New Recruit are not available yet)
        if (running) return new NextStep(NextStepKind.OpenTournament);

        var todo = team.Status.ToDos.Where(d => d.IsActionable).OrderBy(d => d.Kind).FirstOrDefault();
        return todo?.Kind switch
        {
            ToDoKind.PickPlayer => new NextStep(NextStepKind.PickPlayer),
            ToDoKind.NewList => new NextStep(NextStepKind.CheckNewList, Find(team, todo.Opponent)),
            ToDoKind.Unrated => new NextStep(NextStepKind.Rate, Find(team, todo.Opponent)),
            _ => new NextStep(NextStepKind.Open),
        };
    }

    private static Participant? Find(Team team, ParticipantId? id) =>
        team.Tournament.Participants.FirstOrDefault(p => p.Id == id);
}

/// <summary>Fixes one of the user's tournaments on top of the start page; null: the most urgent one again.</summary>
public sealed class PinTournament(IPreparationRepository preparations, IUserRepository users)
{
    public async Task ExecuteAsync(User user, TournamentId? tournament, CancellationToken ct = default)
    {
        if (tournament is { } id &&
            (await preparations.ListByMemberAsync(user.Id, ct)).All(p => p.TournamentId != id))
            throw new NotFoundException("Team");
        user.Pin(tournament);
        await users.SaveAsync(user, ct);
    }
}
