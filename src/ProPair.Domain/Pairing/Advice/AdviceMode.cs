namespace ProPair.Domain.Pairing.Advice;

/// <summary>How the team wants to be advised.</summary>
public enum AdviceMode
{
    /// <summary>
    /// Like experienced captains pair: what is the worst the opponent can force on us? Fewest bad games first,
    /// no number of plus games makes up for a minus (lexicographic), then the most points. The opponent is assumed
    /// to answer every move as well as he can (maximin, <see cref="PessimisticSolver"/>) – a guarantee, no guessing.
    /// </summary>
    Safe,

    /// <summary>Maximise the expected total; a minus counts exactly as much as a plus (Nash equilibrium).</summary>
    Optimal,

    /// <summary>Minus matchups weigh more than plus ones (loss aversion) – avoid bad games first.</summary>
    AvoidMinus,
}

/// <summary>Builds the advisor for a mode. All modes share the same game tree; they differ in how steps are solved
/// and how ratings are weighted for the decision.</summary>
public static class AdviceModes
{
    /// <summary>
    /// <see cref="AdviceMode.AvoidMinus"/>: every minus point adds this much weight. With the default scale
    /// "0/-" (−1) counts 1.25× and "-" (−2) 1.5× – a full minus then costs as much as "+" and "0/+" together bring.
    /// </summary>
    public const double ExtraWeightPerMinusPoint = 0.25;

    /// <summary>How much a rating with this score counts in <see cref="AdviceMode.AvoidMinus"/> (1 for zero and plus).</summary>
    public static double MinusFactor(double score) => score < 0 ? 1 + ExtraWeightPerMinusPoint * -score : 1;

    public static IPairingAdvisor Create(AdviceMode mode) => mode switch
    {
        // equally safe options: the better average wins
        AdviceMode.Safe => new GameTreeAdvisor(new PessimisticSolver(), Lexicographic, new GameTreeAdvisor(new EquilibriumSolver())),
        AdviceMode.AvoidMinus => new GameTreeAdvisor(new EquilibriumSolver(), s => s * MinusFactor(s)),
        _ => new GameTreeAdvisor(new EquilibriumSolver()),
    };

    /// <summary>Parses "safe" / "optimal" / "avoidminus" (case ignored); null if unknown.</summary>
    public static AdviceMode? Parse(string? mode) =>
        Enum.TryParse<AdviceMode>(mode, ignoreCase: true, out var m) && Enum.IsDefined(m) ? m : null;

    /// <summary>
    /// Weighting for <see cref="AdviceMode.Safe"/>, built from the ratings of the matrix: plus and zero keep their
    /// score; every minus level weighs more than all milder results of a whole pairing together. So one "0/-" less
    /// beats any number of extra plus points, and one "-" less beats any number of extra "0/-".
    /// </summary>
    public static Func<double, double> Lexicographic(IReadOnlyCollection<double> scores)
    {
        var games = (int)Math.Ceiling(Math.Sqrt(Math.Max(scores.Count, 1))); // games per pairing = roster size
        var best = Math.Max(1, scores.DefaultIfEmpty(0).Max());
        var room = games * best;                                             // most points the non-minus games bring
        var weights = new Dictionary<double, double>();
        var milder = 0.0;                                                    // worst total of all milder levels
        foreach (var minus in scores.Where(s => s < 0).Distinct().OrderByDescending(s => s))
        {
            var weight = room + milder + 1;
            weights[minus] = -weight;
            milder += games * weight;
        }
        return s => s >= 0 ? s : weights.TryGetValue(s, out var w) ? w : -(room + milder + 1);
    }
}
