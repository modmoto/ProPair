using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

internal static class CoverPage
{
    private static readonly Color Pale = Color.FromHex("#9aa3b5");
    private static readonly Color Highlight = Color.FromHex("#8fb0ff");
    private static readonly Color Rule = Color.FromHex("#343c4f");

    public static void Add(IDocumentContainer document, Book book) => document.Page(page =>
    {
        var report = book.Report;
        var teamSize = report.Tournament.TeamSize?.Value ?? book.Own.Roster.Count;
        var opponents = report.Opponents.Count;

        page.Size(PageSizes.A4);
        page.Margin(48);
        page.PageColor(Theme.Ink);
        page.DefaultTextStyle(s => s.FontSize(11).FontColor(Theme.White));

        page.Header().Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text("ProPair").FontSize(22).Bold();
                c.Item().Text("T9A Pairing").FontSize(10).FontColor(Pale);
            });
            row.AutoItem().Element(x => MiniMatrix(x, book, Math.Clamp(teamSize, 3, 8)));
        });

        page.Content().PaddingVertical(24).AlignMiddle().Column(c =>
        {
            c.Item().Text(book.IsSingle ? "TOURNAMENT BOOK" : "PAIRING BOOK").FontSize(11).Bold().LetterSpacing(.2f).FontColor(Highlight);
            c.Item().PaddingTop(10).Text(report.Tournament.Name).FontSize(report.Tournament.Name.Length > 40 ? 30 : 40)
                .Bold().LineHeight(1.05f);
            c.Item().PaddingTop(18).Text(book.Own.Name).FontSize(22).FontColor(Highlight);
            var facts = new[]
            {
                book.TournamentDates(), book.IsSingle ? "Single" : $"{teamSize} v {teamSize}",
                opponents == 1 ? "1 opponent" : $"{opponents} opponents",
            };
            c.Item().PaddingTop(6).Text(string.Join("  ·  ", facts.OfType<string>())).FontSize(12).FontColor(Pale);
            c.Item().PaddingTop(22).Width(180).Height(6).Row(row =>
            {
                foreach (var level in book.Scale.Levels) row.RelativeItem().Background(Color.FromHex(level.Color));
            });
        });

        page.Footer().Column(c =>
        {
            c.Item().PaddingBottom(8).Text(book.IsSingle ? "MY LIST" : "OUR TEAM").FontSize(9).Bold().LetterSpacing(.15f).FontColor(Pale);
            foreach (var player in book.Own.Roster)
            {
                c.Item().BorderTop(.7f).BorderColor(Rule).PaddingVertical(5).Row(row =>
                {
                    row.ConstantItem(56).AlignLeft().ArmyChip(player, 9);
                    row.RelativeItem().AlignMiddle().Text(player.Name).SemiBold();
                    row.RelativeItem().AlignMiddle().AlignRight().Text(Book.Army(player).Name).FontSize(10).FontColor(Pale);
                });
            }
            c.Item().PaddingTop(16).Text($"As of {Book.Date(DateOnly.FromDateTime(report.CreatedAt.UtcDateTime))}")
                .FontSize(8).FontColor(Pale);
        });
    });

    /// <summary>Decoration: a small matrix in the colours of the rating scale.</summary>
    private static void MiniMatrix(IContainer container, Book book, int size)
    {
        var levels = book.Scale.Levels;
        container.Column(c =>
        {
            c.Spacing(3);
            for (var r = 0; r < size; r++)
            {
                var rowIndex = r;
                c.Item().Row(row =>
                {
                    row.Spacing(3);
                    for (var col = 0; col < size; col++)
                    {
                        var level = levels[(rowIndex * 3 + col * 2 + rowIndex * col) % levels.Count];
                        row.ConstantItem(13).Height(13).Background(Color.FromHex(level.Color)).CornerRadius(3);
                    }
                });
            }
        });
    }
}
