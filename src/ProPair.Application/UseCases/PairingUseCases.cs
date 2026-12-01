using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Preparations;

namespace ProPair.Application.UseCases;

/// <param name="Advice">Recommendations; only computed when asked for (they are optional in the UI and cost up to a second).</param>
public sealed record PairingView(MatrixView Matrix, PairingSession Session, double FixedScore, PairingAdvice? Advice,
    AdviceMode? Mode, int UnratedCells);

/// <summary>Port: which advisor to use for a mode. Swap the implementation to change the algorithm.</summary>
public interface IPairingAdvisorProvider
{
    IPairingAdvisor For(AdviceMode mode);
}

public sealed class DefaultPairingAdvisorProvider : IPairingAdvisorProvider
{
    private readonly Dictionary<AdviceMode, IPairingAdvisor> _advisors =
        Enum.GetValues<AdviceMode>().ToDictionary(m => m, AdviceModes.Create);

    public IPairingAdvisor For(AdviceMode mode) => _advisors[mode];
}

/// <summary>
/// Loads (or starts) the live pairing against one opponent; optionally asks the advisor for recommendations. Entering
/// moves takes an account.
/// </summary>
public sealed class GetPairing(GetMatrix getMatrix, IPairingSessionRepository sessions, IPairingAdvisorProvider advisors)
{
    /// <param name="advice">null = no recommendations (they are optional in the UI and cost up to a second).</param>
    public async Task<PairingView> ExecuteAsync(PreparationRef at, string opponent, AdviceMode? advice = null,
        CancellationToken ct = default)
    {
        var matrix = await getMatrix.ExecuteAsync(at, opponent, ct);
        var session = await LoadAsync(matrix, ct);
        return Analyze(matrix, session, advice);
    }

    internal async Task<(MatrixView, PairingSession)> LoadForEditAsync(PreparationRef at, string opponent, CancellationToken ct)
    {
        var matrix = await getMatrix.ExecuteAsync(at, opponent, ct);
        if (matrix.Access < AccessLevel.Member) throw ForbiddenException.MembersOnly();
        return (matrix, await LoadAsync(matrix, ct));
    }

    internal PairingView Analyze(MatrixView matrix, PairingSession session, AdviceMode? mode)
    {
        var scale = matrix.Preparation.RatingScale;
        double Score(PlayerId own, PlayerId opp) =>
            matrix.Matrix.RatingAt(new CellKey(own, opp)) is { } key ? (double)(scale.Find(key)?.Score ?? 0) : 0;

        var unrated = matrix.Matrix.OwnPlayerIds.Count * matrix.Matrix.OpponentPlayerIds.Count - matrix.Matrix.Cells.Count;
        var fixedScore = session.State.Games.Sum(g => Score(g.Own, g.Opponent));
        var advice = mode is { } m ? advisors.For(m).Advise(session.State, Score) : null;
        return new PairingView(matrix, session, fixedScore, advice, mode, unrated);
    }

    private async Task<PairingSession> LoadAsync(MatrixView matrix, CancellationToken ct)
    {
        var own = matrix.Own.Roster.Select(p => p.Id).ToList();
        var opp = matrix.Opponent.Roster.Select(p => p.Id).ToList();
        // a guest only looks (the online pairing shows the invited team its board), nothing is stored for them
        var canEdit = matrix.Access >= AccessLevel.Member;

        var session = await sessions.FindAsync(matrix.Preparation.Id, matrix.Opponent.Id, ct);
        if (session is null)
        {
            session = PairingSession.Start(matrix.Preparation.Id, matrix.Opponent.Id, own, opp);
            if (canEdit) await sessions.SaveAsync(session, ct);
        }
        else
        {
            var followed = session.FollowOwnLists(matrix.Own);
            var changed = !session.OwnPlayerIds.SequenceEqual(own) || !session.OpponentPlayerIds.SequenceEqual(opp);
            if (changed) session.Restart(own, opp); // roster changed by a re-import
            if ((changed || followed) && canEdit) await sessions.SaveAsync(session, ct);
        }
        return session;
    }
}

public sealed class PlayPairingMove(GetPairing getPairing, IPairingSessionRepository sessions, PairingRecorder recorder)
{
    public async Task<PairingView> ExecuteAsync(PreparationRef at, string opponent, PairingMove move,
        AdviceMode? advice = null, CancellationToken ct = default)
    {
        var (matrix, session) = await getPairing.LoadForEditAsync(at, opponent, ct);
        session.Apply(move);
        if (advice is not null) session.NoteHintsShown();
        await sessions.SaveAsync(session, ct);
        await recorder.LiveAsync(matrix, session, at.Caller?.Id, ct);
        return getPairing.Analyze(matrix, session, advice);
    }
}

