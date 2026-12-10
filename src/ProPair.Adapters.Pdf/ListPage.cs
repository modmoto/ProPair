using System.Globalization;
using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>One opponent list in normal font size: our ratings, the list with its marks, all notes.</summary>
internal static class ListPage
{
    private const float FontSize = 10.5f;
    private const float CombatSize = 9;
    private const int RatingColumns = 4;

    // header: name and army line stand within the top and bottom edge of the army chip
    private const float ChipHeight = 44;
    private const float HeaderHeight = ChipHeight + 10;
    private const float ContentHeight = Theme.ContentHeight - (HeaderHeight - Theme.HeaderHeight);
    private const float NameSize = 26;
    private const float ArmyLineSize = 12;
    private const float LinkSize = 9;
    private const float AboveCapitals = .27f; // of the font size: the space of a line above its capitals (Lato)
    private const float AboveTall = .23f;     // above letters taller than capitals, e.g. "l" and "J"
    // the army line's letters stand this far above the chip's bottom (room for "g"); the name keeps the same distance
    private const float TextInset = 2.4f;

    /// <summary>Up to this factor too long, a page is scaled down; beyond that it continues on the next page.</summary>
    private const float MaxShrink = 1.35f;

    public static void Add(IDocumentContainer document, Book book, OpponentReport opponent, Player player) =>
        document.Page(page =>
        {
            var lines = book.Lines(player);
            var note = book.PlayerNote(player);
            var combats = book.Combats(player);
            var matchups = book.Own.Roster
                .Select(own => (Own: own, Note: Book.CellNote(opponent.Matrix, own, player)))
                .Where(m => m.Note is not null)
                .Select(m => (m.Own, Note: m.Note!))
                .ToList();

            page.Frame(book, header => Header(header, book, opponent, player), HeaderHeight);

            var content = page.Content();
            if (EstimatedHeight(book, lines, combats, note, matchups) <= ContentHeight * MaxShrink)
                content = content.ScaleToFit();

            content.Column(column =>
            {
                column.Item().Element(x => Ratings(x, book, opponent, player));

                column.Item().Element(x => Heading(x, "List"));
                if (lines.Count == 0)
                    column.Item().Text(player.IsDummy
                        ? "Placeholder: player or list is missing in New Recruit."
                        : "No list.").FontColor(Theme.Muted);
                foreach (var ((text, mark), index) in lines.Select((l, i) => (l, i)))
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
                    foreach (var combat in combats[index])
                    {
                        var (edge, fill) = Theme.Verdict(combat.Summary.Verdict);
                        column.Item().PaddingBottom(1).PaddingLeft(12).Background(fill).BorderLeft(3).BorderColor(edge)
                            .PaddingLeft(6).PaddingVertical(2).Text(t => Combat(t, combat));
                    }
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

    private static string When(SavedCombat combat)
    {
        var ours = string.Join(", ", combat.Ours.Select(u => u.Character || u.Models < 2 ? u.Name : $"{u.Models}× {u.Name}"));
        return combat.Case switch
        {
            CombatCase.WeCharge => $"If charged by {ours}",
            CombatCase.TheyCharge => $"If it charges {ours}",
            CombatCase.AfterWeCharged => $"Round 2, charged by {ours}",
            _ => $"Round 2 after charging {ours}",
        };
    }

    private static string Outcome(CombatSummary s)
    {
        var by = Number(Math.Abs(s.OurScore - s.TheirScore));
        return s.Outcome switch
        {
            CombatOutcome.Win => $"Opponent loses by {by}",
            CombatOutcome.Loss => $"Opponent wins by {by}",
            _ => "Draw",
        };
    }

    private static string Break(CombatSummary s)
    {
        var rules = s.Rules is { Count: > 0 } names ? $" ({string.Join(", ", names)})" : "";
        if (s.Wiped) return "Wiped out";
        if (s.Outcome == CombatOutcome.Draw || s.Rules?.Contains("Unstable") == true) return "No break test" + rules;
        var total = s.Outcome == CombatOutcome.Win ? $"Opponent breaks {Number(s.BreakChance * 100, "0")}%"
            : s.OurBreakChance is { } ours ? $"We break {Number(ours * 100, "0")}%" : "";
        if (s.Breaks is not { Count: > 1 } units) return total + rules;
        return $"{total} · {string.Join(", ", units.Select(u => $"{u.Name} {Number(u.Chance * 100, "0")}%"))}{rules}";
    }

    private static string Wounds(double? first, double last) =>
        first is { } before ? $"{Number(before)} + {Number(last)}" : Number(last);

    private static string Number(double value, string format = "0.#") => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Short(SavedCombat combat)
    {
        var s = combat.Summary;
        return $"{Outcome(s)} ({Number(s.OurScore)} : {Number(s.TheirScore)})   {When(combat)}\n"
            + $"{Break(s)}   {Wounds(s.FirstWoundsOnThem, s.WoundsOnThem)} vs {Wounds(s.FirstWoundsOnUs, s.WoundsOnUs)}";
    }

    private static void Combat(TextDescriptor t, SavedCombat combat)
    {
        var s = combat.Summary;
        t.DefaultTextStyle(x => x.FontSize(CombatSize));
        t.Span(Outcome(s)).Bold();
        t.Span(" (");
        t.Span(Number(s.OurScore)).FontColor(Theme.Accent);
        t.Span(" : ");
        t.Span(Number(s.TheirScore)).FontColor(Theme.Wound);
        t.Line($")   {When(combat)}");
        t.Span($"{Break(s)}   ");
        Heart(t, Theme.Accent);
        t.Span($" {Wounds(s.FirstWoundsOnThem, s.WoundsOnThem)}").FontColor(Theme.Accent).SemiBold();
        t.Span(" vs ");
        Heart(t, Theme.Wound);
        t.Span($" {Wounds(s.FirstWoundsOnUs, s.WoundsOnUs)}").FontColor(Theme.Wound).SemiBold();
    }

    private static void Heart(TextDescriptor t, Color color) =>
        t.Element().Width(CombatSize).Height(CombatSize).Svg(
            $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='{color.ToString()[..7]}' stroke-width='2.2' stroke-linecap='round' stroke-linejoin='round'>"
            + "<path d='M19.5 12.572l-7.5 7.428l-7.5 -7.428a5 5 0 1 1 7.5 -6.566a5 5 0 1 1 7.5 6.572'/><path d='M12 6l-2 4l4 3l-2 4v3'/></svg>");

    private static void Header(IContainer header, Book book, OpponentReport opponent, Player player)
    {
        var overview = book.HasOverviewPage(opponent.Team);
        if (!overview) header = header.Section(Book.OpponentSection(opponent.Team));
        header.Section(Book.ListSection(player)).Row(row =>
        {
            // large, so the army is seen first
            const float icon = 38;
            row.AutoItem().AlignTop().Height(ChipHeight)
                .ArmyChip(player, 24, icon, verticalPadding: (ChipHeight - icon) / 2);
            row.RelativeItem().PaddingLeft(10).AlignTop().Height(ChipHeight).Layers(layers =>
            {
                // the same distance to the chip's top and bottom; nothing reaches beyond them
                layers.PrimaryLayer().OffsetY(TextInset - AboveTall * NameSize)
                    .Text(player.Name).FontSize(NameSize).Bold().ClampLines(1);
                layers.Layer().AlignBottom()
                    .Text(book.IsSingle ? Book.Army(player).Name : $"{Book.Army(player).Name} · {opponent.Team.Name}").FontSize(ArmyLineSize)
                    .FontColor(Theme.Muted).ClampLines(1);
            });
            row.ConstantItem(70).AlignRight().OffsetY(-AboveCapitals * LinkSize)
                .SectionLink(overview ? Book.OpponentSection(opponent.Team) : Book.Contents)
                .Text(overview ? "Overview" : "Contents").FontSize(LinkSize).FontColor(Theme.Accent);
        });
    }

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
                    row.AutoItem().PaddingLeft(5).AlignMiddle().ArmyChip(own);
                    row.RelativeItem().PaddingLeft(4).AlignMiddle().Text(own.Name).FontSize(9).ClampLines(1);
                });
            }
        });

    private static void Heading(IContainer container, string text) =>
        container.PaddingTop(10).PaddingBottom(5).BorderBottom(.7f).BorderColor(Theme.Line).PaddingBottom(2)
            .Text(text.ToUpperInvariant()).FontSize(8).Bold().LetterSpacing(.1f).FontColor(Theme.Muted);

    private static float EstimatedHeight(Book book, IReadOnlyList<(string Text, ListMark? Mark)> lines,
        ILookup<int, SavedCombat> combats, Note? note, IReadOnlyList<(Player Own, Note Note)> matchups)
    {
        const float headingHeight = 28;
        var width = Theme.ContentWidth - 20;
        var ratings = MathF.Ceiling(book.Own.Roster.Count / (float)RatingColumns) * 22;
        var list = TextFit.Height(
            lines.Select(l => l.Mark?.Note is { } n ? $"{l.Text}  – {n}" : l.Text), FontSize, width, 5);
        var saved = combats.SelectMany(g => g).Select(Short).ToList();
        list += saved.Count == 0 ? 0 : TextFit.Height(saved, CombatSize, width - 12) + saved.Count * 5;
        var notes = (note is null ? [] : new[] { note.Text })
            .Concat(matchups.Select(m => $"vs {m.Own.Name}: {m.Note.Text}"))
            .ToList();
        var notesHeight = notes.Count == 0 ? 0 : headingHeight + TextFit.Height(notes, FontSize, width) + notes.Count * 18;
        return ratings + headingHeight + list + notesHeight;
    }
}
