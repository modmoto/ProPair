using System.Globalization;
using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Tournaments;

namespace ProPair.Adapters.Pdf;

/// <summary>The report plus the lookups all pages share.</summary>
internal sealed class Book(PreparationReport report)
{
    public const string Contents = "contents";

    public PreparationReport Report => report;
    public Participant Own => report.Own;
    public RatingScale Scale => report.Preparation.RatingScale;

    public bool IsSingle => report.Tournament.IsSingle;

    /// <summary>A single player's list page says it all: the overview only exists in a summary.</summary>
    public bool HasOverviewPage(Participant team) => !IsSingle || !team.Roster.Any(HasListPage);

    public static string OpponentSection(Participant team) => $"team-{team.Id.Value:N}";
    public static string ListSection(Player player) => $"list-{player.Id.Value:N}";

    public static Army Army(Player player) => GameSystem.NinthAge.FindArmy(player.ArmyId) ?? GameSystem.UnknownArmy;

    /// <summary>
    /// A missing player has nothing to show unless the team wrote something about them. A summary has no list pages.
    /// </summary>
    public bool HasListPage(Player player) => !report.SummaryOnly &&
        (!player.IsDummy || !string.IsNullOrWhiteSpace(player.ListText) || PlayerNote(player) is not null);

    public Note? PlayerNote(Player player) => report.Preparation.PlayerNotes.GetValueOrDefault(player.Id);

    public static RatingLevel? Rating(Matrix? matrix, Player own, Player opponent, RatingScale scale) =>
        matrix?.RatingAt(new CellKey(own.Id, opponent.Id)) is { } key ? scale.Find(key) : null;

    public static Note? CellNote(Matrix? matrix, Player own, Player opponent) =>
        matrix?.NoteAt(new CellKey(own.Id, opponent.Id));

    /// <summary>The lines of a list with the team's marks.</summary>
    public IReadOnlyList<(string Text, ListMark? Mark)> Lines(Player player)
    {
        if (string.IsNullOrWhiteSpace(player.ListText)) return [];
        var marks = report.Preparation.MarksFor(player.Id, player.ListText).ToDictionary(m => m.LineIndex);
        return player.ListText.Replace("\r", "").Split('\n')
            .Select((line, i) => (line.TrimEnd(), marks.GetValueOrDefault(i)))
            .ToList();
    }

    public ILookup<int, SavedCombat> Combats(Player player) =>
        report.Preparation.CombatsFor(player, Own.Roster).ToLookup(c => c.Anchor.Line);

    public int RatedCells(OpponentReport opponent) =>
        Own.Roster.Sum(own => opponent.Team.Roster.Count(opp => Rating(opponent.Matrix, own, opp, Scale) is not null));

    public static string Date(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    public string? TournamentDates()
    {
        var (start, end) = (report.Tournament.StartDate, report.Tournament.EndDate);
        if (start is not { } from) return null;
        return end is { } to && to != from ? $"{Date(from)} – {Date(to)}" : Date(from);
    }
}
