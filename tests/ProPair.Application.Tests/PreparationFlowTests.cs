using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;

namespace ProPair.Application.Tests;

public class PreparationFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTournamentSource _source = new();

    private GetMatrix GetMatrix => new(_store, _store, _store, new FixedClock());

    [Fact]
    public async Task Fake_source_offers_all_demo_tournaments_and_they_import()
    {
        var sources = await new SearchSourceTournaments(_source, new FixedClock()).ExecuteAsync();
        Assert.Equal(4, sources.Count);

        foreach (var s in sources)
        {
            var t = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync(s.ExternalId))!;
            Assert.Equal(s.Name, t.Name);
            Assert.All(t.Participants.SelectMany(p => p.Roster), p => Assert.NotEqual("unknown", p.ArmyId));
        }
    }

    [Fact]
    public async Task Import_twice_keeps_ids()
    {
        var import = new ImportTournament(_source, _store, new FixedClock());
        var first = (await import.ExecuteAsync("demo-trio-2026"))!;
        var playerId = first.Participants[0].Roster[0].Id;

        var second = (await import.ExecuteAsync("demo-trio-2026"))!;

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(playerId, second.Participants[0].Roster[0].Id);
    }

    [Fact]
    public async Task Captain_rates_a_cell_and_read_link_cannot()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-etc-2026"))!;
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var prep = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var cell = new CellKey(own.Roster[0].Id, opp.Roster[0].Id);
        var setRating = new SetRating(GetMatrix, _store, new FixedClock());

        await setRating.ExecuteAsync(prep.Edit, opp.Slug, cell, "plus", "Simon");

        var view = await GetMatrix.ExecuteAsync(prep.Read, opp.Slug);
        Assert.Equal("plus", view.Matrix.RatingAt(cell));
        Assert.Single(view.Matrix.History);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            setRating.ExecuteAsync(prep.Read, opp.Slug, cell, "minus", "Eve"));

        var overview = await new GetPreparation(_store, _store, _store, new FixedClock()).ExecuteAsync(prep.Edit);
        Assert.Equal(5, overview.Opponents.Count);
        Assert.Equal(1, overview.Opponents.Single(o => o.Participant.Id == opp.Id).Team.Rated);
    }

    [Fact]
    public async Task Only_the_first_of_a_team_starts_its_preparation()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-dtm-2026"))!;
        var start = new StartPreparation(_store, _store, _store, new FixedClock());
        await start.ExecuteAsync(tournament.Id, tournament.Participants[0].Id);

        var again = await Assert.ThrowsAsync<ConflictException>(() =>
            start.ExecuteAsync(tournament.Id, tournament.Participants[0].Id));

        Assert.Equal(StartPreparation.AlreadyPreparing, again.Message);
        await start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id); // other teams are not affected
    }

    [Fact]
    public async Task A_preparation_opens_only_with_one_of_its_tokens()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-dtm-2026"))!;
        var mine = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var theirs = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[1].Id);
        var get = new GetPreparation(_store, _store, _store, new FixedClock());

        Assert.Equal(AccessLevel.Edit, (await get.ExecuteAsync(mine.Edit)).Access);
        Assert.Equal(AccessLevel.Read, (await get.ExecuteAsync(mine.Read)).Access);
        // upper case in a typed address still finds the page
        Assert.Equal(AccessLevel.Edit, (await get.ExecuteAsync(mine.Edit with
            { Tournament = mine.Edit.Tournament.ToUpperInvariant() })).Access);

        foreach (var at in new[]
                 {
                     mine.Edit with { Key = null },
                     mine.Edit with { Key = "wrong" },
                     mine.Edit with { Key = theirs.Edit.Key }, // another team's token
                     mine.Edit with { Team = "nobody" },
                     mine.Edit with { Tournament = "nothing" },
                     new PreparationRef(tournament.Slug, tournament.Participants[2].Slug, mine.Edit.Key), // not started
                 })
            await Assert.ThrowsAsync<ForbiddenException>(() => get.ExecuteAsync(at));
    }

    [Fact]
    public async Task Old_links_lead_to_the_new_address()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-etc-2026"))!;
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var find = new FindLinkTarget(_store, _store);

        var overview = await find.ExecuteAsync(prep.Preparation.ReadToken.Value);
        var matrix = await find.ExecuteAsync(prep.Preparation.EditToken.Value, tournament.Participants[1].Id);

        Assert.Equal(new LinkTarget("etc-2026-demo", "germany", null), overview);
        Assert.Equal("austria", matrix.Opponent);
        await Assert.ThrowsAsync<ForbiddenException>(() => find.ExecuteAsync("unknown"));
    }

    [Fact]
    public async Task Unknown_preparation_gives_no_access() =>
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new GetPreparation(_store, _store, _store, new FixedClock()).ExecuteAsync(new PreparationRef("nope", "nope", "nope")));
}
