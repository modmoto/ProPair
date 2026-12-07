using System.Collections.Concurrent;
using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Online;
using ProPair.Domain.Pairing.Records;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>Whether the other team is there: never seen, seen just now, or gone quiet.</summary>
public enum OpponentConnection { Waiting, Joined, Lost }

/// <summary>The invite link has been claimed: the guest seat is taken.</summary>
/// <param name="Name">Who took it; null without a sign-in.</param>
public sealed record SeatClaim(string? Name)
{
    internal static async Task<SeatClaim?> OfAsync(OnlinePairing pairing, IUserRepository users, CancellationToken ct) =>
        !pairing.IsSeatTaken ? null
        : new SeatClaim(pairing.GuestUser is { } id ? (await users.GetAsync(id, ct))?.DisplayName : null);
}

/// <summary>An online pairing as one side may see it.</summary>
/// <param name="Claim">Only for the inviting team, once its link is claimed.</param>
public sealed record OnlineView(
    OnlinePairing Pairing, PairingSide Side, Tournament Tournament, Participant Own, Participant Opponent,
    OpponentConnection Connection, SeatClaim? Claim = null)
{
    public PairingSide Other => Side == PairingSide.Host ? PairingSide.Guest : PairingSide.Host;
}

/// <summary>What the invite link leads to, before joining.</summary>
/// <param name="YourSeat">The signed-in caller took the seat before, perhaps on another device.</param>
/// <param name="OwnLink">The signed-in caller is a member of the inviting team: the link is for the other one.</param>
public sealed record OnlineInvite(
    Tournament Tournament, Participant Host, Participant Guest, bool SeatTaken, bool YourSeat, bool OwnLink);

/// <summary>
/// Port: when each side of an online pairing was last heard of. Short lived and written every second or two, so it
/// is not part of the aggregate.
/// </summary>
public interface IOnlinePresence
{
    void Seen(OnlinePairingId pairing, PairingSide side);
    void Forget(OnlinePairingId pairing, PairingSide side);
    DateTimeOffset? LastSeen(OnlinePairingId pairing, PairingSide side);
}

/// <summary>Kept in memory: the app runs as one instance, and after a restart the next poll fills it again.</summary>
public sealed class InMemoryPresence(IClock clock) : IOnlinePresence
{
    private readonly ConcurrentDictionary<(OnlinePairingId, PairingSide), DateTimeOffset> _seen = new();

    public void Seen(OnlinePairingId pairing, PairingSide side) => _seen[(pairing, side)] = clock.Now;
    public void Forget(OnlinePairingId pairing, PairingSide side) => _seen.TryRemove((pairing, side), out _);

    public DateTimeOffset? LastSeen(OnlinePairingId pairing, PairingSide side) =>
        _seen.TryGetValue((pairing, side), out var at) ? at : null;
}

