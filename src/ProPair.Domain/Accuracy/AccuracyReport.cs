using ProPair.Domain.Ratings;

namespace ProPair.Domain.Accuracy;

/// <summary>One rater of a team with the games their ratings stood for.</summary>
/// <param name="Provisional">Too few games to rank them with the others.</param>
public sealed record RaterAccuracy(string Author, AccuracyStats Stats, bool Provisional);

/// <summary>How often a prediction met a result (the "cloud").</summary>
public sealed record ConfusionCell(RatingLevel Predicted, RatingLevel Actual, int Games);

/// <summary>What a prediction really meant: the games rated with it and the average result.</summary>
public sealed record CalibrationRow(RatingLevel Predicted, int Games, decimal MeanActualScore);

/// <summary>How reliable somebody's rating is over all their games, and how sure we are about it.</summary>
public enum Confidence { Provisional, Growing, Established }

/// <summary>The accuracy over all games of one person, pulled towards the average while there are few games.</summary>
public sealed record GlobalAccuracy(decimal Rating, Confidence Confidence, AccuracyStats Stats)
{
    /// <summary>The average the rating is pulled towards, in the scale of <see cref="AccuracyStats.Accuracy"/>.</summary>
    public const decimal PriorAccuracy = 70;

    /// <summary>The prior counts as this many games.</summary>
    public const int PriorGames = 10;

    public const int GrowingFrom = 10;
    public const int EstablishedFrom = 30;

    public static GlobalAccuracy Of(IEnumerable<RatedGame> games)
    {
        var all = games.ToList();
        var stats = AccuracyStats.Of(all);
        var rating = (100 * all.Sum(g => g.Accuracy) + PriorGames * PriorAccuracy) / (all.Count + PriorGames);
        var confidence = all.Count >= EstablishedFrom ? Confidence.Established
            : all.Count >= GrowingFrom ? Confidence.Growing : Confidence.Provisional;
        return new GlobalAccuracy(rating, confidence, stats);
    }
}

/// <summary>The views on the games of one team in one tournament.</summary>
public static class AccuracyReport
{
    /// <summary>Raters with fewer games than this are listed below the others.</summary>
    public const int MinGamesToRank = 5;

    /// <summary>Best first; provisional raters last, however good their few games were.</summary>
    public static IReadOnlyList<RaterAccuracy> Ranking(IEnumerable<RatedGame> games) =>
        games.GroupBy(g => g.Author)
            .Select(group =>
            {
                var stats = AccuracyStats.Of(group);
                return new RaterAccuracy(group.Key, stats, stats.Games < MinGamesToRank);
            })
            .OrderBy(r => r.Provisional)
            .ThenByDescending(r => r.Stats.Accuracy)
            .ThenByDescending(r => r.Stats.Games)
            .ThenBy(r => r.Author, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Every pair of prediction and result that happened, in scale order (best first).</summary>
    public static IReadOnlyList<ConfusionCell> Cloud(IEnumerable<RatedGame> games) =>
        games.GroupBy(g => (g.Predicted, g.Actual))
            .Select(g => new ConfusionCell(g.Key.Predicted, g.Key.Actual, g.Count()))
            .OrderByDescending(c => c.Predicted.Score).ThenByDescending(c => c.Actual.Score)
            .ToList();

    /// <summary>For every level that was predicted: how often, and what the games gave on average.</summary>
    public static IReadOnlyList<CalibrationRow> Calibration(IEnumerable<RatedGame> games) =>
        games.GroupBy(g => g.Predicted)
            .Select(g => new CalibrationRow(g.Key, g.Count(), g.Average(x => x.Actual.Score)))
            .OrderByDescending(r => r.Predicted.Score)
            .ToList();
}
