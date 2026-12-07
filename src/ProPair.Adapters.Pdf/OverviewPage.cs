using ProPair.Application.Ports;
using ProPair.Domain.Tournaments;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>
/// Matrix against one team with all their lists small underneath, on one page.
/// If the lists would become unreadable, they get a page of their own after the matrix.
/// </summary>
internal static class OverviewPage
{
    private const float MatrixHeaderHeight = 30;
    private const float MatrixRowHeight = 18;
    private const float MatrixRowHeightAlone = 34;
    private const float LegendHeight = 16;
    private const float Gap = 6;
    private const float TilePadding = 4;
    private const float TileHeaderHeight = 15;
    private const float MarkInset = 4;       // left bar + padding of a line
    private const float MaxPreviewFont = 10;
    private const float MinSharedFont = 4.75f; // below this the lists move to their own page
    private const float MinOwnPageFont = 4;
    private const float Slack = 4;           // keeps rounding from pushing content onto a new page

    public static void Add(IDocumentContainer document, Book book, OpponentReport opponent)
    {
        var players = opponent.Team.Roster;
        var columns = players.Count switch { <= 2 => players.Count, 4 => 2, <= 6 => 3, _ => 4 };
        var rows = (players.Count + columns - 1) / columns;
        var tileWidth = (Theme.ContentWidth - (columns - 1) * Gap) / columns;

        var matrixHeight = MatrixHeaderHeight + book.Own.Roster.Count * MatrixRowHeight + LegendHeight;
        var sharedTile = TileHeight(Theme.ContentHeight - matrixHeight - Gap, rows);
        var sharedFont = FontFor(book, players, tileWidth, sharedTile, MinSharedFont);

        if (sharedFont is { } font)
        {
            Page(document, book, opponent, content => content.Column(c =>
            {
                c.Item().Element(x => Matrix(x, book, opponent, MatrixRowHeight));
                c.Item().PaddingTop(Gap).Element(x => Tiles(x, book, players, columns, sharedTile, font));
            }), isFirst: true);
            return;
        }

        var fullTile = TileHeight(Theme.ContentHeight, rows);
        var ownPageFont = FontFor(book, players, tileWidth, fullTile, MinOwnPageFont) ?? MinOwnPageFont;
        Page(document, book, opponent,
            content => Matrix(content, book, opponent, MatrixRowHeightAlone), isFirst: true);
        Page(document, book, opponent,
            content => Tiles(content, book, players, columns, fullTile, ownPageFont), isFirst: false);
    }

    private static void Page(IDocumentContainer document, Book book, OpponentReport opponent, Action<IContainer> content,
        bool isFirst) => document.Page(page =>
    {
        page.Frame(book, header =>
        {
            if (isFirst) header = header.Section(Book.OpponentSection(opponent.Team));
            header.Row(row =>
            {
                row.RelativeItem().Text(t =>
                {
                    t.ClampLines(1);
                    t.Span("vs ").FontSize(18).FontColor(Theme.Muted);
                    t.Span(opponent.Team.Name).FontSize(18).Bold();
                });
                row.ConstantItem(70).AlignRight().PaddingTop(6).SectionLink(Book.Contents)
                    .Text("Contents").FontSize(9).FontColor(Theme.Accent);
            });
        });
        content(page.Content());
    });

    private static void Matrix(IContainer container, Book book, OpponentReport opponent, float rowHeight) =>
        container.Column(column =>
        {
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(108);
                    foreach (var _ in opponent.Team.Roster) c.RelativeColumn();
                });

                table.Cell().Height(MatrixHeaderHeight);
                foreach (var player in opponent.Team.Roster)
                {
                    var cell = table.Cell().Height(MatrixHeaderHeight).PaddingHorizontal(1);
                    if (book.HasListPage(player)) cell = cell.SectionLink(Book.ListSection(player));
                    cell.AlignBottom().PaddingBottom(2).Column(c =>
                    {
                        c.Item().AlignCenter().ArmyChip(player, 8);
                        c.Item().PaddingTop(1).AlignCenter().Text(player.Name).FontSize(6.5f).FontColor(Theme.Muted).ClampLines(1);
                    });
                }

