using ProPair.Domain.Common;
using ProPair.Domain.Ratings;

namespace ProPair.Domain.Accuracy;

/// <summary>
/// One played game: what was predicted for it (and by whom) against what happened. All distances are in the scale of
/// the preparation, normalised so that scales of different size can be added up.
/// </summary>
public sealed record RatedGame(
    string Author, RatingLevel Predicted, RatingLevel Actual, decimal ScoreRange, int LevelDistance,
    decimal BaselineAccuracy)
{
    /// <summary>Predicted minus actual as a share of the scale's range, −1…1. Positive: too optimistic.</summary>
    public decimal Error => (Predicted.Score - Actual.Score) / ScoreRange;

    /// <summary>1 when right, 0 when as far off as the scale allows.</summary>
    public decimal Accuracy => 1 - Math.Abs(Error);

    public bool Exact => Predicted.Key == Actual.Key;
    public bool WithinOne => LevelDistance <= 1;

    /// <param name="predictedKey">The rating that stood in the cell when the game was played.</param>
    /// <param name="actualKey">The level the result corresponds to.</param>
    public static RatedGame Create(string author, RatingScale scale, string predictedKey, string actualKey)
    {
        var predicted = scale.Find(predictedKey) ?? throw new DomainException($"'{predictedKey}' is not in the scale.");
        var actual = scale.Find(actualKey) ?? throw new DomainException($"'{actualKey}' is not in the scale.");
        var range = scale.Levels.Max(l => l.Score) - scale.Levels.Min(l => l.Score);
        if (range <= 0) throw new DomainException("A scale needs levels with different scores.");

        var neutral = Neutral(scale);
        return new RatedGame(author, predicted, actual, range,
            Math.Abs(IndexOf(scale, predicted) - IndexOf(scale, actual)),
            1 - Math.Abs(neutral.Score - actual.Score) / range);
    }

    /// <summary>What somebody who has no idea says everywhere: the level closest to a score of 0.</summary>
    public static RatingLevel Neutral(RatingScale scale) => scale.Levels.MinBy(l => Math.Abs(l.Score))!;

    private static int IndexOf(RatingScale scale, RatingLevel level) => scale.Levels.ToList().IndexOf(level);
}