/// <summary>Shared by the use cases of both sides: loading, saving with retry, presence.</summary>
public sealed class OnlinePairings(
    IOnlinePairingRepository pairings, ITournamentRepository tournaments, IOnlinePresence presence, IClock clock,
    OnlineResults results, IUserRepository users)
{
    private const int MaxAttempts = 5;

    /// <summary>The app polls every second or two; after this silence a side counts as gone.</summary>
    public static readonly TimeSpan LostAfter = TimeSpan.FromSeconds(8);

    internal static ForbiddenException SeatGone() =>
        new("This invite link no longer works. Ask the other team for a new one.");

    /// <summary>Load → change → save; both sides may lock in at the same moment, then the loser tries again.</summary>
    internal async Task<OnlinePairing> ChangeAsync(Func<Task<OnlinePairing>> load, Action<OnlinePairing> change,
        CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var pairing = await load();
            change(pairing);
            try
            {
                await pairings.SaveAsync(pairing, ct);
                return pairing;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                await Task.Delay(Random.Shared.Next(10, 50) * attempt, ct);
            }
        }
    }

    /// <summary>The pairing as a side sees it; looking counts as being there.</summary>
    internal async Task<OnlineView> ViewAsync(OnlinePairing pairing, PairingSide side, CancellationToken ct)
    {
        presence.Seen(pairing.Id, side);
        var tournament = await tournaments.GetAsync(pairing.TournamentId, ct) ?? throw new NotFoundException("Tournament");
        var host = tournament.GetParticipant(pairing.HostParticipantId);
        var guest = tournament.GetParticipant(pairing.GuestParticipantId);

        // a re-import changed a roster: the picks refer to players who are gone, so it starts over
        var hostIds = host.Roster.Select(p => p.Id).ToList();
        var guestIds = guest.Roster.Select(p => p.Id).ToList();
        if (!pairing.HostPlayerIds.SequenceEqual(hostIds) || !pairing.GuestPlayerIds.SequenceEqual(guestIds))
        {
            pairing.Restart(hostIds, guestIds);
            await pairings.SaveAsync(pairing, ct);
        }

        if (pairing.HasUndeliveredResult)
        {
            try
            {
                await results.DeliverAsync(pairing, tournament, ct);
                await pairings.SaveAsync(pairing, ct);
            }
            catch (ConcurrencyException) { /* the other side was at it: the next look finishes what is left */ }
        }

        var other = side == PairingSide.Host ? PairingSide.Guest : PairingSide.Host;
        var seen = other == PairingSide.Guest && !pairing.IsSeatTaken ? null : presence.LastSeen(pairing.Id, other);
        var connection = seen is not { } at ? OpponentConnection.Waiting
            : clock.Now - at <= LostAfter ? OpponentConnection.Joined
            : OpponentConnection.Lost;
        var (own, opponent) = side == PairingSide.Host ? (host, guest) : (guest, host);
        var claim = side == PairingSide.Host ? await SeatClaim.OfAsync(pairing, users, ct) : null;
        return new OnlineView(pairing, side, tournament, own, opponent, connection, claim);
    }
}

/// <summary>
/// A finished online pairing reaches both teams: it becomes the pairing of the host's preparation and – if connected
/// – of the invited team's, and it is recorded once with both matrices. Safe to repeat.
/// </summary>
public sealed class OnlineResults(
    IPreparationRepository preparations, IMatrixRepository matrices, IPairingSessionRepository sessions,
    IPairingRecordRepository records, IClock clock)
{
    internal async Task DeliverAsync(OnlinePairing pairing, Tournament tournament, CancellationToken ct)
    {
        var host = await SideAsync(pairing, tournament, PairingSide.Host, ct);
        var guest = await SideAsync(pairing, tournament, PairingSide.Guest, ct);

        if (!tournament.IsShowcase)
            await records.SaveAsync(new PairingRecord(pairing.RunId, PairingKind.Online, tournament.Id, host, guest,
                pairing.Moves.ToList(), clock.Now), ct);

        if (!pairing.ResultAtHost)
        {
            await TakeOverAsync(pairing, PairingSide.Host, pairing.HostPreparationId, pairing.GuestParticipantId, ct);
            pairing.ResultDelivered(PairingSide.Host);
        }
        if (pairing.GuestPreparationId is { } theirs && !pairing.ResultAtGuest)
        {
            await TakeOverAsync(pairing, PairingSide.Guest, theirs, pairing.HostParticipantId, ct);
            pairing.ResultDelivered(PairingSide.Guest);
        }
    }

    private async Task TakeOverAsync(OnlinePairing pairing, PairingSide side, PreparationId preparation,
        ParticipantId opponent, CancellationToken ct)
    {
        var host = side == PairingSide.Host;
        var own = host ? pairing.HostPlayerIds : pairing.GuestPlayerIds;
        var theirs = host ? pairing.GuestPlayerIds : pairing.HostPlayerIds;

        var session = await sessions.FindAsync(preparation, opponent, ct)
                      ?? PairingSession.Start(preparation, opponent, own, theirs);
        if (!session.OwnPlayerIds.SequenceEqual(own) || !session.OpponentPlayerIds.SequenceEqual(theirs))
            session.Restart(own, theirs);
        session.TakeOverOnline(pairing.MovesFor(side), pairing.RunId);
        await sessions.SaveAsync(session, ct);
    }

    /// <summary>A team of the pairing with its matrix, if it has a preparation here.</summary>
    private async Task<RecordedSide> SideAsync(OnlinePairing pairing, Tournament tournament, PairingSide side,
        CancellationToken ct)
    {
        var host = side == PairingSide.Host;
        var team = tournament.GetParticipant(host ? pairing.HostParticipantId : pairing.GuestParticipantId);
        var opponent = host ? pairing.GuestParticipantId : pairing.HostParticipantId;
        var preparationId = host ? pairing.HostPreparationId : pairing.GuestPreparationId;
        var preparation = preparationId is { } id ? await preparations.GetAsync(id, ct) : null;
        var matrix = preparation is null ? null : await matrices.FindAsync(preparation.Id, opponent, ct);
        matrix?.FollowOwnLists(team);

        var bare = new RecordedSide(team.Name, PairingRecorder.Players(team), [], [],
            host ? pairing.HostSawHints : pairing.GuestSawHints, host ? pairing.HostUser : pairing.GuestUser,
            preparation?.Id);
        return preparation is null || matrix is null ? bare : bare with
        {
            Scale = preparation.RatingScale.Levels.ToList(),
            Ratings = PairingRecorder.Ratings(matrix, preparation.RatingScale),
        };
    }
}

