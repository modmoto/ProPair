using System.Security.Cryptography;
using System.Text;
using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Records;
using ProPair.Domain.Ratings;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <param name="Captain">Who practised, numbered in the order they first appear (null: unknown) – the export names nobody.</param>
public sealed record ExportedPairing(int? Captain, PairingRecord Record, IReadOnlyList<RecordedDecision> Decisions);

/// <summary>
/// Admin: every finished practice pairing, oldest first, with what the app's strategies would have picked at each step.
/// </summary>
public sealed class ExportPracticePairings(IPairingRecordRepository records)
{
    public async Task<IReadOnlyList<ExportedPairing>> ExecuteAsync(CancellationToken ct = default)
    {
        var all = await records.ListPracticeAsync(ct);
        var captains = all.Select(r => r.Own.User).OfType<UserId>().Distinct()
            .Select((user, i) => (user, Number: i + 1)).ToDictionary(x => x.user, x => x.Number);
        // every pairing solves its own game trees: use all cores
        return all.AsParallel().AsOrdered().WithCancellation(ct)
            .Select(r => new ExportedPairing(r.Own.User is { } user ? captains[user] : null, r, r.Decisions()))
            .ToList();
    }
}

/// <summary>
/// Keeps every finished pairing – practice and real – as a <see cref="PairingRecord"/>, to learn how people decide.
/// The shared /demo preparation is left out: anybody clicks through it.
/// </summary>
public sealed class PairingRecorder(IPairingRecordRepository records, IClock clock)
{
    /// <summary>
    /// The pairing a captain entered. Nothing happens while it is unfinished, and nothing for a result taken over
    /// from an online pairing (recorded there).
    /// </summary>
    public Task LiveAsync(MatrixView matrix, PairingSession session, UserId? user, CancellationToken ct = default)
    {
        if (session.State.Step != PairingStep.Done || session.FromOnline || matrix.Tournament.IsShowcase)
            return Task.CompletedTask;
        return records.SaveAsync(new PairingRecord(session.RunId, PairingKind.Live, matrix.Tournament.Id,
            Side(matrix.Own, matrix) with { HintsShown = session.HintsShown, User = user },
            new RecordedSide(matrix.Opponent.Name, Players(matrix.Opponent), [], []),
            session.Moves.ToList(), clock.Now), ct);
    }

    /// <summary>A team with its matrix against the other side of <paramref name="matrix"/>.</summary>
    internal static RecordedSide Side(Participant team, MatrixView matrix)
    {
        var scale = matrix.Preparation.RatingScale;
        return new RecordedSide(team.Name, Players(team), scale.Levels.ToList(), Ratings(matrix.Matrix, scale),
            Preparation: matrix.Preparation.Id);
    }

    internal static IReadOnlyList<RecordedRating> Ratings(Matrix matrix, RatingScale scale) =>
        matrix.Cells.Select(c => new RecordedRating(c.Key.OwnPlayerId, c.Key.OpponentPlayerId, c.Value,
            scale.Find(c.Value)?.Score ?? 0)).ToList();

    internal static IReadOnlyList<RecordedPlayer> Players(Participant team) =>
        team.Roster.Select(p => new RecordedPlayer(p.Id, p.Name, p.ArmyId)).ToList();

    /// <summary>
    /// A finished practice pairing. The same game with the same picks gets the same id, so asking for its result
    /// again does not count it twice.
    /// </summary>
    /// <param name="ours">Our matrix as level indices into <paramref name="scale"/>.</param>
    /// <param name="theirs">The computer's view of the same games, as level indices from our side.</param>
    internal Task PracticeAsync(PairingKind kind, int seed, MatrixView? matrix, Participant own, Participant opponent,
        RatingScale scale, int[,] ours, int[,] theirs, IReadOnlyList<PairingMove> moves, bool hints, UserId? user,
        CancellationToken ct)
    {
        var levels = scale.Levels.ToList();
        var ownRatings = new List<RecordedRating>();
        var theirRatings = new List<RecordedRating>();
        for (var i = 0; i < own.Roster.Count; i++)
        for (var j = 0; j < opponent.Roster.Count; j++)
        {
            var mine = levels[ours[i, j]];
            ownRatings.Add(new RecordedRating(own.Roster[i].Id, opponent.Roster[j].Id, mine.Key, mine.Score));
            // turned around: what is good for us is bad for him
            var score = -levels[theirs[i, j]].Score;
            var his = levels.MinBy(l => Math.Abs(l.Score - score))!;
            theirRatings.Add(new RecordedRating(opponent.Roster[j].Id, own.Roster[i].Id, his.Key, score));
        }

        var preparation = matrix?.Preparation.Id;
        var identity = $"{kind}|{user}|{preparation}|{seed}|{hints}|{string.Join(";", moves)}|" +
                       string.Join(",", ownRatings.Select(r => r.Score));
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));

        return records.SaveAsync(new PairingRecord(id, kind, matrix?.Tournament.Id,
            new RecordedSide(own.Name, Players(own), levels, ownRatings, hints, user, preparation),
            new RecordedSide(opponent.Name, Players(opponent), levels, theirRatings),
            moves, clock.Now), ct);
    }
}
