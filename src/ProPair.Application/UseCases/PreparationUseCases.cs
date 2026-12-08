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
/// "Create pairing matrix": starts one's own copy of a team's preparation and makes the caller its admin. Anybody signed in may,
/// however many copies the team has – nobody is locked out. One prepares one team per tournament.
/// </summary>
public sealed class StartPreparation(
    ITournamentRepository tournaments, ITeamRepository teams, IPreparationRepository preparations,
    IUserRepository users, IClock clock)
{
    public const string DemoTaken = "The demo team belongs to everybody.";
    public const string AlreadyInATeam = "You already have a team in this tournament – leave it first.";

    public Task<StartedPreparation> ExecuteAsync(TournamentId tournamentId, ParticipantId ownParticipantId,
        User caller, CancellationToken ct = default) =>
        // the same tap twice at once must not make two copies
        MembershipGate.RunAsync(caller.Id, () => StartAsync(tournamentId, ownParticipantId, caller, ct), ct);

    private async Task<StartedPreparation> StartAsync(TournamentId tournamentId, ParticipantId ownParticipantId,
        User caller, CancellationToken ct)
    {
        var tournament = await tournaments.GetAsync(tournamentId, ct) ?? throw new NotFoundException("Tournament");
        var participant = tournament.GetParticipant(ownParticipantId);
        if ((await preparations.ListByMemberAsync(caller.Id, ct)).Any(p => p.TournamentId == tournament.Id))
            throw new ConflictException(AlreadyInATeam);

        // MVP: the team is identified by the participant name; later teams get their own management.
        var team = await teams.FindByNameAsync(participant.Name, ct);
        if (team is null)
        {
            team = Team.Create(participant.Name);
            await teams.SaveAsync(team, ct);
        }

        // /demo opens the one preparation of its tournament: a second one must not take its place
        if (tournament.IsShowcase) throw new ConflictException(DemoTaken);

        var preparation = Preparation.Start(team, tournament, ownParticipantId, clock.Now, caller.Id);
        await preparations.SaveAsync(preparation, ct);
        if (tournament.SoloPlayer(participant) is not null)
        {
            caller.PickedAs(participant.Roster[0].Name);
            await users.SaveAsync(caller, ct);
        }

        return new StartedPreparation(preparation, tournament, participant);
    }
}

/// <summary>A copy somebody else is working on, as far as a stranger may know it.</summary>
/// <param name="Name">Somebody who is in it and can be asked for the link: an admin, the creator first. Null when
/// nobody is known.</param>
public sealed record TeamClaim(string? Name, DateTimeOffset LastActiveAt);

/// <summary>
/// What the tournament page says before it makes another copy, so that team mates find each other. Copies without a single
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
            // whoever left cannot be asked any more; only admins hand out the link
            var contact = preparation.Members
                .OrderByDescending(m => m.IsAdmin)
                .ThenByDescending(m => m.UserId == preparation.CreatedBy)
                .ThenBy(m => m.JoinedAt)
                .FirstOrDefault();
            var user = contact is null ? null : await users.GetAsync(contact.UserId, ct);
            claims.Add(new TeamClaim(user?.DisplayName, last?.OccurredAt ?? preparation.CreatedAt));
        }
        return claims.OrderByDescending(c => c.LastActiveAt).Take(Shown).ToList();
    }
}

/// <summary>The signed-in caller of a request and the player they are in this preparation (if known).</summary>
/// <param name="NonPlaying">They said they don't play: coach, NPC.</param>
public sealed record CallerView(string Name, PlayerId? Player, bool NonPlaying = false)
{
    internal static CallerView? Of(PreparationRef at, Preparation preparation, Tournament tournament, Participant own) =>
        at.Caller is { } user
            ? new CallerView(user.DisplayName,
                tournament.SoloPlayer(own) ?? user.PlayerIn(preparation.Id, own)?.Id,
                !tournament.IsSingle && user.IsNonPlaying(preparation.Id))
            : null;
}

public sealed record PreparationView(
    Preparation Preparation, AccessLevel Access, Tournament Tournament, Participant Own,
    IReadOnlyList<OpponentView> Opponents, ExitOptions Exit, CallerView? Caller = null)
{
    /// <summary>The whole team against all opponents.</summary>
    public RatingProgress Team => RatingProgress.Sum(Opponents.Select(o => o.Team));

    /// <summary>One player's row against all opponents; null when we don't know who is asking.</summary>
    public RatingProgress? Mine => Opponents.Any(o => o.Mine is not null)
        ? RatingProgress.Sum(Opponents.Select(o => o.Mine.GetValueOrDefault()))
        : null;
}

/// <summary>The ways out of a team for whoever is looking at it.</summary>
/// <param name="CanDelete">Discard this copy of the preparation, with everybody in it.</param>
/// <param name="CanLeave">Go and let the preparation be. For a guest that only concerns the device.</param>
public sealed record ExitOptions(bool CanDelete, bool CanLeave)
{
    internal static ExitOptions Of(Preparation preparation, Tournament tournament, Actor actor)
    {
        if (tournament.IsShowcase) return new(false, false); // the demo belongs to nobody
        var member = actor.User is { } user && preparation.AccessOf(user) != AccessLevel.None;
        return new(preparation.CanBeDeleted(actor), !member || preparation.CanRemove(actor.User!.Value, actor));
    }
}

