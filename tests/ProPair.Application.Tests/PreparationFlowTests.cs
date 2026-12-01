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
    public async Task A_guest_rates_and_what_changed_is_seen_by_all()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-etc-2026"))!;
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var prep = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var cell = new CellKey(own.Roster[0].Id, opp.Roster[0].Id);
        var setRating = new SetRating(GetMatrix, _store, new FixedClock());

        await setRating.ExecuteAsync(prep.Guest, opp.Slug, cell, "plus", "Eve");

        var view = await GetMatrix.ExecuteAsync(prep.Edit, opp.Slug);
        Assert.Equal("plus", view.Matrix.RatingAt(cell));
        Assert.Equal("Eve", Assert.Single(view.Matrix.History).Author);

        var overview = await new GetPreparation(_store, _store, _store, new FixedClock()).ExecuteAsync(prep.Edit);
        Assert.Equal(25, overview.Opponents.Count);
        Assert.Equal(1, overview.Opponents.Single(o => o.Participant.Id == opp.Id).Team.Rated);
    }

    [Fact]
    public async Task Every_team_mate_may_start_a_copy_of_their_own()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-dtm-2026"))!;
        var get = new GetPreparation(_store, _store, _store, new FixedClock());

        var first = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var second = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);

        Assert.Equal(first.Preparation.Id, (await get.ExecuteAsync(first.Guest)).Preparation.Id);
        Assert.Equal(second.Preparation.Id, (await get.ExecuteAsync(second.Guest)).Preparation.Id);
    }

    [Fact]
    public async Task A_preparation_opens_only_with_its_link_or_to_a_member()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-dtm-2026"))!;
        var mine = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var theirs = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[1].Id);
        var get = new GetPreparation(_store, _store, _store, new FixedClock());

        Assert.Equal(AccessLevel.Admin, (await get.ExecuteAsync(mine.Edit with { Key = null })).Access);
        Assert.Equal(AccessLevel.Guest, (await get.ExecuteAsync(mine.Guest)).Access);
        // upper case in a typed address still finds the page
        Assert.Equal(AccessLevel.Guest, (await get.ExecuteAsync(mine.Guest with
            { Tournament = mine.Guest.Tournament.ToUpperInvariant() })).Access);

        foreach (var at in new[]
                 {
                     mine.Guest with { Key = null },
                     mine.Guest with { Key = "wrong" },
                     mine.Guest with { Key = theirs.Guest.Key }, // another team's token
                     mine.Guest with { Team = "nobody" },
                     mine.Guest with { Tournament = "nothing" },
                     new PreparationRef(tournament.Slug, tournament.Participants[2].Slug, mine.Guest.Key), // not started
                 })
            await Assert.ThrowsAsync<ForbiddenException>(() => get.ExecuteAsync(at));
    }

    [Fact]
    public async Task Unknown_preparation_gives_no_access() =>
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new GetPreparation(_store, _store, _store, new FixedClock()).ExecuteAsync(new PreparationRef("nope", "nope", "nope")));
}
