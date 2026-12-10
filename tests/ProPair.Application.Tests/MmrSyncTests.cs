using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Players;
using Xunit;

namespace ProPair.Application.Tests;

public class MmrSyncTests
{
    private sealed class Ranking(params SourceMmr[] accounts) : IMmrSource
    {
        public Task<IReadOnlyList<SourceMmr>> GetAsync(string gameSystemId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SourceMmr>>(gameSystemId == "t9a" ? accounts : []);
    }

    private sealed class Store : IMmrRepository
    {
        public Dictionary<string, int> Saved { get; private set; } = new() { ["OLD"] = 1500 };

        public Task<IReadOnlyDictionary<string, int>> FindAsync(string gameSystemId, IReadOnlyCollection<string> keys, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, int>>(Saved.Where(s => keys.Contains(s.Key)).ToDictionary());

        public Task ReplaceAsync(string gameSystemId, IReadOnlyList<PlayerMmr> all, CancellationToken ct = default)
        {
            Saved = all.ToDictionary(p => p.Key, p => p.Mmr);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Stores_rounded_mmr_and_leaves_out_names_of_several_accounts()
    {
        var store = new Store();

        var count = await new SyncMmr(new Ranking(new(" Adam  Stanski ", 2023.56), new("Twin", 1800), new("twin", 1200)), store)
            .ExecuteAsync();

        Assert.Equal(1, count);
        Assert.Equal(2024, store.Saved[PlayerMmr.KeyOf("adam stanski")]);
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task An_empty_ranking_keeps_the_stored_mmr()
    {
        var store = new Store();

        await Assert.ThrowsAsync<DomainException>(() => new SyncMmr(new Ranking(), store).ExecuteAsync());

        Assert.Equal(1500, store.Saved["OLD"]);
    }
}
