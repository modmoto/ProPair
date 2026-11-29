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
