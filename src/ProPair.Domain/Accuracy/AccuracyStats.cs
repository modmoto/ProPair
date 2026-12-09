namespace ProPair.Domain.Accuracy;

/// <summary>How well a set of games was predicted.</summary>
/// <param name="Accuracy">0–100: 100 minus the average distance between prediction and result, in percent of the scale.</param>
/// <param name="Exact">Percent of games predicted exactly.</param>
/// <param name="WithinOne">Percent of games off by at most one level.</param>
/// <param name="Bias">Average of predicted minus actual in steps of the default five levels (+2 … −2 → ±4):
/// positive = optimist, negative = pessimist.</param>
/// <param name="Baseline">The accuracy somebody would have had who said the neutral level everywhere.</param>
public sealed record AccuracyStats(int Games, decimal Accuracy, decimal Exact, decimal WithinOne, decimal Bias,
    decimal Baseline)
{
    /// <summary>Steps of the default scale: a bias of 1 means "one level too optimistic".</summary>
    private const int DefaultSteps = 4;

    public static readonly AccuracyStats None = new(0, 0, 0, 0, 0, 0);

    public static AccuracyStats Of(IEnumerable<RatedGame> games)
    {
        var all = games.ToList();
        if (all.Count == 0) return None;
        var n = all.Count;
        return new AccuracyStats(n,
            100 * all.Average(g => g.Accuracy),
            100m * all.Count(g => g.Exact) / n,
            100m * all.Count(g => g.WithinOne) / n,
            DefaultSteps * all.Average(g => g.Error),
            100 * all.Average(g => g.BaselineAccuracy));
    }

    /// <summary>"Optimist", "Pessimist" or "Balanced": a bias of up to 0.15 steps counts as balanced.</summary>
    public Tendency Tendency => Bias >= 0.15m ? Tendency.Optimist : Bias <= -0.15m ? Tendency.Pessimist : Tendency.Balanced;
}

public enum Tendency { Balanced, Optimist, Pessimist }