                foreach (var own in book.Own.Roster)
                {
                    table.Cell().Height(rowHeight).Row(row =>
                    {
                        row.ConstantItem(40).AlignLeft().ArmyChip(own);
                        row.RelativeItem().AlignMiddle().PaddingRight(3).Text(own.Name).FontSize(8).ClampLines(1);
                    });
                    foreach (var player in opponent.Team.Roster)
                    {
                        var level = Book.Rating(opponent.Matrix, own, player, book.Scale);
                        var hasNote = Book.CellNote(opponent.Matrix, own, player) is not null;
                        table.Cell().Height(rowHeight).Padding(1)
                            .Background(level is null ? Theme.White : Color.FromHex(level.Color))
                            .Border(.6f).BorderColor(level is null ? Theme.Line : Color.FromHex(level.Color))
                            .Layers(layers =>
                            {
                                layers.PrimaryLayer().AlignCenter().AlignMiddle()
                                    .Text(level?.Label ?? "").FontSize(10).Bold();
                                if (hasNote)
                                    layers.Layer().AlignRight().AlignTop().Padding(2).Width(4).Height(4)
                                        .Background(Theme.Ink).CornerRadius(2);
                            });
                    }
                }
            });

            column.Item().Height(LegendHeight).AlignBottom()
                .Text((book.IsSingle ? "Row: you · column: opponent" : "Rows: our team · columns: opponents") +
                      " · dot: note on the matchup" +
                      (book.Report.SummaryOnly ? "" : " (see the opponent's list page)"))
                .FontSize(7).FontColor(Theme.Muted);
        });

    private static float TileHeight(float available, int rows) => (available - Slack - (rows - 1) * Gap) / rows;

    /// <summary>Largest font at which every list fits into its tile, or null if that is below the minimum.</summary>
    private static float? FontFor(Book book, IReadOnlyList<Player> players, float tileWidth, float tileHeight, float min)
    {
        var width = tileWidth - 2 * TilePadding - MarkInset;
        var height = tileHeight - 2 * TilePadding - TileHeaderHeight;
        for (var font = MaxPreviewFont; font >= min; font -= .25f)
        {
            var size = font;
            if (players.All(p => TextFit.Height(PreviewLines(book, p).Select(l => l.Text), size, width, 1) <= height))
                return font;
        }
        return null;
    }

    private static IEnumerable<(string Text, Domain.Preparations.ListMark? Mark)> PreviewLines(Book book, Player player) =>
        book.Lines(player).Where(l => l.Text.Length > 0);

    private static void Tiles(IContainer container, Book book, IReadOnlyList<Player> players, int columns,
        float tileHeight, float fontSize) => container.Column(column =>
    {
        column.Spacing(Gap);
        foreach (var chunk in players.Chunk(columns))
        {
            column.Item().Height(tileHeight).Row(row =>
            {
                row.Spacing(Gap);
                foreach (var player in chunk) Tile(row.RelativeItem(), book, player, fontSize);
                for (var i = chunk.Length; i < columns; i++) row.RelativeItem();
            });
        }
    });

    private static void Tile(IContainer container, Book book, Player player, float fontSize)
    {
        if (book.HasListPage(player)) container = container.SectionLink(Book.ListSection(player));
        container.Border(.7f).BorderColor(Theme.Line).CornerRadius(5).Padding(TilePadding).Column(column =>
        {
            column.Item().Height(TileHeaderHeight).Row(row =>
            {
                row.AutoItem().AlignTop().Height(11).ArmyChip(player);
                row.RelativeItem().PaddingLeft(3).Text(player.Name).FontSize(8).Bold().ClampLines(1);
            });
            column.Item().ScaleToFit().Column(list =>
            {
                var lines = PreviewLines(book, player).ToList();
                if (lines.Count == 0)
                    list.Item().Text("No list").FontSize(fontSize).FontColor(Theme.Muted);
                foreach (var (text, mark) in lines)
                {
                    var item = list.Item().PaddingBottom(1);
                    if (mark is not null)
                    {
                        var (line, background) = Theme.Mark(mark.Color);
                        item = item.Background(background).BorderLeft(2).BorderColor(line);
                    }
                    item.PaddingLeft(MarkInset).Text(text).FontSize(fontSize).LineHeight(1.1f);
                }
            });
        });
    }
}