// ---------- the inviting team: a preparation with edit rights ----------

/// <summary>"Create online pairing link": one per matchup, asked again it is the same one.</summary>
public sealed class HostOnlinePairing(
    GetMatrix getMatrix, IOnlinePairingRepository pairings, OnlinePairings online, IOnlinePresence presence)
{
    private async Task<(MatrixView Matrix, Func<Task<OnlinePairing?>> Find)> OpenAsync(PreparationRef at, string opponent,
        CancellationToken ct)
    {
        var matrix = await getMatrix.ExecuteAsync(at, opponent, ct);
        if (matrix.Tournament.IsSingle) throw new DomainException("Single tournaments have no pairing.");
        if (matrix.Access < AccessLevel.Member) throw ForbiddenException.MembersOnly();
        return (matrix, () => pairings.FindAsync(matrix.Preparation.Id, matrix.Opponent.Id, ct));
    }

    public async Task<OnlineView> CreateAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var (matrix, find) = await OpenAsync(at, opponent, ct);
        var pairing = await find();
        if (pairing is null)
        {
            pairing = OnlinePairing.Start(matrix.Tournament.Id, matrix.Preparation.Id, matrix.Own.Id, matrix.Opponent.Id,
                matrix.Own.Roster.Select(p => p.Id).ToList(), matrix.Opponent.Roster.Select(p => p.Id).ToList());
            try { await pairings.SaveAsync(pairing, ct); }
            catch (ConcurrencyException) { pairing = await find() ?? throw new ConcurrencyException(); }
        }
        return await online.ViewAsync(pairing, PairingSide.Host, ct);
    }

    public async Task<OnlineView> GetAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var (_, find) = await OpenAsync(at, opponent, ct);
        return await online.ViewAsync(await find() ?? throw new NotFoundException("Online pairing"), PairingSide.Host, ct);
    }

    public Task<OnlineView> LockInAsync(PreparationRef at, string opponent, Guid run, int step,
        IReadOnlyList<PlayerId> players, bool hintsShown = false, CancellationToken ct = default) =>
        ChangeAsync(at, opponent, p => p.LockIn(PairingSide.Host, run, step, players, hintsShown, at.Caller?.Id), ct);

    public async Task<OnlineView> ResetSeatAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var view = await ChangeAsync(at, opponent, p => p.ResetSeat(), ct);
        presence.Forget(view.Pairing.Id, PairingSide.Guest);
        return view with { Connection = OpponentConnection.Waiting };
    }

    private async Task<OnlineView> ChangeAsync(PreparationRef at, string opponent, Action<OnlinePairing> change,
        CancellationToken ct)
    {
        var (_, find) = await OpenAsync(at, opponent, ct);
        var pairing = await online.ChangeAsync(
            async () => await find() ?? throw new NotFoundException("Online pairing"), change, ct);
        return await online.ViewAsync(pairing, PairingSide.Host, ct);
    }
}

// ---------- the invited team: the invite code and its seat ----------

public sealed record JoinedSeat(string SeatKey, OnlineView View);

