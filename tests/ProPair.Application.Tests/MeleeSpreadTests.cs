using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Melee;
using ProPair.Domain.Rules;

namespace ProPair.Application.Tests;

public class MeleeSpreadTests
{
    private sealed class Spreads : IMeleeSpreads
    {
        public Dictionary<string, ResultSpread> Stored { get; } = [];
        public int Saved { get; private set; }

        public Task<ResultSpread?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(Stored.GetValueOrDefault(key));

        public Task SaveAsync(string key, ResultSpread spread, CancellationToken ct = default)
        {
            Stored[key] = spread;
            Saved++;
            return Task.CompletedTask;
        }
    }

    private static MeleeSide Side(string name, bool charging) => new(name,
    [
        new SideUnit(new MeleeUnit("Spearmen", false, 5, 1, ModelBase.Parse("25×25"), 1, 4, 4, 0, 8,
            [new MeleeAttackRow("Spearman", 1, 4, 4, 0, 3, [])], [], [], [])),
    ], charging);

    [Fact]
    public async Task ACombatIsCalculatedOnceAndThenRead()
    {
        var spreads = new Spreads();
        var calculate = new GetMeleeSpread(spreads);
        var first = await calculate.ExecuteAsync(new MeleeCombat(Side("Mine", true), Side("Theirs", false)));
        var second = await calculate.ExecuteAsync(new MeleeCombat(Side("Meine", true), Side("Gegner", false)));
        Assert.Same(first, second);
        Assert.Equal(1, spreads.Saved);
    }
}
