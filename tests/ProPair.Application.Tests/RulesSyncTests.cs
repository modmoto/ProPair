using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Rules;

namespace ProPair.Application.Tests;

public class RulesSyncTests
{
    private static ArmyRules Army(string id) => new(id, [new UnitRules("Warriors", [], [])],
        new Dictionary<string, RuleCard>(), new Dictionary<string, string>());

    private sealed class Source : IRulesSource
    {
        public string Revision = "1:a";
        public IReadOnlyList<ArmyRules> Armies = [Army("daemon-legions")];
        public int Downloads;

        public Task<string> GetRevisionAsync(CancellationToken ct = default) => Task.FromResult(Revision);

        public Task<IReadOnlyList<ArmyRules>> GetAsync(string revision, CancellationToken ct = default)
        {
            Downloads++;
            return Task.FromResult(Armies);
        }
    }

    private sealed class Store : IRulesRepository
    {
        private IReadOnlyList<ArmyRules> _armies = [];
        private string? _revision;
        private ForeignNames _names = ForeignNames.None;

        public Task<ForeignNames> GetForeignNamesAsync(CancellationToken ct = default) => Task.FromResult(_names);

        public Task SaveForeignNamesAsync(ForeignNames names, CancellationToken ct = default)
        {
            _names = names;
            return Task.CompletedTask;
        }

        public Task<ArmyRules?> GetAsync(string armyId, CancellationToken ct = default) =>
            Task.FromResult(_armies.FirstOrDefault(a => a.ArmyId == armyId));

        public Task<string?> GetRevisionAsync(CancellationToken ct = default) => Task.FromResult(_revision);

        public Task SaveAsync(IReadOnlyList<ArmyRules> armies, string revision, CancellationToken ct = default)
        {
            (_armies, _revision) = (armies, revision);
            return Task.CompletedTask;
        }
    }

    private sealed class Translation(ForeignNames names) : IForeignNamesSource
    {
        public Task<ForeignNames> GetAsync(CancellationToken ct = default) => Task.FromResult(names);
    }

    [Fact]
    public async Task French_names_are_stored_and_an_empty_delivery_keeps_them()
    {
        var store = new Store();
        await new SyncForeignNames(new Translation(ForeignNames.From([("Spear", "Lance")])), store).ExecuteAsync();

        await Assert.ThrowsAsync<DomainException>(() =>
            new SyncForeignNames(new Translation(ForeignNames.None), store).ExecuteAsync());

        Assert.Equal(["Spear"], (await store.GetForeignNamesAsync()).Find("Lance"));
    }

    [Fact]
    public async Task Rules_are_downloaded_only_when_they_changed()
    {
        var (source, store) = (new Source(), new Store());
        var sync = new SyncRules(source, store);

        Assert.True((await sync.ExecuteAsync()).Updated);
        Assert.False((await sync.ExecuteAsync()).Updated);
        Assert.Equal(1, source.Downloads);

        source.Revision = "1:b";
        Assert.True((await sync.ExecuteAsync()).Updated);
        Assert.Equal("1:b", await store.GetRevisionAsync());
    }

    [Fact]
    public async Task An_empty_delivery_keeps_the_stored_rules()
    {
        var (source, store) = (new Source(), new Store());
        var sync = new SyncRules(source, store);
        await sync.ExecuteAsync();

        (source.Revision, source.Armies) = ("1:broken", []);

        await Assert.ThrowsAsync<DomainException>(() => sync.ExecuteAsync());
        Assert.NotNull(await store.GetAsync("daemon-legions"));
        Assert.Equal("1:a", await store.GetRevisionAsync());
    }

    [Fact]
    public async Task Lists_of_armies_without_rules_come_back_empty_in_order()
    {
        var store = new Store();
        await store.SaveAsync([Army("daemon-legions")], "1:a");

        var lists = await new AnnotateLists(store).ExecuteAsync(
            [new ListRequest("unknown", "100 - Warriors"), new ListRequest("daemon-legions", "100 - Warriors")]);

        Assert.Empty(lists[0].Lines);
        Assert.Single(lists[1].Lines);
    }
}
