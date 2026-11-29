using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>How a request points at a preparation: the URL slugs, and the token of the link if it brings one.</summary>
public sealed record PreparationRef(string Tournament, string Team, string? Key);

public sealed record StartedPreparation(Preparation Preparation, Tournament Tournament, Participant Own);

/// <summary>
/// "That's us": the first one of a team starts its preparation and gets the links. Once it exists, nobody gets in
/// this way – team mates need the link.
/// </summary>
public sealed class StartPreparation(
    ITournamentRepository tournaments, ITeamRepository teams, IPreparationRepository preparations)
{
    public const string AlreadyPreparing = "Your team is already preparing – ask a team mate for the link.";

    public async Task<StartedPreparation> ExecuteAsync(TournamentId tournamentId, ParticipantId ownParticipantId,
        CancellationToken ct = default)
    {
        var tournament = await tournaments.GetAsync(tournamentId, ct) ?? throw new NotFoundException("Tournament");
        var participant = tournament.GetParticipant(ownParticipantId);

        // MVP: the team is identified by the participant name; later teams get their own management.
        var team = await teams.FindByNameAsync(participant.Name, ct);
        if (team is null)
        {
            team = Team.Create(participant.Name);
            await teams.SaveAsync(team, ct);
        }

        if (await preparations.FindByParticipantAsync(tournament.Id, participant.Id, ct) is not null
            || await preparations.FindAsync(team.Id, tournament.Id, ct) is not null)
            throw new ConflictException(AlreadyPreparing);

        var preparation = Preparation.Start(team, tournament, ownParticipantId);
        await preparations.SaveAsync(preparation, ct);
        return new StartedPreparation(preparation, tournament, participant);
    }
}

public sealed record PreparationView(
    Preparation Preparation, AccessLevel Access, Tournament Tournament, Participant Own,
    IReadOnlyList<OpponentView> Opponents);

/// <param name="Team">Progress of the whole team against this opponent.</param>
/// <param name="Mine">Progress of one player's row; null when we don't know who is asking.</param>
public sealed record OpponentView(Participant Participant, RatingProgress Team, RatingProgress? Mine)
{
    /// <summary>Done for whoever is asking: their own row, or the whole matrix if we don't know them.</summary>
    public bool IsDone => (Mine ?? Team).IsComplete;
}

public sealed class GetPreparation(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices)
{
    /// <summary>Opponents that are not done come first, otherwise the tournament order stays.</summary>
    /// <param name="me">The own player who is asking; ignored when not in our roster.</param>
    public async Task<PreparationView> ExecuteAsync(PreparationRef at, PlayerId? me = null, CancellationToken ct = default)
    {
        var (preparation, access, tournament) = await Access.OpenAsync(preparations, tournaments, at, ct);
        var own = tournament.GetParticipant(preparation.OwnParticipantId);
        var ownIds = own.Roster.Select(p => p.Id).ToList();
        PlayerId[]? mine = me is { } id && ownIds.Contains(id) ? [id] : null;
        var rated = (await matrices.ListAsync(preparation.Id, ct))
            .ToDictionary(m => m.OpponentParticipantId, m => m.Cells.Keys.ToList());

        var opponents = tournament.Participants
            .Where(p => p.Id != own.Id)
            .Select(p =>
            {
                var cells = rated.GetValueOrDefault(p.Id) ?? [];
                var theirs = p.Roster.Select(x => x.Id).ToList();
                return new OpponentView(p, RatingProgress.Of(cells, ownIds, theirs),
                    mine is null ? null : RatingProgress.Of(cells, mine, theirs));
            })
            .OrderBy(o => o.IsDone) // stable: unfinished first
            .ToList();

        return new PreparationView(preparation, access, tournament, own, opponents);
    }
}

public sealed record MatrixView(
    Preparation Preparation, AccessLevel Access, Tournament Tournament, Participant Own, Participant Opponent,
    Matrix Matrix);

