using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>Menu of the document: every opponent with their armies, a tap jumps to the team.</summary>
internal static class ContentsPage
{
    public static void Add(IDocumentContainer document, Book book) => document.Page(page =>
    {
        page.Frame(book, header => header.Section(Book.Contents).Text("Contents").FontSize(22).Bold());

        page.Content().Column(c =>
        {
            c.Item().PaddingBottom(12).Row(row =>
            {
                row.Spacing(4);
                foreach (var level in book.Scale.Levels)
                    row.ConstantItem(30).Height(18).Background(Color.FromHex(level.Color)).CornerRadius(3)
                        .AlignCenter().AlignMiddle().Text(level.Label).Bold().FontSize(9);
            });

            foreach (var opponent in book.Report.Opponents)
            {
                var team = opponent.Team;
                var section = Book.OpponentSection(team);
                c.Item().ShowEntire().SectionLink(section).BorderTop(.7f).BorderColor(Theme.Line).PaddingVertical(5)
                    .Row(row =>
                    {
                        row.RelativeItem().Column(info =>
                        {
                            info.Item().Text(team.Name).FontSize(13).SemiBold();
                            info.Item().PaddingTop(3).Inlined(armies =>
                            {
                                armies.Spacing(3);
                                foreach (var player in team.Roster) armies.Item().ArmyChip(player, 8);
                            });
                        });
                        row.ConstantItem(90).AlignMiddle().AlignRight()
                            .Text($"{book.RatedCells(opponent)} / {book.Own.Roster.Count * team.Roster.Count} rated")
                            .FontSize(9).FontColor(Theme.Muted);
                        row.ConstantItem(40).AlignMiddle().AlignRight()
                            .Text(t => t.BeginPageNumberOfSection(section));
                    });
            }
        });
    });
}
