using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

public class SlugFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly Source _source = new();

    private Task<Tournament?> ImportAsync(string id, string name, int year = 2027)
    {
        _source.Data = new SourceTournament(id, name, new DateOnly(year, 3, 1), null, true, false, []);
        return new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync(id);
    }

    [Fact]
    public async Task Same_name_gets_a_number_and_a_rename_keeps_the_old_address()
    {
        var first = (await ImportAsync("a", "Swiss Masters"))!;
        var second = (await ImportAsync("b", "Swiss Masters"))!;
        Assert.Equal("swiss-masters-2027", first.Slug);
        Assert.Equal("swiss-masters-2027-2", second.Slug);

        await ImportAsync("b", "Swiss Masters"); // unchanged: keeps its number
        Assert.Empty(second.PreviousSlugs);

        await ImportAsync("a", "Bern Masters");
        Assert.Equal("bern-masters-2027", first.Slug);
        Assert.Same(first, await new GetTournament(_store).ExecuteAsync("swiss-masters-2027"));

        // an address that still redirects is not given to someone else
        var third = (await ImportAsync("c", "Swiss Masters"))!;
        Assert.Equal("swiss-masters-2027-3", third.Slug);
    }

    [Fact]
    public async Task Tournaments_from_before_get_their_slugs_once()
    {
        var old = new Tournament(TournamentId.New(), "old", "Old Cup", "t9a", null, null,
            [new Participant(ParticipantId.New(), "A", [])]);
        await _store.SaveAsync(old);
        var assign = new AssignMissingSlugs(_store);

        Assert.Equal(1, await assign.ExecuteAsync());
        Assert.Equal(0, await assign.ExecuteAsync());
        Assert.Equal("old-cup", old.Slug);
    }

    private sealed class Source : ITournamentSource
    {
        public SourceTournament? Data { get; set; }

        public Task<IReadOnlyList<SourceTournamentSummary>> SearchAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SourceTournamentSummary>>([]);

        public Task<SourceTournament?> GetAsync(string externalId, CancellationToken ct = default) => Task.FromResult(Data);
    }
}
