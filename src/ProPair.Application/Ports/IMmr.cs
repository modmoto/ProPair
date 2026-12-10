using ProPair.Domain.Players;

namespace ProPair.Application.Ports;

public sealed record SourceMmr(string Name, double Mmr);

public interface IMmrSource
{
    /// <summary>Every ranked account.</summary>
    Task<IReadOnlyList<SourceMmr>> GetAsync(string gameSystemId, CancellationToken ct = default);
}

public interface IMmrRepository
{
    /// <returns>MMR by <see cref="PlayerMmr.KeyOf"/>, only for the keys that have one.</returns>
    Task<IReadOnlyDictionary<string, int>> FindAsync(string gameSystemId, IReadOnlyCollection<string> keys, CancellationToken ct = default);

    Task ReplaceAsync(string gameSystemId, IReadOnlyList<PlayerMmr> all, CancellationToken ct = default);
}
