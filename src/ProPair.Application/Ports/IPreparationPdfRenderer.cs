using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Ports;

/// <summary>Everything the offline document of a preparation shows.</summary>
/// <param name="SummaryOnly">Only the overview of every opponent (matrix and lists): no cover, contents or list pages.</param>
public sealed record PreparationReport(
    Tournament Tournament, Preparation Preparation, Participant Own, IReadOnlyList<OpponentReport> Opponents,
    DateTimeOffset CreatedAt, bool SummaryOnly = false);

/// <param name="Matrix">Null if nobody has opened this opponent yet.</param>
public sealed record OpponentReport(Participant Team, Matrix? Matrix);

public interface IPreparationPdfRenderer
{
    byte[] Render(PreparationReport report);
}