/// <param name="Team">Progress of the whole team against this opponent.</param>
/// <param name="Mine">Progress of one player's row; null when we don't know who is asking.</param>
/// <param name="Rating">Single tournament: the rating level against this player, if rated.</param>
public sealed record OpponentView(Participant Participant, RatingProgress Team, RatingProgress? Mine,
    string? Rating = null)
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
        var caller = CallerView.Of(at, preparation, tournament, own);
        PlayerId[]? mine = (tournament.SoloPlayer(own) ?? caller?.Player ?? me) is { } id && ownIds.Contains(id) ? [id] : null;
        var rated = (await matrices.ListFollowingAsync(preparation, own, ct))
            .ToDictionary(m => m.OpponentParticipantId, m => m.Cells);

        var opponents = tournament.Participants
            .Where(p => p.Id != own.Id)
            .Select(p =>
            {
                var values = rated.GetValueOrDefault(p.Id);
                List<CellKey> cells = values?.Keys.ToList() ?? [];
                var theirs = p.Roster.Select(x => x.Id).ToList();
                var rating = tournament.SoloPlayer(own) is { } solo && theirs.Count == 1
                    ? values?.GetValueOrDefault(new CellKey(solo, theirs[0]))
                    : null;
                return new OpponentView(p, RatingProgress.Of(cells, ownIds, theirs),
                    mine is null ? null : RatingProgress.Of(cells, mine, theirs), rating);
            })
            .OrderBy(o => o.IsDone) // stable: unfinished first
            .ToList();

        return new PreparationView(preparation, access, tournament, own, opponents,
            ExitOptions.Of(preparation, tournament, new Actor(at.Caller?.Id, access)), caller);
    }
}

/// <summary>An admin deletes this copy with everything in it.</summary>
public sealed class DeletePreparation(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IPairingSessionRepository sessions, IOnlinePairingRepository onlinePairings, IUserRepository users, IClock clock)
{
    private const int MaxAttempts = 5;

    public async Task ExecuteAsync(PreparationRef at, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (preparation, access, tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
            if (tournament.IsShowcase) throw new ForbiddenException("The demo stays.");
            if (access != AccessLevel.Admin) throw ForbiddenException.AdminsOnly();
            if (at.Caller is not null) SoloName.Disown(at.Caller, tournament, preparation);
            try
            {
                await RemoveAsync(preparation, at.Caller, ct);
                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { } // somebody joined meanwhile: look again
        }
    }

    /// <summary>Removes a preparation nobody has to be asked about any more.</summary>
    /// <exception cref="ConcurrencyException">It changed since it was loaded; nothing is removed.</exception>
    internal async Task RemoveAsync(Preparation preparation, User? by, CancellationToken ct)
    {
        await preparations.DeleteAsync(preparation, ct); // first: from now on nobody gets in
        await matrices.DeleteMatricesAsync(preparation.Id, ct);
        await sessions.DeleteSessionsAsync(preparation.Id, ct);
        await onlinePairings.DeleteOnlinePairingsAsync(preparation.Id, ct);
        if (by is not null)
        {
            by.UnlinkPlayer(preparation.Id);
            await users.SaveAsync(by, ct);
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
            await matrices.SaveAsync(matrix, ct);
        }
        else
        {
            var followed = matrix.FollowOwnLists(own);
            if (matrix.SyncPlayers(ownIds, oppIds) || followed) await matrices.SaveAsync(matrix, ct);
        }

        return new MatrixView(preparation, access, tournament, own, them, matrix, CallerView.Of(at, preparation, tournament, own));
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
    /// <summary>
    /// A team can have several copies: the link token says which one is meant, without it the caller's membership
    /// (as admin first, then the longest). Link or membership, whichever allows more. Coming with the link makes
    /// nobody a member – that is what accepting the invite does. The demo tournament is open to everybody: each team
    /// has one shared preparation, no link or account is needed and everybody is an admin there.
    /// </summary>
    public static async Task<(Preparation Preparation, AccessLevel Level, Tournament Tournament)> OpenAsync(
        IPreparationRepository preparations, ITournamentRepository tournaments, PreparationRef at, IClock clock,
        CancellationToken ct)
    {
        var tournament = await tournaments.FindBySlugAsync(at.Tournament.ToLowerInvariant(), ct);
        var team = tournament?.FindParticipant(at.Team.ToLowerInvariant());
        var copies = team is null ? [] : await preparations.ListByParticipantAsync(tournament!.Id, team.Id, ct);
        var now = clock.Now;
        var preparation = copies.FirstOrDefault(p => p.AccessFor(at.Key, now) != AccessLevel.None)
                          ?? OfMember(copies, at.Caller)
                          ?? (tournament?.IsShowcase == true ? copies.MinBy(p => p.CreatedAt) : null)
                          ?? throw ForbiddenException.NoAccess();

        var byLink = preparation.AccessFor(at.Key, now);
        var byMembership = at.Caller is { } user ? preparation.AccessOf(user.Id) : AccessLevel.None;
        var level = tournament!.IsShowcase ? AccessLevel.Admin
            : byLink > byMembership ? byLink : byMembership;
        if (level == AccessLevel.None) throw ForbiddenException.NoAccess();
        preparation.FollowOwnLists(team!);
        return (preparation, level, tournament!);
    }

    private static Preparation? OfMember(IEnumerable<Preparation> copies, User? caller) =>
        caller is null ? null : copies
            .Where(p => p.AccessOf(caller.Id) != AccessLevel.None)
            .OrderByDescending(p => p.AccessOf(caller.Id))
            .ThenBy(p => p.Members.First(m => m.UserId == caller.Id).JoinedAt)
            .FirstOrDefault();
}