/// <summary>Loads the matrix against one opponent; creates it on first access.</summary>
public sealed class GetMatrix(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices)
{
    /// <param name="opponent">Slug of the opposing team.</param>
    public async Task<MatrixView> ExecuteAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var (preparation, access, tournament) = await Access.OpenAsync(preparations, tournaments, at, ct);
        var own = tournament.GetParticipant(preparation.OwnParticipantId);
        var them = tournament.FindParticipant(opponent) ?? throw new NotFoundException("Opponent");
        if (them.Id == own.Id) throw new DomainException("Opponent must not be the own team.");

        var ownIds = own.Roster.Select(p => p.Id).ToList();
        var oppIds = them.Roster.Select(p => p.Id).ToList();

        var matrix = await matrices.FindAsync(preparation.Id, them.Id, ct);
        if (matrix is null)
        {
            matrix = Matrix.Create(preparation.Id, them.Id, ownIds, oppIds);
            if (access == AccessLevel.Edit) await matrices.SaveAsync(matrix, ct);
        }
        else if (matrix.SyncPlayers(ownIds, oppIds) && access == AccessLevel.Edit)
        {
            await matrices.SaveAsync(matrix, ct);
        }

        return new MatrixView(preparation, access, tournament, own, them, matrix);
    }
}

public sealed class SetRating(GetMatrix getMatrix, IMatrixRepository matrices, IClock clock)
{
    public Task<Matrix> ExecuteAsync(PreparationRef at, string opponent, CellKey cell, string? levelKey,
        string author, CancellationToken ct = default) =>
        MatrixUpdate.RunAsync(getMatrix, matrices, at, opponent,
            view => view.Matrix.SetRating(cell, levelKey, author, view.Preparation.RatingScale, clock.Now), ct);
}

/// <summary>Load → change → save with optimistic concurrency; on conflict reload and apply again (last write wins).</summary>
internal static class MatrixUpdate
{
    private const int MaxAttempts = 5;

    public static async Task<Matrix> RunAsync(GetMatrix getMatrix, IMatrixRepository matrices, PreparationRef at,
        string opponent, Action<MatrixView> change, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var view = await getMatrix.ExecuteAsync(at, opponent, ct);
            if (view.Access != AccessLevel.Edit) throw ForbiddenException.ReadOnly();
            change(view);
            try
            {
                await matrices.SaveAsync(view.Matrix, ct);
                return view.Matrix;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                await Task.Delay(Random.Shared.Next(10, 50) * attempt, ct);
            }
        }
    }
}

/// <summary>The one way into a preparation: every use case goes through here.</summary>
internal static class Access
{
    public static async Task<(Preparation Preparation, AccessLevel Level, Tournament Tournament)> OpenAsync(
        IPreparationRepository preparations, ITournamentRepository tournaments, PreparationRef at, CancellationToken ct)
    {
        var tournament = await tournaments.FindBySlugAsync(at.Tournament.ToLowerInvariant(), ct);
        var team = tournament?.FindParticipant(at.Team.ToLowerInvariant());
        var preparation = team is null ? null : await preparations.FindByParticipantAsync(tournament!.Id, team.Id, ct);
        var level = preparation?.AccessFor(at.Key) ?? AccessLevel.None;
        if (level == AccessLevel.None) throw ForbiddenException.NoAccess();
        return (preparation!, level, tournament!);
    }
}

public sealed record LinkTarget(string Tournament, string Team, string? Opponent);

/// <summary>Where a link of the old form (/preparation/{token}) leads today.</summary>
public sealed class FindLinkTarget(IPreparationRepository preparations, ITournamentRepository tournaments)
{
    public async Task<LinkTarget> ExecuteAsync(string token, ParticipantId? opponent = null, CancellationToken ct = default)
    {
        var preparation = await preparations.FindByTokenAsync(token, ct) ?? throw ForbiddenException.NoAccess();
        var tournament = await tournaments.GetAsync(preparation.TournamentId, ct) ?? throw new NotFoundException("Tournament");
        return new LinkTarget(tournament.Slug, tournament.GetParticipant(preparation.OwnParticipantId).Slug,
            tournament.Participants.FirstOrDefault(p => p.Id == opponent)?.Slug);
    }
}
