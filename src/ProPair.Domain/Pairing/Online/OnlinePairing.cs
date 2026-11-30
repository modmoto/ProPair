using System.Security.Cryptography;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;

namespace ProPair.Domain.Pairing.Online;

public readonly record struct OnlinePairingId(Guid Value)
{
    public static OnlinePairingId New() => new(Guid.CreateVersion7());
}

/// <summary>The two ends of an online pairing: the team that invites and the team it invites.</summary>
public enum PairingSide { Host, Guest }

/// <summary>What a side may pick in the current step: <paramref name="Count"/> of <paramref name="Players"/>.</summary>
public sealed record PickOptions(IReadOnlyList<PlayerId> Players, int Count)
{
    public static readonly PickOptions None = new([], 0);
}

/// <summary>
/// A pairing both teams play over the network, each picking only for itself. A pick is locked in and cannot be
/// changed; a step is revealed – becomes a move – once both sides are locked. Until then a side's pick is nobody
/// else's business (<see cref="PickOf"/> is only ever shown to that side).
/// The invited team comes in through the invite code and takes the one guest seat.
/// </summary>
public sealed class OnlinePairing : AggregateRoot<OnlinePairingId>
{
    private readonly List<PairingMove> _moves;
    private IReadOnlyList<PlayerId>? _hostPick;
    private IReadOnlyList<PlayerId>? _guestPick;

    public TournamentId TournamentId { get; }
    public PreparationId HostPreparationId { get; }
    public ParticipantId HostParticipantId { get; }
    public ParticipantId GuestParticipantId { get; }
    public IReadOnlyList<PlayerId> HostPlayerIds { get; private set; }
    public IReadOnlyList<PlayerId> GuestPlayerIds { get; private set; }

    /// <summary>The secret in the invite link.</summary>
    public ShareToken InviteCode { get; private set; }

    /// <summary>The secret of the device that took the guest seat; null while it is free.</summary>
    public string? SeatKey { get; private set; }

    public UserId? HostUser { get; private set; }
    public UserId? GuestUser { get; private set; }

    /// <summary>The invited team's own preparation, once its seat has proved it may edit it.</summary>
    public PreparationId? GuestPreparationId { get; private set; }

    public bool HostSawHints { get; private set; }
    public bool GuestSawHints { get; private set; }

    /// <summary>The finished pairing has arrived in the host's, resp. the guest's, own pairing.</summary>
    public bool ResultAtHost { get; private set; }
    public bool ResultAtGuest { get; private set; }

    /// <summary>Changes when the pairing starts over, so a pick meant for the old one is refused.</summary>
    public Guid RunId { get; private set; }

    /// <summary>The revealed steps, seen from the host.</summary>
    public IReadOnlyList<PairingMove> Moves => _moves;

    public PairingState State { get; private set; }
    public bool IsSeatTaken => SeatKey is not null;

    public OnlinePairing(OnlinePairingId id, TournamentId tournamentId, PreparationId hostPreparationId,
        ParticipantId hostParticipantId, ParticipantId guestParticipantId, IReadOnlyList<PlayerId> hostPlayerIds,
        IReadOnlyList<PlayerId> guestPlayerIds, ShareToken inviteCode, Guid runId, IEnumerable<PairingMove> moves,
        IReadOnlyList<PlayerId>? hostPick = null, IReadOnlyList<PlayerId>? guestPick = null, string? seatKey = null,
        UserId? hostUser = null, UserId? guestUser = null, PreparationId? guestPreparationId = null,
        bool hostSawHints = false, bool guestSawHints = false, bool resultAtHost = false, bool resultAtGuest = false)
        : base(id)
    {
        ResultAtHost = resultAtHost;
        ResultAtGuest = resultAtGuest;
        TournamentId = tournamentId;
        HostPreparationId = hostPreparationId;
        HostParticipantId = hostParticipantId;
        GuestParticipantId = guestParticipantId;
        HostPlayerIds = hostPlayerIds;
        GuestPlayerIds = guestPlayerIds;
        InviteCode = inviteCode;
        RunId = runId;
        _moves = moves.ToList();
        _hostPick = hostPick;
        _guestPick = guestPick;
        SeatKey = seatKey;
        HostUser = hostUser;
        GuestUser = guestUser;
        GuestPreparationId = guestPreparationId;
        HostSawHints = hostSawHints;
        GuestSawHints = guestSawHints;
        State = _moves.Aggregate(PairingState.Start(hostPlayerIds, guestPlayerIds), (s, m) => s.Apply(m));
    }

    public static OnlinePairing Start(TournamentId tournamentId, PreparationId hostPreparationId,
        ParticipantId host, ParticipantId guest, IReadOnlyList<PlayerId> hostPlayers, IReadOnlyList<PlayerId> guestPlayers)
    {
        if (host == guest) throw new DomainException("A team cannot pair against itself.");
        return new OnlinePairing(OnlinePairingId.New(), tournamentId, hostPreparationId, host, guest, hostPlayers,
            guestPlayers, ShareToken.New(), Guid.CreateVersion7(), []);
    }

    // ---------- the guest seat ----------

    public bool HoldsSeat(string? seatKey) => SeatKey is not null && seatKey == SeatKey;

