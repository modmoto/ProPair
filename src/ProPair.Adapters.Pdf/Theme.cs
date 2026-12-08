using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

/// <summary>Colours (same as the app) and the page frame shared by all pages after the cover.</summary>
internal static class Theme
{
    public static readonly Color Ink = Color.FromHex("#1d2330");
    public static readonly Color Muted = Color.FromHex("#6b7385");
    public static readonly Color Line = Color.FromHex("#dde1e8");
    public static readonly Color Chip = Color.FromHex("#e8ebf1");
    public static readonly Color Soft = Color.FromHex("#f6f7f9");
    public static readonly Color Accent = Color.FromHex("#2b5fd9");
    public static readonly Color Wound = Color.FromHex("#c62f27");
    public static readonly Color White = Color.FromHex("#ffffff");
    public static readonly Color NoteYellow = Color.FromHex("#fff7d6");
    public static readonly Color NoteBlue = Color.FromHex("#eef3fd");

    // A4 in points
    public const float PageWidth = 595.28f;
    public const float PageHeight = 841.89f;
    public const float Margin = 24;
    public const float HeaderHeight = 40;
    public const float FooterHeight = 18;
    public const float ContentWidth = PageWidth - 2 * Margin;
    public const float ContentHeight = PageHeight - 2 * Margin - HeaderHeight - FooterHeight;

    public static (Color Line, Color Background) Mark(MarkColor color) => color switch
    {
        MarkColor.Red => (Color.FromHex("#d9423a"), Color.FromHex("#fbe3e1")),
        MarkColor.Orange => (Color.FromHex("#f39a3d"), Color.FromHex("#fdecd9")),
        MarkColor.Yellow => (Color.FromHex("#e2c02c"), Color.FromHex("#fcf4cf")),
        MarkColor.Green => (Color.FromHex("#2e9e44"), Color.FromHex("#dcf1e0")),
        MarkColor.Blue => (Color.FromHex("#2b5fd9"), Color.FromHex("#dfe7fb")),
        _ => (Color.FromHex("#e46fc0"), Color.FromHex("#fbe1f3")),
    };

    public static (Color Line, Color Background) Verdict(CombatVerdict verdict) => Mark(verdict switch
    {
        CombatVerdict.Good => MarkColor.Green,
        CombatVerdict.Close => MarkColor.Yellow,
        _ => MarkColor.Red,
    });

    /// <summary>A4 page with a header of fixed height and the footer "tournament · team   page / pages".</summary>
    public static void Frame(this PageDescriptor page, Book book, Action<IContainer> header,
        float headerHeight = HeaderHeight)
    {
        page.Size(PageSizes.A4);
        page.Margin(Margin);
        page.PageColor(White);
        page.DefaultTextStyle(s => s.FontSize(10).FontColor(Ink));
        header(page.Header().Height(headerHeight));
        page.Footer().Height(FooterHeight).AlignBottom().DefaultTextStyle(s => s.FontSize(8).FontColor(Muted)).Row(row =>
        {
            row.RelativeItem().Text($"{book.Report.Tournament.Name} · {book.Own.Name}").ClampLines(1);
            row.ConstantItem(60).AlignRight().Text(t =>
            {
                t.CurrentPageNumber();
                t.Span(" / ");
                t.TotalPages();
            });
        });
    }

    /// <summary>Symbol and short name of the player's army.</summary>
    /// <param name="iconSize">Default: not higher than the line of text next to it.</param>
    public static IContainer ArmyChip(this IContainer container, Player player, float fontSize = 7, float? iconSize = null,
        float verticalPadding = 1)
    {
        var army = Book.Army(player);
        container.AlignMiddle().Background(Chip).CornerRadius(3).PaddingHorizontal(fontSize * .4f).PaddingVertical(verticalPadding)
            .Row(row =>
            {
                if (ArmyIcons.Find(army) is { } icon)
                {
                    var size = iconSize ?? fontSize * 1.2f;
                    row.Spacing(fontSize * .2f);
                    row.ConstantItem(size).AlignMiddle().Height(size).Image(icon);
                }
                row.AutoItem().AlignMiddle().Text(army.Short).FontSize(fontSize).SemiBold().FontColor(Ink);
            });
        return container;
    }
}