public sealed class GuestOnlinePairing(
    IOnlinePairingRepository pairings, IPreparationRepository preparations, ITournamentRepository tournaments,
    OnlinePairings online, OpenDemoTeam demoTeam, IClock clock)
{
    private async Task<OnlinePairing> FindAsync(string code, CancellationToken ct) =>
        await pairings.FindByCodeAsync(code.ToLowerInvariant(), ct) ?? throw OnlinePairings.SeatGone();

    private async Task<OnlinePairing> SeatedAsync(string code, string? seatKey, CancellationToken ct)
    {
        var pairing = await FindAsync(code, ct);
        return pairing.HoldsSeat(seatKey) ? pairing : throw OnlinePairings.SeatGone();
    }

    public async Task<OnlineInvite> InviteAsync(string code, Domain.Users.User? caller = null,
        CancellationToken ct = default)
    {
        var pairing = await FindAsync(code, ct);
        var tournament = await tournaments.GetAsync(pairing.TournamentId, ct) ?? throw new NotFoundException("Tournament");
        return new OnlineInvite(tournament, tournament.GetParticipant(pairing.HostParticipantId),
            tournament.GetParticipant(pairing.GuestParticipantId), pairing.IsSeatTaken,
            caller is not null && pairing.IsSeatTaken && caller.Id == pairing.GuestUser,
            caller is not null && IsMember(await preparations.GetAsync(pairing.HostPreparationId, ct), caller));
    }

    private static bool IsMember(Preparation? preparation, Domain.Users.User user) =>
        preparation is not null && preparation.AccessOf(user.Id) != AccessLevel.None;

    /// <summary>
    /// Takes the guest seat, or comes back to it. A <paramref name="preparationKey"/> or membership of the invited
    /// team's own preparation connects it: the result then reaches that team too. The invite code alone opens nothing
    /// of that preparation. In the demo the invited team's preparation is open to everybody and always connected.
    /// </summary>
    public async Task<JoinedSeat> JoinAsync(string code, string? seatKey, string? preparationKey, Domain.Users.User? caller,
        CancellationToken ct = default)
    {
        var invited = await FindAsync(code, ct);
        var host = await preparations.GetAsync(invited.HostPreparationId, ct) ?? throw OnlinePairings.SeatGone();
        if (caller is not null && IsMember(host, caller))
            throw new DomainException("This is your own invite link – send it to the other team.");

        var key = "";
        var pairing = await online.ChangeAsync(() => FindAsync(code, ct), p => key = p.Join(seatKey, caller?.Id), ct);

        var own = await GuestPreparationAsync(pairing, preparationKey, caller, ct);
        if (own is not null)
            pairing = await online.ChangeAsync(() => FindAsync(code, ct), p => p.AttachGuestPreparation(own.Id), ct);
        return new JoinedSeat(key, await online.ViewAsync(pairing, PairingSide.Guest, ct));
    }

    private async Task<Preparation?> GuestPreparationAsync(OnlinePairing pairing, string? preparationKey,
        Domain.Users.User? caller, CancellationToken ct)
    {
        var tournament = await tournaments.GetAsync(pairing.TournamentId, ct) ?? throw new NotFoundException("Tournament");
        if (tournament.IsShowcase) // opened now if nobody has been there yet, so the result has a place to go
            await demoTeam.ExecuteAsync(pairing.GuestParticipantId, ct);
        var copies = await preparations.ListByParticipantAsync(pairing.TournamentId, pairing.GuestParticipantId, ct);
        return copies.FirstOrDefault(p => p.AccessFor(preparationKey, clock.Now) != AccessLevel.None)
               ?? copies.FirstOrDefault(p => caller is not null && IsMember(p, caller))
               ?? (tournament.IsShowcase ? copies.MinBy(p => p.CreatedAt) : null);
    }

    public async Task<OnlineView> GetAsync(string code, string? seatKey, CancellationToken ct = default) =>
        await online.ViewAsync(await SeatedAsync(code, seatKey, ct), PairingSide.Guest, ct);

    public async Task<OnlineView> LockInAsync(string code, string? seatKey, Guid run, int step,
        IReadOnlyList<PlayerId> players, bool hintsShown = false, CancellationToken ct = default)
    {
        var pairing = await online.ChangeAsync(() => SeatedAsync(code, seatKey, ct),
            p => p.LockIn(PairingSide.Guest, run, step, players, hintsShown), ct);
        return await online.ViewAsync(pairing, PairingSide.Guest, ct);
    }
}