public sealed class UndoPairingMove(GetPairing getPairing, IPairingSessionRepository sessions)
{
    public async Task<PairingView> ExecuteAsync(PreparationRef at, string opponent, AdviceMode? advice = null,
        CancellationToken ct = default)
    {
        var (matrix, session) = await getPairing.LoadForEditAsync(at, opponent, ct);
        session.Undo();
        await sessions.SaveAsync(session, ct);
        return getPairing.Analyze(matrix, session, advice);
    }
}

public sealed class RestartPairing(GetPairing getPairing, IPairingSessionRepository sessions)
{
    public async Task<PairingView> ExecuteAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var (matrix, session) = await getPairing.LoadForEditAsync(at, opponent, ct);
        session.Restart(session.OwnPlayerIds, session.OpponentPlayerIds);
        await sessions.SaveAsync(session, ct);
        return getPairing.Analyze(matrix, session, null);
    }
}

/// <param name="Refused">The list was built on an older revision: nothing changed, <paramref name="View"/> is what is
/// stored.</param>
public sealed record SyncResult(PairingView View, bool Refused);

/// <summary>
/// The device sends its whole move list (entered offline or online); it replaces the stored one if it was built on the
/// stored revision.
/// </summary>
public sealed class SyncPairingMoves(GetPairing getPairing, IPairingSessionRepository sessions, PairingRecorder recorder)
{
    /// <param name="basedOn">The revision of the stored pairing the device built the list on.</param>
    /// <param name="hintsShown">The device showed recommendations while these moves were entered.</param>
    public async Task<SyncResult> ExecuteAsync(PreparationRef at, string opponent, IReadOnlyList<PairingMove> moves,
        int basedOn, bool hintsShown = false, CancellationToken ct = default)
    {
        try { return await SaveAsync(at, opponent, moves, basedOn, hintsShown, ct); }
        // saved by somebody else this very moment: look again, now it is an older list like any other
        catch (ConcurrencyException) { return await SaveAsync(at, opponent, moves, basedOn, hintsShown, ct); }
    }

    private async Task<SyncResult> SaveAsync(PreparationRef at, string opponent, IReadOnlyList<PairingMove> moves,
        int basedOn, bool hintsShown, CancellationToken ct)
    {
        var (matrix, session) = await getPairing.LoadForEditAsync(at, opponent, ct);
        // entered before one of our players got a new list: the moves follow that player like the stored ones
        var replaced = matrix.Own.ReplacedIds;
        var current = moves.Select(m => m.Renamed(id => replaced.GetValueOrDefault(id, id))).ToList();

        if (!session.TryReplaceMoves(current, basedOn))
            return new SyncResult(getPairing.Analyze(matrix, session, null), Refused: true);

        if (hintsShown && current.Count > 0) session.NoteHintsShown();
        await sessions.SaveAsync(session, ct);
        await recorder.LiveAsync(matrix, session, at.Caller?.Id, ct);
        return new SyncResult(getPairing.Analyze(matrix, session, null), Refused: false);
    }
}

/// <summary>
/// Precomputes the expensive part of the advice for a whole pairing so a device can recommend offline.
/// Keys refer to the roster order returned alongside (session order).
/// </summary>
public sealed class GetRoundValues(GetMatrix getMatrix, IPairingAdvisorProvider advisors)
{
    public async Task<(RoundValues Values, IReadOnlyList<PlayerId> Own, IReadOnlyList<PlayerId> Opponent)> ExecuteAsync(
        PreparationRef at, string opponent, AdviceMode mode, CancellationToken ct = default)
    {
        var matrix = await getMatrix.ExecuteAsync(at, opponent, ct);
        var own = matrix.Own.Roster.Select(p => p.Id).ToList();
        var opp = matrix.Opponent.Roster.Select(p => p.Id).ToList();
        var scale = matrix.Preparation.RatingScale;
        double Score(PlayerId o, PlayerId p) =>
            matrix.Matrix.RatingAt(new CellKey(o, p)) is { } key ? (double)(scale.Find(key)?.Score ?? 0) : 0;

        return (advisors.For(mode).Start(own, opp, Score).ExportRoundValues(), own, opp);
    }
}
