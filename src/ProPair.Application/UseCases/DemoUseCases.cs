using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <param name="Key">Token of an edit link into the demo preparation.</param>
public sealed record DemoPreparation(Tournament Tournament, Participant Own, string Key);

/// <summary>
/// The way in behind /demo: ETC 2026 with a preparation that is already partly rated and annotated (ratings and
/// notes are invented), so everything can be tried, the PDF export included. Created on the first call; there is one, shared by all visitors.
/// </summary>
public sealed class OpenDemo(
    ITournamentSource source, ITournamentRepository tournaments, ITeamRepository teams,
    IPreparationRepository preparations, IMatrixRepository matrices, IClock clock)
{
    // its own tournament, so nothing prepared in another demo tournament gets handed out
    private const string ExternalId = Tournament.ShowcaseExternalId;

    private const string SourceId = Tournament.DemoPrefix + "etc-2026";
    private const string Name = "ETC 2026 (Demo)";
    private const string Author = "Demo";
    private const int MaxAttempts = 3;

    public async Task<DemoPreparation> ExecuteAsync(CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await OpenAsync(ct); }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { } // two first visitors at once
        }
    }

    private async Task<DemoPreparation> OpenAsync(CancellationToken ct)
    {
        var tournament = await tournaments.FindByExternalIdAsync(ExternalId, ct) ?? await CreateTournamentAsync(ct);
        var own = tournament.Participants[0];
        var preparation = (await preparations.ListByParticipantAsync(tournament.Id, own.Id, ct)).FirstOrDefault()
                          ?? await CreatePreparationAsync(tournament, own, ct);

        var link = preparation.Links.FirstOrDefault(l => l.Level == AccessLevel.Edit);
        if (link is null) // somebody who joined as a member revoked it
        {
            link = preparation.CreateLink(AccessLevel.Edit, Author, null, clock.Now);
            await preparations.SaveAsync(preparation, ct);
        }

        await RateAsync(preparation, tournament, own, ct);
        return new DemoPreparation(tournament, own, link.Token.Value);
    }

    private async Task<Tournament> CreateTournamentAsync(CancellationToken ct)
    {
        var found = await source.GetAsync(SourceId, ct) ?? throw new NotFoundException("Demo tournament");
        var data = found with { ExternalId = ExternalId, Name = Name };
        var lineups = SourceMapping.Lineups(data) ?? throw new NotFoundException("Demo tournament");
        var start = DateOnly.FromDateTime(clock.Now.UtcDateTime).AddDays(14);
        var tournament = SourceMapping.NewTournament(data, lineups, start, start.AddDays(1), clock.Now);
        await new TournamentSlugs(tournaments).AssignAsync(tournament, ct);
        await tournaments.SaveAsync(tournament, ct);
        return tournament;
    }

    private async Task<Preparation> CreatePreparationAsync(Tournament tournament, Participant own, CancellationToken ct)
    {
        // a team of its own: the real team of that name must not share anything with the demo
        var teamName = $"{Author}: {own.Name}";
        var team = await teams.FindByNameAsync(teamName, ct);
        if (team is null)
        {
            team = Team.Create(teamName);
            await teams.SaveAsync(team, ct);
        }

        var preparation = Preparation.Start(team, tournament, own.Id, clock.Now);
        // something to see in the lists and in the PDF
        var enemy = tournament.Participants[1].Roster[0];
        preparation.SetPlayerNote(enemy.Id, "Demo note: watch the charges on the flanks.", Author, clock.Now);
        var firstLine = enemy.ListText.Split('\n')[0];
        preparation.MarkListLine(enemy.Id, enemy.ListText, 0, firstLine, MarkColor.Red, "Main threat", Author, clock.Now);
        await preparations.SaveAsync(preparation, ct);
        return preparation;
    }

    /// <summary>Creates the matrices that are missing; what visitors changed stays.</summary>
    private async Task RateAsync(Preparation preparation, Tournament tournament, Participant own, CancellationToken ct)
    {
        var existing = (await matrices.ListAsync(preparation.Id, ct)).Select(m => m.OpponentParticipantId).ToHashSet();
        var opponents = tournament.Participants.Where(p => p.Id != own.Id).ToList();
        foreach (var (opponent, index) in opponents.Select((o, i) => (o, i)))
        {
            if (existing.Contains(opponent.Id)) continue;
            var matrix = Matrix.Create(preparation.Id, opponent.Id,
                own.Roster.Select(p => p.Id).ToList(), opponent.Roster.Select(p => p.Id).ToList());
            // against the first opponent the first player's row stays half open: something left to rate
            var open = index > 0 ? [] : opponent.Roster.Skip(opponent.Roster.Count / 2)
                .Select(p => new CellKey(own.Roster[0].Id, p.Id)).ToHashSet();
            DemoRatings.Fill(matrix, own, opponent, preparation.RatingScale, clock.Now, open.Contains);
            if (index == 0)
                matrix.SetNote(new CellKey(own.Roster[1].Id, opponent.Roster[0].Id),
                    "Fine on a table with a lot of terrain.", Author, clock.Now);
            await matrices.SaveAsync(matrix, ct);
        }
    }
}

/// <summary>
/// Dev helper: fills empty cells of a demo tournament matrix with plausible ratings.
/// Only for tournaments from the fake source.
/// </summary>
public sealed class FillDemoRatings(GetMatrix getMatrix, IMatrixRepository matrices, IClock clock)
{
    public async Task ExecuteAsync(PreparationRef at, string opponent, CancellationToken ct = default)
    {
        var view = await getMatrix.ExecuteAsync(at, opponent, ct);
        if (view.Access != AccessLevel.Edit) throw ForbiddenException.ReadOnly();
        if (!view.Tournament.IsDemo) throw new ForbiddenException("Only for demo tournaments.");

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
