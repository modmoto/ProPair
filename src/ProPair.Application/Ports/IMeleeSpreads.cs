using ProPair.Domain.Melee;

namespace ProPair.Application.Ports;

public interface IMeleeSpreads
{
    Task<ResultSpread?> GetAsync(string key, CancellationToken ct = default);

    Task SaveAsync(string key, ResultSpread spread, CancellationToken ct = default);
}
