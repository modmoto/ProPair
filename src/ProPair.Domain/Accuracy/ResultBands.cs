using ProPair.Domain.Common;
using ProPair.Domain.Ratings;

namespace ProPair.Domain.Accuracy;

/// <summary>
/// Turns what happened in a game (own tournament points) into the rating level it would have been predicted as, so a
/// prediction can be compared with the result. Design decision 127.
/// </summary>
public static class ResultBands
{
    /// <summary>Tournament points of a game add up to this.</summary>
    public const int GamePoints = 20;

    private static readonly string[] DefaultKeys = ["plus", "zero-plus", "zero", "zero-minus", "minus"];

    /// <summary>
    /// Default scale: 14 or more points "+", 12–13 "0/+", 9–11 "0", 7–8 "0/-", 6 or fewer "-". Any other scale: the
    /// share of points is cut into equally wide bands, best level first.
    /// </summary>
    /// <param name="ownPoints">Points of our player.</param>
    /// <param name="totalPoints">What both players got together; a different total is scaled to 20.</param>
    public static RatingLevel LevelFor(RatingScale scale, decimal ownPoints, decimal totalPoints = GamePoints)
    {
        if (totalPoints <= 0) throw new DomainException("A game has points to share.");
        if (ownPoints < 0 || ownPoints > totalPoints) throw new DomainException("Points are outside the game's total.");

        var scaled = ownPoints * GamePoints / totalPoints;
        if (scale.Levels.Select(l => l.Key).SequenceEqual(DefaultKeys))
        {
            var key = scaled switch
            {
                >= 14 => "plus",
                >= 12 => "zero-plus",
                >= 9 => "zero",
                >= 7 => "zero-minus",
                _ => "minus",
            };
            return scale.Find(key)!;
        }

        var share = scaled / GamePoints;
        var index = Math.Min(scale.Levels.Count - 1, (int)((1 - share) * scale.Levels.Count));
        return scale.Levels[index];
    }
}
