using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Matrices;

namespace ProPair.Application.Tests;

public class OverviewTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTournamentSource _source = new();

    [Fact]
    public async Task Opponents_i_have_not_finished_come_first()
    {
        var tournament = (await new ImportTournament(_source, _store, new FixedClock()).ExecuteAsync("demo-trio-2026"))!;
        var own = tournament.Participants[0];
        var first = tournament.Participants[1];
        var me = own.Roster[0].Id;
        var prep = await new StartPreparation(_store, _store, _store).ExecuteAsync(tournament.Id, own.Id);
        var setRating = new SetRating(new GetMatrix(_store, _store, _store), _store, new FixedClock());
        foreach (var opp in first.Roster)
            await setRating.ExecuteAsync(prep.EditToken.Value, first.Id, new CellKey(me, opp.Id), "plus", "Me");
        var overview = new GetPreparation(_store, _store, _store);

        var mine = await overview.ExecuteAsync(prep.EditToken.Value, me);
        var team = await overview.ExecuteAsync(prep.EditToken.Value);

        // my row is done: that opponent moves to the end – for the team it is still open and keeps its place
        Assert.Equal(first.Id, mine.Opponents[^1].Participant.Id);
        Assert.Equal(new RatingProgress(first.Roster.Count, first.Roster.Count), mine.Opponents[^1].Mine);
        Assert.Equal(new RatingProgress(0, first.Roster.Count), mine.Opponents[0].Mine);
        Assert.Equal(first.Id, team.Opponents[0].Participant.Id);
        Assert.Null(team.Opponents[0].Mine);
    }

    [Fact]
    public async Task Demo_matrix_is_partly_rated_and_stores_nothing()
    {
        var view = await new GetDemoMatrix(_source, new FixedClock()).ExecuteAsync();

        var progress = RatingProgress.Of(view.Matrix.Cells.Keys,
            [view.Own.Roster[0].Id], view.Opponent.Roster.Select(p => p.Id).ToList());
        Assert.InRange(progress.Rated, 1, progress.Total - 1);
        Assert.Empty(await _store.ListAsync());
        Assert.Empty(await _store.ListAsync(view.Preparation.Id));
    }
}