    /// <summary>
    /// Takes the guest seat: the first one gets it. Whoever holds it comes back with its key – or signed in as the
    /// same user, e.g. on another device.
    /// </summary>
    /// <returns>The key of the seat.</returns>
    public string Join(string? seatKey, UserId? user)
    {
        var sameUser = user is not null && user == GuestUser;
        if (SeatKey is null)
            SeatKey = RandomNumberGenerator.GetString(ShareToken.Alphabet, 20);
        else if (!HoldsSeat(seatKey) && !sameUser)
            throw new DomainException("Someone has already joined with this link. Ask the other team to reset the seat.");
        GuestUser ??= user;
        return SeatKey;
    }

    public void AttachGuestPreparation(PreparationId preparation)
    {
        if (preparation == HostPreparationId) throw new DomainException("A team cannot pair against itself.");
        if (GuestPreparationId != preparation) ResultAtGuest = false;
        GuestPreparationId = preparation;
    }

    /// <summary>Frees the seat and replaces the invite code: the old link stops working. Revealed steps stay.</summary>
    public void ResetSeat()
    {
        InviteCode = ShareToken.New();
        SeatKey = null;
        GuestUser = null;
        GuestPreparationId = null;
        ResultAtGuest = false;
        _guestPick = null;
    }

    /// <summary>Starts over with the same link and the same guest, e.g. after a mis-tap or a changed roster.</summary>
    public void Restart(IReadOnlyList<PlayerId> hostPlayers, IReadOnlyList<PlayerId> guestPlayers)
    {
        State = PairingState.Start(hostPlayers, guestPlayers);
        HostPlayerIds = hostPlayers;
        GuestPlayerIds = guestPlayers;
        _moves.Clear();
        _hostPick = _guestPick = null;
        HostSawHints = GuestSawHints = false;
        ResultAtHost = ResultAtGuest = false;
        RunId = Guid.CreateVersion7();
    }

    // ---------- the result ----------

    /// <summary>The pairing is finished and a team with a preparation does not have it yet.</summary>
    public bool HasUndeliveredResult =>
        State.Step == PairingStep.Done && (!ResultAtHost || GuestPreparationId is not null && !ResultAtGuest);

    public void ResultDelivered(PairingSide side)
    {
        if (State.Step != PairingStep.Done) throw new DomainException("The pairing is not finished yet.");
        if (side == PairingSide.Host) ResultAtHost = true;
        else ResultAtGuest = true;
    }

    // ---------- picking ----------

    /// <summary>The side's locked pick of the current step; null while it has not locked in.</summary>
    public IReadOnlyList<PlayerId>? PickOf(PairingSide side) => side == PairingSide.Host ? _hostPick : _guestPick;

    /// <summary>The revealed steps as the side sees them: its own team first.</summary>
    public IReadOnlyList<PairingMove> MovesFor(PairingSide side) =>
        side == PairingSide.Host ? _moves.ToList() : _moves.Select(m => m.Mirrored()).ToList();

    /// <summary>What the side may pick now; nothing once it locked in or the pairing is over.</summary>
    public PickOptions OptionsFor(PairingSide side)
    {
        if (State.Step == PairingStep.Done || PickOf(side) is not null) return PickOptions.None;
        var host = side == PairingSide.Host;
        var remaining = host ? State.RemainingOwn : State.RemainingOpponent;
        var defender = host ? State.OwnDefender : State.OpponentDefender;
        return State.Step switch
        {
            PairingStep.Defenders => new PickOptions(remaining, 1),
            PairingStep.Attackers => new PickOptions(remaining.Where(p => p != defender).ToList(), 2),
            // one of the other team's attackers: the one our defender plays
            _ => new PickOptions(host ? State.OpponentAttackers : State.OwnAttackers, 1),
        };
    }

    /// <summary>Locks the side's pick for good. The second lock of a step reveals it.</summary>
    /// <param name="runId">The run the pick was made in.</param>
    /// <param name="step">Number of revealed steps when the pick was made.</param>
    public void LockIn(PairingSide side, Guid runId, int step, IReadOnlyList<PlayerId> players, bool hintsShown = false,
        UserId? user = null)
    {
        if (runId != RunId || step != _moves.Count) throw new DomainException("The pairing has moved on.");
        if (State.Step == PairingStep.Done) throw new DomainException("The pairing is finished.");
        if (PickOf(side) is { } locked)
        {
            if (locked.Count == players.Count && locked.All(players.Contains)) return; // sent twice
            throw new DomainException("Locked in – the pick cannot be changed.");
        }

        var options = OptionsFor(side);
        if (players.Count != options.Count || players.Distinct().Count() != players.Count ||
            !players.All(options.Players.Contains))
            throw new DomainException(options.Count == 2 ? "Pick two of your attackers." : "This player cannot be picked now.");

        if (side == PairingSide.Host)
        {
            _hostPick = players.ToList();
            HostSawHints |= hintsShown;
            HostUser = user ?? HostUser;
        }
        else
        {
            _guestPick = players.ToList();
            GuestSawHints |= hintsShown;
            GuestUser ??= user;
        }

        if (_hostPick is null || _guestPick is null) return;
        var move = PairingMove.Reveal(State.Step, _hostPick, _guestPick);
        State = State.Apply(move);
        _moves.Add(move);
        _hostPick = _guestPick = null;
    }
}
