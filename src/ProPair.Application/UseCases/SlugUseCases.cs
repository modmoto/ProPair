using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.UseCases;

/// <summary>Keeps tournament slugs unique – across all tournaments, including the earlier slugs still in use.</summary>
internal sealed class TournamentSlugs(ITournamentRepository tournaments)
{
    public async Task AssignAsync(Tournament tournament, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var slug = Slug.Numbered(tournament.WantedSlug, attempt); // collision: "-2", "-3", …
            var holder = await tournaments.FindBySlugAsync(slug, ct);
            if (holder is not null && holder.Id != tournament.Id) continue;
            tournament.AssignSlug(slug);
            return;
        }
    }
}

/// <summary>Gives tournaments stored before speaking URLs their slugs. Runs at startup; nothing to do afterwards.</summary>
public sealed class AssignMissingSlugs(ITournamentRepository tournaments)
{
    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        var slugs = new TournamentSlugs(tournaments);
        var assigned = 0;
        foreach (var tournament in (await tournaments.ListAsync(ct)).Where(t => t.Slug.Length == 0))
        {
            await slugs.AssignAsync(tournament, ct);
            try
            {
                await tournaments.SaveAsync(tournament, ct); // also stores the team slugs
                assigned++;
            }
            catch (ConcurrencyException) { /* the other process was faster, or the next start picks it up */ }
        }
        return assigned;
    }
}
