using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

/// <summary>
/// A request for a preparation: where it is (URL slugs) and what the caller brings to get in – the token of a link,
/// a sign-in, or both.
/// </summary>
public sealed record PreparationRef(string Tournament, string Team, string? Key, User? Caller = null)
{
    /// <summary>Signed in, the display name signs every change; otherwise the name the device sends.</summary>
    public string Author(string requested) => Caller?.DisplayName ?? requested;
}

public sealed record StartedPreparation(Preparation Preparation, Tournament Tournament, Participant Own);

/// <summary>
/// "That's us": starts one's own copy of a team's preparation. Anybody may, however many copies the team has – nobody
/// is locked out. Team mates who want to work together share a link. Signed in, one prepares one team per tournament.
/// </summary>
public sealed class StartPreparation(
    ITournamentRepository tournaments, ITeamRepository teams, IPreparationRepository preparations, IClock clock)
{
    public const string DemoTaken = "The demo team belongs to everybody.";
    public const string AlreadyInATeam = "You already have a team in this tournament – leave it first.";

    /// <param name="caller">Signed in: becomes creator and member, no link is made.</param>
    public async Task<StartedPreparation> ExecuteAsync(TournamentId tournamentId, ParticipantId ownParticipantId,
        User? caller = null, CancellationToken ct = default)
    {
        var tournament = await tournaments.GetAsync(tournamentId, ct) ?? throw new NotFoundException("Tournament");
        var participant = tournament.GetParticipant(ownParticipantId);
        if (caller is not null && (await preparations.ListByMemberAsync(caller.Id, ct))
            .Any(p => p.TournamentId == tournament.Id && p.AccessOf(caller.Id) == AccessLevel.Edit))
            throw new ConflictException(AlreadyInATeam);

        // MVP: the team is identified by the participant name; later teams get their own management.
        var team = await teams.FindByNameAsync(participant.Name, ct);
        if (team is null)
        {
            team = Team.Create(participant.Name);
            await teams.SaveAsync(team, ct);
        }

        // /demo opens the one preparation of its tournament: a second one must not take its place
        if (tournament.IsShowcase
            && (await preparations.ListByParticipantAsync(tournament.Id, participant.Id, ct)).Count > 0)
            throw new ConflictException(DemoTaken);

        var preparation = Preparation.Start(team, tournament, ownParticipantId, clock.Now, caller?.Id);
        await preparations.SaveAsync(preparation, ct);
        return new StartedPreparation(preparation, tournament, participant);
    }
}

/// <summary>A copy somebody else is working on, as far as a stranger may know it.</summary>
/// <param name="Name">The creator, otherwise whoever rated last; null when neither is known.</param>
public sealed record TeamClaim(string? Name, DateTimeOffset LastActiveAt);

/// <summary>
/// What "That's us" says before it makes another copy, so that team mates find each other. Copies without a single
/// rating are only mentioned for a day. Names and times only: no progress, nothing an opponent could use.
/// </summary>
public sealed class ListTeamClaims(
    ITournamentRepository tournaments, IPreparationRepository preparations, IMatrixRepository matrices,
    IUserRepository users, IClock clock)
{
    private const int Shown = 3;
    public static readonly TimeSpan EmptyShownFor = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<TeamClaim>> ExecuteAsync(TournamentId tournamentId, ParticipantId participantId,
        User? caller = null, CancellationToken ct = default)
    {
        var tournament = await tournaments.GetAsync(tournamentId, ct) ?? throw new NotFoundException("Tournament");
        tournament.GetParticipant(participantId);

        var claims = new List<TeamClaim>();
        foreach (var preparation in await preparations.ListByParticipantAsync(tournament.Id, participantId, ct))
        {
            if (caller is not null && preparation.AccessOf(caller.Id) != AccessLevel.None) continue;
            var changes = (await matrices.ListAsync(preparation.Id, ct)).SelectMany(m => m.History).ToList();
            var last = changes.MaxBy(c => c.OccurredAt);
            if (last is null && clock.Now - preparation.CreatedAt > EmptyShownFor) continue;
            var creator = preparation.CreatedBy is { } id ? await users.GetAsync(id, ct) : null;
            claims.Add(new TeamClaim(creator?.DisplayName ?? last?.Author, last?.OccurredAt ?? preparation.CreatedAt));
        }
        return claims.OrderByDescending(c => c.LastActiveAt).Take(Shown).ToList();
    }
}

