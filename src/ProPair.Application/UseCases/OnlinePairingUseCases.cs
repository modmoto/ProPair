using System.Collections.Concurrent;
using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing.Online;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>Whether the other team is there: never seen, seen just now, or gone quiet.</summary>
public enum OpponentConnection { Waiting, Joined, Lost }

/// <summary>An online pairing as one side may see it.</summary>
public sealed record OnlineView(
    OnlinePairing Pairing, PairingSide Side, Tournament Tournament, Participant Own, Participant Opponent,
    OpponentConnection Connection)
{
    public PairingSide Other => Side == PairingSide.Host ? PairingSide.Guest : PairingSide.Host;
}

/// <summary>What the invite link leads to, before joining.</summary>
public sealed record OnlineInvite(Tournament Tournament, Participant Host, Participant Guest, bool SeatTaken);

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
    IOnlinePairingRepository pairings, ITournamentRepository tournaments, IOnlinePresence presence, IClock clock)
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

        var other = side == PairingSide.Host ? PairingSide.Guest : PairingSide.Host;
        var seen = other == PairingSide.Guest && !pairing.IsSeatTaken ? null : presence.LastSeen(pairing.Id, other);
        var connection = seen is not { } at ? OpponentConnection.Waiting
            : clock.Now - at <= LostAfter ? OpponentConnection.Joined
            : OpponentConnection.Lost;
        var (own, opponent) = side == PairingSide.Host ? (host, guest) : (guest, host);
        return new OnlineView(pairing, side, tournament, own, opponent, connection);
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
        if (matrix.Access != AccessLevel.Edit) throw ForbiddenException.ReadOnly();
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

    public Task<OnlineView> RestartAsync(PreparationRef at, string opponent, CancellationToken ct = default) =>
        ChangeAsync(at, opponent, p => p.Restart(p.HostPlayerIds, p.GuestPlayerIds), ct);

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
    OnlinePairings online)
{
    private async Task<OnlinePairing> FindAsync(string code, CancellationToken ct) =>
        await pairings.FindByCodeAsync(code.ToLowerInvariant(), ct) ?? throw OnlinePairings.SeatGone();

    private async Task<OnlinePairing> SeatedAsync(string code, string? seatKey, CancellationToken ct)
    {
        var pairing = await FindAsync(code, ct);
        return pairing.HoldsSeat(seatKey) ? pairing : throw OnlinePairings.SeatGone();
    }

    public async Task<OnlineInvite> InviteAsync(string code, CancellationToken ct = default)
    {
        var pairing = await FindAsync(code, ct);
        var tournament = await tournaments.GetAsync(pairing.TournamentId, ct) ?? throw new NotFoundException("Tournament");
        return new OnlineInvite(tournament, tournament.GetParticipant(pairing.HostParticipantId),
            tournament.GetParticipant(pairing.GuestParticipantId), pairing.IsSeatTaken);
    }

    /// <summary>
    /// Takes the guest seat, or comes back to it. A <paramref name="preparationKey"/> or membership with edit rights on
    /// the invited team's own preparation connects it: the result then reaches that team too. The invite code alone
    /// opens nothing of that preparation.
    /// </summary>
    public async Task<JoinedSeat> JoinAsync(string code, string? seatKey, string? preparationKey, Domain.Users.User? caller,
        CancellationToken ct = default)
    {
        var invited = await FindAsync(code, ct);
        var host = await preparations.GetAsync(invited.HostPreparationId, ct) ?? throw OnlinePairings.SeatGone();
        if (caller is not null && host.AccessOf(caller.Id) != AccessLevel.None)
            throw new DomainException("This is your own invite link – send it to the other team.");

        var key = "";
        var pairing = await online.ChangeAsync(() => FindAsync(code, ct), p => key = p.Join(seatKey, caller?.Id), ct);

        var own = await preparations.FindByParticipantAsync(pairing.TournamentId, pairing.GuestParticipantId, ct);
        if (own is not null)
        {
            var byMembership = caller is null ? AccessLevel.None : own.AccessOf(caller.Id);
            if (own.AccessFor(preparationKey) == AccessLevel.Edit || byMembership == AccessLevel.Edit)
                pairing = await online.ChangeAsync(() => FindAsync(code, ct), p => p.AttachGuestPreparation(own.Id), ct);
        }
        return new JoinedSeat(key, await online.ViewAsync(pairing, PairingSide.Guest, ct));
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
