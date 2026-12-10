namespace ProPair.Domain.GameSystems;

/// <summary>The Force Disposition a 40k list names (English or French export of the Warhammer app).</summary>
public static class ForceDisposition
{
    private static readonly (string Name, string[] Aliases)[] All =
    [
        ("Take and Hold", ["take and hold", "prendre et tenir"]),
        ("Purge the Foe", ["purge the foe", "éliminez l’adversaire", "éliminez l'adversaire"]),
        ("Reconnaissance", ["reconnaissance"]),
        ("Priority Assets", ["priority assets", "atouts prioritaires"]),
        ("Disruption", ["disruption", "perturbation"]),
    ];

    private const int LinesToCheck = 20;

    /// <summary>
    /// Null if the list names none, or several without saying which one is played. A "disposition" line decides;
    /// otherwise a line holding only the name.
    /// </summary>
    public static string? Of(string listText)
    {
        var lines = listText.Replace("\r", "").Split('\n').Select(l => l.Trim().ToLowerInvariant())
            .Where(l => l.Length > 0).Take(LinesToCheck).ToList();

        var labelled = lines.Where(l => l.Contains("disposition") && l.Contains(':'))
            .OrderByDescending(l => l.Contains("chosen"))
            .Select(l => In(l[(l.IndexOf(':') + 1)..]))
            .FirstOrDefault(found => found.Count == 1);
        if (labelled is not null) return labelled[0];

        var alone = lines.SelectMany(l => All.Where(d => d.Aliases.Contains(l.Trim('+', ' ', '*'))))
            .Select(d => d.Name).Distinct().ToList();
        return alone.Count == 1 ? alone[0] : null;

        static List<string> In(string text) =>
            All.Where(d => d.Aliases.Any(text.Contains)).Select(d => d.Name).ToList();
    }
}
