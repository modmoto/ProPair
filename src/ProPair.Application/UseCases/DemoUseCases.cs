using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>The shared preparation of one team of the demo tournament.</summary>
public sealed record DemoPreparation(Tournament Tournament, Participant Own);

/// <summary>
/// The way in behind /demo (ETC 2026, teams) and /demo-single (ESC 2026, singles), each created on the first call.
/// </summary>
public sealed class OpenDemo(ITournamentSource source, ITournamentRepository tournaments, IClock clock)
{
    private sealed record Showcase(string SourceId, string ExternalId, string Name);

    private static readonly Showcase Teams = new(Tournament.DemoPrefix + "etc-2026", Tournament.ShowcaseExternalId,
        "ETC 2026 (Demo)");

    private static readonly Showcase Singles = new(Tournament.DemoPrefix + "esc-2026",
        Tournament.SingleShowcaseExternalId, "ESC 2026 (Demo)");

    private const int MaxAttempts = 3;

    public Task<Tournament> ExecuteAsync(CancellationToken ct = default) => OpenAsync(Teams, ct);

    public Task<Tournament> SinglesAsync(CancellationToken ct = default) => OpenAsync(Singles, ct);

    /// <summary>The demo tournament this participant belongs to.</summary>
    internal async Task<Tournament> OfAsync(ParticipantId participant, CancellationToken ct) =>
        await tournaments.FindByExternalIdAsync(Singles.ExternalId, ct) is { } singles &&
        singles.Participants.Any(p => p.Id == participant)
            ? singles
            : await ExecuteAsync(ct);

    private async Task<Tournament> OpenAsync(Showcase showcase, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            // its own external id, so nothing prepared in another demo tournament gets handed out
            if (await tournaments.FindByExternalIdAsync(showcase.ExternalId, ct) is { } found) return found;
            try { return await CreateAsync(showcase, ct); }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { } // two first visitors at once
        }
    }

    private async Task<Tournament> CreateAsync(Showcase showcase, CancellationToken ct)
    {
        var found = await source.GetAsync(showcase.SourceId, ct: ct) ?? throw new NotFoundException("Demo tournament");
        var data = found with { ExternalId = showcase.ExternalId, Name = showcase.Name };
        var lineups = SourceMapping.Lineups(data) ?? throw new NotFoundException("Demo tournament");
        var start = DateOnly.FromDateTime(clock.Now.UtcDateTime).AddDays(14);
        var tournament = SourceMapping.NewTournament(data, lineups, start, start.AddDays(1), clock.Now);
        await new TournamentSlugs(tournaments).AssignAsync(tournament, ct);
        await tournaments.SaveAsync(tournament, ct);
        return tournament;
    }
}

/// <summary>A visitor picks a team of the demo tournament: everybody who picks it shares one preparation.</summary>
public sealed class OpenDemoTeam(OpenDemo demo, DemoSeed seed)
{
    private const int MaxAttempts = 3;

    public async Task<DemoPreparation> ExecuteAsync(ParticipantId team, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var tournament = await demo.OfAsync(team, ct);
            var own = tournament.GetParticipant(team);
            try
            {
                await seed.EnsureAsync(tournament, own, ct);
                return new DemoPreparation(tournament, own);
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { } // two first visitors at once
        }
    }
}

/// <summary>
/// Throws away everything visitors did in the demo tournament: every opened team gets a fresh preparation. Runs once
/// a week and on demand.
/// </summary>
public sealed class ResetDemo(
    ITournamentRepository tournaments, IPreparationRepository preparations, DeletePreparation delete, DemoSeed seed)
{
    private const int MaxAttempts = 5;

    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        foreach (var externalId in new[] { Tournament.ShowcaseExternalId, Tournament.SingleShowcaseExternalId })
        {
            if (await tournaments.FindByExternalIdAsync(externalId, ct) is not { } tournament) continue;
            foreach (var own in tournament.Participants)
            {
                var copies = await preparations.ListByParticipantAsync(tournament.Id, own.Id, ct);
                if (copies.Count == 0) continue;
                foreach (var copy in copies) await RemoveAsync(copy.Id, ct);
                await seed.EnsureAsync(tournament, own, ct); // at once: open pages and links stay good
            }
        }
    }

    private async Task RemoveAsync(PreparationId id, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await preparations.GetAsync(id, ct) is not { } preparation) return;
            try
            {
                await delete.RemoveAsync(preparation, null, ct);
                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { } // a visitor changed it meanwhile
        }
    }
}

/// <summary>
/// A preparation of the demo tournament as visitors find it: already partly rated and annotated (ratings and notes are
/// invented), so everything can be tried, the PDF export included.
/// </summary>
public sealed class DemoSeed(
    ITeamRepository teams, IPreparationRepository preparations, IMatrixRepository matrices, IClock clock)
{
    internal const string Author = "Demo-User";

    /// <summary>Creates the team's preparation unless it is there, and the matrices that are missing.</summary>
    internal async Task EnsureAsync(Tournament tournament, Participant own, CancellationToken ct)
    {
        var preparation = (await preparations.ListByParticipantAsync(tournament.Id, own.Id, ct)).MinBy(p => p.CreatedAt)
                          ?? await CreateAsync(tournament, own, ct);
        await RateAsync(preparation, tournament, own, ct);
    }

    private async Task<Preparation> CreateAsync(Tournament tournament, Participant own, CancellationToken ct)
    {
        // a team of its own: the real team of that name must not share anything with the demo
        var teamName = $"Demo: {own.Name}";
        var team = await teams.FindByNameAsync(teamName, ct);
        if (team is null)
        {
            team = Team.Create(teamName);
            await teams.SaveAsync(team, ct);
        }

        var preparation = Preparation.StartShowcase(team, tournament, own.Id, clock.Now);
        // something to see in the lists and in the PDF
        var enemy = tournament.Participants.First(p => p.Id != own.Id).Roster[0];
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
            // singles: every fourth opponent is still to rate
            var open = (tournament.IsSingle ? index % 4 > 0 : index > 0) ? [] : opponent.Roster.Skip(opponent.Roster.Count / 2)
                .Select(p => new CellKey(own.Roster[0].Id, p.Id)).ToHashSet();
            DemoRatings.Fill(matrix, own, opponent, preparation.RatingScale, clock.Now, open.Contains);
            if (index == 0)
                matrix.SetNote(new CellKey(own.Roster[tournament.IsSingle ? 0 : 1].Id, opponent.Roster[0].Id),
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
            matrix.SetRating(cell, levels[index].Key, DemoSeed.Author, scale, now);
        }
    }
}
