namespace ProPair.Domain.Players;

/// <summary>
/// Tournament MMR of one New Recruit account. Tournaments only name their players, so the name is the link.
/// </summary>
public sealed record PlayerMmr(string GameSystemId, string Key, int Mmr)
{
    public static string KeyOf(string name) =>
        string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    /// <summary>A name that several accounts carry says nothing about who plays: it is left out.</summary>
    public static IReadOnlyList<PlayerMmr> Unambiguous(string gameSystemId,
        IEnumerable<(string Name, double Mmr)> accounts) =>
        accounts.GroupBy(a => KeyOf(a.Name))
            .Where(g => g.Key.Length > 0 && g.Count() == 1)
            .Select(g => new PlayerMmr(gameSystemId, g.Key, (int)Math.Round(g.First().Mmr, MidpointRounding.AwayFromZero)))
            .ToList();
}
