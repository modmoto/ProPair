using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Tournaments;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>One opponent list in normal font size: our ratings, the list with its marks, all notes.</summary>
internal static class ListPage
{
    private const float FontSize = 10.5f;
    private const int RatingColumns = 4;

    /// <summary>Up to this factor too long, a page is scaled down; beyond that it continues on the next page.</summary>
    private const float MaxShrink = 1.35f;

    public static void Add(IDocumentContainer document, Book book, OpponentReport opponent, Player player) =>
        document.Page(page =>
        {
            var lines = book.Lines(player);
            var note = book.PlayerNote(player);
            var matchups = book.Own.Roster
                .Select(own => (Own: own, Note: Book.CellNote(opponent.Matrix, own, player)))
                .Where(m => m.Note is not null)
                .Select(m => (m.Own, Note: m.Note!))
                .ToList();

            page.Frame(book, header => Header(header, opponent, player));

            var content = page.Content();
            if (EstimatedHeight(book, lines, note, matchups) <= Theme.ContentHeight * MaxShrink)
                content = content.ScaleToFit();

            content.Column(column =>
            {
                column.Item().Element(x => Ratings(x, book, opponent, player));

                column.Item().Element(x => Heading(x, "List"));
                if (lines.Count == 0)
                    column.Item().Text(player.IsDummy
                        ? "Placeholder: player or list is missing in New Recruit."
                        : "No list.").FontColor(Theme.Muted);
                foreach (var (text, mark) in lines)
                {
                    if (text.Length == 0)
                    {
                        column.Item().Height(6);
                        continue;
                    }
                    var item = column.Item().PaddingBottom(1);
                    var bar = Theme.White;
                    if (mark is not null)
                    {
                        var (line, background) = Theme.Mark(mark.Color);
                        bar = line;
                        item = item.Background(background);
                    }
                    item.BorderLeft(3).BorderColor(bar).PaddingLeft(6).PaddingVertical(2).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(FontSize));
                        t.Span(text);
                        if (!string.IsNullOrEmpty(mark?.Note)) t.Span($"  – {mark.Note}").Italic();
                    });
                }

                if (note is null && matchups.Count == 0) return;
                column.Item().Element(x => Heading(x, "Notes"));
                if (note is not null)
                    column.Item().PaddingBottom(4).Background(Theme.NoteYellow).CornerRadius(4).Padding(7)
                        .Text(note.Text).FontSize(FontSize);
                foreach (var (own, matchup) in matchups)
                    column.Item().PaddingBottom(4).Background(Theme.NoteBlue).CornerRadius(4).Padding(7).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(FontSize));
                        t.Span($"vs {own.Name}: ").SemiBold().FontColor(Theme.Muted);
                        t.Span(matchup.Text);
                    });
            });
        });

    private static void Header(IContainer header, OpponentReport opponent, Player player) =>
        header.Section(Book.ListSection(player)).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Row(title =>
                {
                    title.AutoItem().AlignTop().PaddingTop(3).Height(16).ArmyChip(player, 10);
                    title.RelativeItem().PaddingLeft(6).Text(player.Name).FontSize(18).Bold().ClampLines(1);
                });
                c.Item().Text($"{Book.Army(player).Name} · {opponent.Team.Name}").FontSize(9).FontColor(Theme.Muted)
                    .ClampLines(1);
            });
            row.ConstantItem(70).AlignRight().PaddingTop(6).SectionLink(Book.OpponentSection(opponent.Team))
                .Text("Overview").FontSize(9).FontColor(Theme.Accent);
        });

    /// <summary>How each of our players rates the matchup against this list.</summary>
    private static void Ratings(IContainer container, Book book, OpponentReport opponent, Player player) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                for (var i = 0; i < RatingColumns; i++) c.RelativeColumn();
            });
            foreach (var own in book.Own.Roster)
            {
                var level = Book.Rating(opponent.Matrix, own, player, book.Scale);
                table.Cell().PaddingRight(6).PaddingBottom(4).Row(row =>
                {
                    row.ConstantItem(28).Height(18)
                        .Background(level is null ? Theme.White : Color.FromHex(level.Color))
                        .Border(.6f).BorderColor(level is null ? Theme.Line : Color.FromHex(level.Color)).CornerRadius(3)
                        .AlignCenter().AlignMiddle().Text(level?.Label ?? "").FontSize(10).Bold();
                    row.RelativeItem().PaddingLeft(5).AlignMiddle().Text(t =>
                    {
                        t.ClampLines(1);
                        t.Span(own.Name).FontSize(9);
                        t.Span($"  {Book.Army(own).Short}").FontSize(7).FontColor(Theme.Muted);
                    });
                });
            }
        });

    private static void Heading(IContainer container, string text) =>
        container.PaddingTop(10).PaddingBottom(5).BorderBottom(.7f).BorderColor(Theme.Line).PaddingBottom(2)
            .Text(text.ToUpperInvariant()).FontSize(8).Bold().LetterSpacing(.1f).FontColor(Theme.Muted);

    private static float EstimatedHeight(Book book, IReadOnlyList<(string Text, Domain.Preparations.ListMark? Mark)> lines,
        Note? note, IReadOnlyList<(Player Own, Note Note)> matchups)
    {
        const float headingHeight = 28;
        var width = Theme.ContentWidth - 20;
        var ratings = MathF.Ceiling(book.Own.Roster.Count / (float)RatingColumns) * 22;
        var list = TextFit.Height(
            lines.Select(l => l.Mark?.Note is { } n ? $"{l.Text}  – {n}" : l.Text), FontSize, width, 5);
        var notes = (note is null ? [] : new[] { note.Text })
            .Concat(matchups.Select(m => $"vs {m.Own.Name}: {m.Note.Text}"))
            .ToList();
        var notesHeight = notes.Count == 0 ? 0 : headingHeight + TextFit.Height(notes, FontSize, width) + notes.Count * 18;
        return ratings + headingHeight + list + notesHeight;
    }
}