/// <summary>The signed-in caller of a request and the player they are in this preparation (if known).</summary>
public sealed record CallerView(string Name, PlayerId? Player)
{
    internal static CallerView? Of(PreparationRef at, Preparation preparation, Participant own) =>
        at.Caller is { } user ? new CallerView(user.DisplayName, user.PlayerIn(preparation.Id, own)?.Id) : null;
}

public sealed record PreparationView(
    Preparation Preparation, AccessLevel Access, Tournament Tournament, Participant Own,
    IReadOnlyList<OpponentView> Opponents, ExitOptions Exit, CallerView? Caller = null, bool HasWork = false,
    bool IsCreator = false);

/// <summary>The ways out of a team for whoever is looking at it.</summary>
/// <param name="CanTakeBack">Discard this copy of the preparation.</param>
/// <param name="CanLeave">Go and let the preparation be. Without a sign-in that only concerns the device.</param>
public sealed record ExitOptions(bool CanTakeBack, bool CanLeave)
{
    internal static ExitOptions Of(Preparation preparation, Tournament tournament, Actor actor)
    {
        if (tournament.IsShowcase) return new(false, false); // the demo belongs to nobody
        var member = actor.User is { } user && preparation.AccessOf(user) != AccessLevel.None;
        return new(preparation.CanBeTakenBack(actor), !member || preparation.CanRemove(actor.User!.Value, actor));
    }
}

/// <param name="Team">Progress of the whole team against this opponent.</param>
/// <param name="Mine">Progress of one player's row; null when we don't know who is asking.</param>
public sealed record OpponentView(Participant Participant, RatingProgress Team, RatingProgress? Mine)
{
    /// <summary>Done for whoever is asking: their own row, or the whole matrix if we don't know them.</summary>
    public bool IsDone => (Mine ?? Team).IsComplete;
}

public sealed class GetPreparation(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices, IClock clock)
{
    /// <summary>Opponents that are not done come first, otherwise the tournament order stays.</summary>
    /// <param name="me">The own player the device says is asking; a signed-in caller's player comes first.</param>
    public async Task<PreparationView> ExecuteAsync(PreparationRef at, PlayerId? me = null, CancellationToken ct = default)
    {
        var (preparation, access, tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
        var own = tournament.GetParticipant(preparation.OwnParticipantId);
        var ownIds = own.Roster.Select(p => p.Id).ToList();
        var caller = CallerView.Of(at, preparation, own);
        PlayerId[]? mine = (caller?.Player ?? me) is { } id && ownIds.Contains(id) ? [id] : null;
        var all = await matrices.ListFollowingAsync(preparation, own, ct);
        var rated = all.ToDictionary(m => m.OpponentParticipantId, m => m.Cells.Keys.ToList());
        var hasWork = all.Any(m => m.Cells.Count > 0 || m.Notes.Count > 0)
                      || preparation.PlayerNotes.Count > 0 || preparation.ListMarks.Count > 0;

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

        return new PreparationView(preparation, access, tournament, own, opponents,
            ExitOptions.Of(preparation, tournament, new Actor(at.Caller?.Id, access)), caller, hasWork,
            at.Caller is { } user && preparation.CreatedBy == user.Id);
    }
}

/// <summary>Takes "That's us" back: this copy goes with everything in it.</summary>
public sealed class TakeBackPreparation(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IPairingSessionRepository sessions, IOnlinePairingRepository onlinePairings, IUserRepository users, IClock clock)
{
    private const int MaxAttempts = 5;

