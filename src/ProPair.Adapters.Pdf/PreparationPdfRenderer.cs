using ProPair.Application.Ports;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>
/// A4 document of a preparation: cover, contents, then per opponent an overview (matrix + all lists small)
/// followed by one page per list with the marks and notes. As a summary it is the overviews alone.
/// </summary>
public sealed class PreparationPdfRenderer : IPreparationPdfRenderer
{
    internal static void Configure()
    {
        // Community licence: free for individuals and organisations below USD 1M yearly revenue
        QuestPDF.Settings.License = LicenseType.Community;
        // player names and notes are free text: an emoji must not break the whole export
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
    }

    public byte[] Render(PreparationReport report) => Compose(report).GeneratePdf();

    internal static IDocument Compose(PreparationReport report)
    {
        var book = new Book(report);
        return Document.Create(document =>
            {
                if (!report.SummaryOnly)
                {
                    CoverPage.Add(document, book);
                    ContentsPage.Add(document, book);
                }
                foreach (var opponent in report.Opponents)
                {
                    OverviewPage.Add(document, book, opponent);
                    foreach (var player in opponent.Team.Roster.Where(book.HasListPage))
                        ListPage.Add(document, book, opponent, player);
                }
            })
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{report.Tournament.Name} – {report.Own.Name}",
                Creator = "ProPair",
                Producer = "ProPair",
            });
    }
}
