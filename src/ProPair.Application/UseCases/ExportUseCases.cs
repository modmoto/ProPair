using ProPair.Application.Ports;
using ProPair.Domain.Common;

namespace ProPair.Application.UseCases;

public sealed record ExportedFile(string FileName, byte[] Content);

/// <summary>PDF of a preparation for offline use. Works with the edit and the read-only link.</summary>
public sealed class ExportPreparationPdf(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IPreparationPdfRenderer renderer, IClock clock)
{
    /// <param name="selected">Opponents to include; empty = all. Opponents without lists are always left out.</param>
    /// <param name="summaryOnly">Without the list pages: cover, contents and the overview of each opponent.</param>
    public async Task<ExportedFile> ExecuteAsync(PreparationRef at, IReadOnlyCollection<ParticipantId> selected,
        bool summaryOnly = false, CancellationToken ct = default)
    {
        var (preparation, _, tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
        var own = tournament.GetParticipant(preparation.OwnParticipantId);
        var byOpponent = (await matrices.ListFollowingAsync(preparation, own, ct)).ToDictionary(m => m.OpponentParticipantId);

        var opponents = tournament.Participants
            .Where(p => p.Id != own.Id && p.Roster.Count > 0 && (selected.Count == 0 || selected.Contains(p.Id)))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new OpponentReport(p, byOpponent.GetValueOrDefault(p.Id)))
            .ToList();
        if (opponents.Count == 0) throw new DomainException("No opponent with lists to export.");

        var content = renderer.Render(
            new PreparationReport(tournament, preparation, own, opponents, clock.Now, summaryOnly));
        return new ExportedFile(FileName(tournament.Name, own.Name), content);
    }

    private static string FileName(string tournament, string team)
    {
        var name = $"ProPair - {tournament} - {team}";
        var safe = new string(name.Select(c => char.IsControl(c) || "\\/:*?\"<>|".Contains(c) ? ' ' : c).ToArray());
        return $"{safe.Trim()}.pdf";
    }
}
