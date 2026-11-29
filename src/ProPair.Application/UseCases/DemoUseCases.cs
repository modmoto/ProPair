using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>
/// The demo matrix behind /demo: first match of a demo tournament, already partly rated. Built on the fly from the
/// fake source – nothing is stored, the device keeps whatever the visitor changes.
/// </summary>
public sealed class GetDemoMatrix(ITournamentSource source, IClock clock)
{
    private const string DemoTournament = FillDemoRatings.DemoPrefix + "etc-2026";

    public async Task<MatrixView> ExecuteAsync(CancellationToken ct = default)
    {
        var data = await source.GetAsync(DemoTournament, ct) ?? throw new NotFoundException("Demo tournament");
        var lineups = SourceMapping.Lineups(data) ?? throw new NotFoundException("Demo tournament");
        var tournament = SourceMapping.NewTournament(data, lineups, data.StartDate, data.EndDate, clock.Now);
        var own = tournament.Participants[0];
        var opponent = tournament.Participants[1];

        var preparation = Preparation.Start(Team.Create(own.Name), tournament, own.Id);
        var matrix = Matrix.Create(preparation.Id, opponent.Id,
            own.Roster.Select(p => p.Id).ToList(), opponent.Roster.Select(p => p.Id).ToList());

        // the first player's row stays half open, so there is something left to rate
        var open = opponent.Roster.Skip(opponent.Roster.Count / 2)
            .Select(p => new CellKey(own.Roster[0].Id, p.Id)).ToHashSet();
        DemoRatings.Fill(matrix, own, opponent, preparation.RatingScale, clock.Now, open.Contains);

        return new MatrixView(preparation, AccessLevel.Edit, tournament, own, opponent, matrix);
    }
}

/// <summary>
/// Dev helper: fills empty cells of a demo tournament matrix with plausible ratings.
/// Only for tournaments from the fake source.
/// </summary>
public sealed class FillDemoRatings(GetMatrix getMatrix, IMatrixRepository matrices, IClock clock)
{
    public const string DemoPrefix = "demo-";

    public async Task ExecuteAsync(string token, ParticipantId opponentId, CancellationToken ct = default)
    {
        var view = await getMatrix.ExecuteAsync(token, opponentId, ct);
        if (view.Access != AccessLevel.Edit) throw new ForbiddenException("Read-only link.");
        if (!view.Tournament.ExternalId.StartsWith(DemoPrefix)) throw new ForbiddenException("Only for demo tournaments.");

        DemoRatings.Fill(view.Matrix, view.Own, view.Opponent, view.Preparation.RatingScale, clock.Now);
        await matrices.SaveAsync(view.Matrix, ct);
    }
}

/// <summary>Plausible ratings (bell-shaped around "0"), deterministic per cell so a refill gives the same picture.</summary>
internal static class DemoRatings
{
    public static void Fill(Matrix matrix, Participant own, Participant opponent, RatingScale scale, DateTimeOffset now,
        Func<CellKey, bool>? leaveOpen = null)
    {
        var levels = scale.Levels;
        var mid = (levels.Count - 1) / 2.0;
        var weights = levels.Select((_, i) => levels.Count / 2 + 1 - Math.Abs(i - mid)).ToArray();

        foreach (var us in own.Roster)
        foreach (var them in opponent.Roster)
        {
            var cell = new CellKey(us.Id, them.Id);
            if (matrix.RatingAt(cell) is not null || leaveOpen?.Invoke(cell) == true) continue;
            var rnd = new Random(us.Id.Value.GetHashCode() * 31 + them.Id.Value.GetHashCode());
            var roll = rnd.NextDouble() * weights.Sum();
            var index = 0;
            while (roll > weights[index]) roll -= weights[index++];
            matrix.SetRating(cell, levels[index].Key, "Demo", scale, now);
        }
    }
}