    public async Task ExecuteAsync(PreparationRef at, CancellationToken ct = default)
    {
        Preparation preparation;
        for (var attempt = 1; ; attempt++)
        {
            (preparation, var access, var tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
            if (tournament.IsShowcase) throw new ForbiddenException("The demo stays.");
            preparation.EnsureCanBeTakenBack(new Actor(at.Caller?.Id, access));
            try
            {
                await preparations.DeleteAsync(preparation, ct); // first: from now on nobody gets in
                break;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { } // somebody joined meanwhile: look again
        }
        await matrices.DeleteMatricesAsync(preparation.Id, ct);
        await sessions.DeleteSessionsAsync(preparation.Id, ct);
        await onlinePairings.DeleteOnlinePairingsAsync(preparation.Id, ct);
        if (at.Caller is { } user)
        {
            user.UnlinkPlayer(preparation.Id);
            await users.SaveAsync(user, ct);
        }
    }
}

public sealed record MatrixView(
    Preparation Preparation, AccessLevel Access, Tournament Tournament, Participant Own, Participant Opponent,
    Matrix Matrix, CallerView? Caller = null);

/// <summary>Loads the matrix against one opponent; creates it on first access.</summary>
public sealed class GetMatrix(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices, IClock clock)
{
    /// <param name="opponent">Slug of the opposing team.</param>
    public async Task<MatrixView> ExecuteAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var (preparation, access, tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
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
        else
        {
            var followed = matrix.FollowOwnLists(own);
            if ((matrix.SyncPlayers(ownIds, oppIds) || followed) && access == AccessLevel.Edit)
                await matrices.SaveAsync(matrix, ct);
        }

        return new MatrixView(preparation, access, tournament, own, them, matrix, CallerView.Of(at, preparation, own));
    }
}

public sealed class SetRating(GetMatrix getMatrix, IMatrixRepository matrices, IClock clock)
{
    public Task<Matrix> ExecuteAsync(PreparationRef at, string opponent, CellKey cell, string? levelKey,
        string author, CancellationToken ct = default) =>
        MatrixUpdate.RunAsync(getMatrix, matrices, at, opponent,
            view => view.Matrix.SetRating(cell, levelKey, at.Author(author), view.Preparation.RatingScale, clock.Now), ct);
}

internal static class OwnMatrices
{
    /// <summary>All matrices of a preparation, with the rows of own players who got a new list in place.</summary>
    public static async Task<IReadOnlyList<Matrix>> ListFollowingAsync(this IMatrixRepository matrices,
        Preparation preparation, Participant own, CancellationToken ct)
    {
        var all = await matrices.ListAsync(preparation.Id, ct);
        foreach (var matrix in all) matrix.FollowOwnLists(own);
        return all;
    }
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
    private const int MaxAttempts = 5;

    /// <summary>
    /// A team can have several copies: the link token says which one is meant, without it the caller's membership
    /// (edit rights first, then the longest). Link token or membership, whichever allows more. A signed-in caller who
    /// comes with a link becomes a member with the link's rights – except in the /demo tournament, which stays out of
    /// everyone's teams.
    /// </summary>
    public static async Task<(Preparation Preparation, AccessLevel Level, Tournament Tournament)> OpenAsync(
        IPreparationRepository preparations, ITournamentRepository tournaments, PreparationRef at, IClock clock,
        CancellationToken ct)
    {
        var tournament = await tournaments.FindBySlugAsync(at.Tournament.ToLowerInvariant(), ct);
        var team = tournament?.FindParticipant(at.Team.ToLowerInvariant());

        for (var attempt = 1; ; attempt++)
        {
            var copies = team is null ? [] : await preparations.ListByParticipantAsync(tournament!.Id, team.Id, ct);
            var preparation = copies.FirstOrDefault(p => p.AccessFor(at.Key) != AccessLevel.None) ?? OfMember(copies, at.Caller);
            if (preparation is null) throw ForbiddenException.NoAccess();

            var byLink = preparation.AccessFor(at.Key);
            var byMembership = at.Caller is { } user ? preparation.AccessOf(user.Id) : AccessLevel.None;
            var level = byLink > byMembership ? byLink : byMembership;
            if (level == AccessLevel.None) throw ForbiddenException.NoAccess();

            if (at.Caller is not null && !tournament!.IsShowcase && preparation.Join(at.Caller.Id, byLink, clock.Now))
            {
                try { await preparations.SaveAsync(preparation, ct); }
                catch (ConcurrencyException) when (attempt < MaxAttempts) { continue; } // changed meanwhile: look again
            }
            preparation.FollowOwnLists(team!);
            return (preparation, level, tournament!);
        }
    }

    private static Preparation? OfMember(IEnumerable<Preparation> copies, User? caller) =>
        caller is null ? null : copies
            .Where(p => p.AccessOf(caller.Id) != AccessLevel.None)
            .OrderByDescending(p => p.AccessOf(caller.Id))
            .ThenBy(p => p.Members.First(m => m.UserId == caller.Id).JoinedAt)
            .FirstOrDefault();
}
