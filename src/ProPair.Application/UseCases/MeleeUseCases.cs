using ProPair.Application.Ports;
using ProPair.Domain.Melee;

namespace ProPair.Application.UseCases;

public sealed class GetMeleeSpread(IMeleeSpreads spreads)
{
    private const int Rolls = 2000;
    private const int Batch = 100;

    public async Task<ResultSpread> ExecuteAsync(MeleeCombat combat, CancellationToken ct = default)
    {
        combat = MeleeCombat.Of(combat.A, combat.B);
        combat.Check();
        var key = combat.Key();
        if (await spreads.GetAsync(key, ct) is { } stored) return stored;

        var sampler = combat.Spread();
        while (sampler.Samples < Rolls)
        {
            ct.ThrowIfCancellationRequested();
            sampler.Add(Batch);
        }

        var spread = sampler.Result();
        await spreads.SaveAsync(key, spread, ct);
        return spread;
    }
}
