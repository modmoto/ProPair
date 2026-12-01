using ProPair.Domain.Common;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Pairing;

public readonly record struct PairingSessionId(Guid Value)
{
    public static PairingSessionId New() => new(Guid.CreateVersion7());
}

/// <summary>
/// A live pairing against one opponent. Stores the entered moves; the state is derived by replaying them,
/// which makes undo trivial and keeps the rules in one place (<see cref="PairingState"/>).
/// </summary>
public sealed class PairingSession : AggregateRoot<PairingSessionId>
{
    private readonly List<PairingMove> _moves;

    public PreparationId PreparationId { get; }
    public ParticipantId OpponentParticipantId { get; }
    public IReadOnlyList<PlayerId> OwnPlayerIds { get; private set; }
    public IReadOnlyList<PlayerId> OpponentPlayerIds { get; private set; }
    public IReadOnlyList<PairingMove> Moves => _moves;
    public PairingState State { get; private set; }

    /// <summary>
    /// The version of the stored moves: it grows with every change of them. A device saving its own list says which
    /// version it built on.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Identifies one pairing from its first move on, also while it is corrected with undo. A new run begins when
    /// everything is taken back, the first step changes or the pairing starts over.
    /// </summary>
    public Guid RunId { get; private set; }

    /// <summary>Recommendations were on screen at some point of this run.</summary>
    public bool HintsShown { get; private set; }

    /// <summary>The moves of this run were taken over from an online pairing (which records them itself).</summary>
    public bool FromOnline { get; private set; }

    public PairingSession(PairingSessionId id, PreparationId preparationId, ParticipantId opponentParticipantId,
        IReadOnlyList<PlayerId> ownPlayerIds, IReadOnlyList<PlayerId> opponentPlayerIds, IEnumerable<PairingMove> moves,
        Guid? runId = null, bool hintsShown = false, bool fromOnline = false, int revision = 0) : base(id)
    {
        Revision = revision;
        RunId = runId ?? Guid.CreateVersion7();
        HintsShown = hintsShown;
        FromOnline = fromOnline;
        PreparationId = preparationId;
        OpponentParticipantId = opponentParticipantId;
        OwnPlayerIds = ownPlayerIds;
        OpponentPlayerIds = opponentPlayerIds;
        _moves = moves.ToList();
        State = Replay(ownPlayerIds, opponentPlayerIds, _moves);
    }

    public static PairingSession Start(PreparationId preparationId, ParticipantId opponentId,
        IReadOnlyList<PlayerId> own, IReadOnlyList<PlayerId> opponent) =>
        new(PairingSessionId.New(), preparationId, opponentId, own, opponent, []);

    public void Apply(PairingMove move)
    {
        State = State.Apply(move);
        _moves.Add(move);
        Revision++;
    }

    public void NoteHintsShown() => HintsShown = true;

    public void Undo()
    {
        if (_moves.Count == 0) return;
        _moves.RemoveAt(_moves.Count - 1);
        State = Replay(OwnPlayerIds, OpponentPlayerIds, _moves);
        if (_moves.Count == 0) NewRun();
        Revision++;
    }

    /// <summary>
    /// Takes over the moves entered on a device (possibly offline). The whole list is replayed through the rules,
    /// so an invalid list is rejected as a whole. Whoever saves first wins: a list built on an older revision does not
    /// replace anything. A list that is stored already counts as saved, e.g. when only the answer to it got lost.
    /// </summary>
    /// <param name="basedOn">The <see cref="Revision"/> the device built the list on.</param>
    /// <returns>False: the pairing was changed meanwhile and stays as it is.</returns>
    public bool TryReplaceMoves(IReadOnlyList<PairingMove> moves, int basedOn)
    {
        if (moves.SequenceEqual(_moves)) return true;
        if (basedOn != Revision) return false;

        State = Replay(OwnPlayerIds, OpponentPlayerIds, moves);
        if (_moves.Count > 0 && (moves.Count == 0 || !moves[0].Equals(_moves[0]))) NewRun();
        _moves.Clear();
        _moves.AddRange(moves);
        Revision++;
        return true;
    }

    /// <summary>The result of an online pairing between the two teams replaces whatever was entered here.</summary>
    public void TakeOverOnline(IReadOnlyList<PairingMove> moves, Guid runId)
    {
        State = Replay(OwnPlayerIds, OpponentPlayerIds, moves);
        _moves.Clear();
        _moves.AddRange(moves);
        RunId = runId;
        FromOnline = true;
        Revision++;
    }

    /// <summary>A new list of one of our own players does not touch the pairing: it moves to their new id.</summary>
    public bool FollowOwnLists(Participant own)
    {
        var replaced = own.ReplacedIds;
        if (!OwnPlayerIds.Any(replaced.ContainsKey)) return false;

        PlayerId Now(PlayerId id) => replaced.GetValueOrDefault(id, id);
        OwnPlayerIds = OwnPlayerIds.Select(Now).ToList();
        for (var i = 0; i < _moves.Count; i++) _moves[i] = _moves[i].Renamed(Now);
        State = Replay(OwnPlayerIds, OpponentPlayerIds, _moves);
        return true;
    }

    /// <summary>Starts over, e.g. after a roster change.</summary>
    public void Restart(IReadOnlyList<PlayerId> own, IReadOnlyList<PlayerId> opponent)
    {
        OwnPlayerIds = own;
        OpponentPlayerIds = opponent;
        _moves.Clear();
        State = PairingState.Start(own, opponent);
        NewRun();
        Revision++;
    }

    private void NewRun()
    {
        RunId = Guid.CreateVersion7();
        HintsShown = false;
        FromOnline = false;
    }

    private static PairingState Replay(IReadOnlyList<PlayerId> own, IReadOnlyList<PlayerId> opp, IEnumerable<PairingMove> moves) =>
        moves.Aggregate(PairingState.Start(own, opp), (s, m) => s.Apply(m));
}
