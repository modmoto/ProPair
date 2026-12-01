using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;

namespace ProPair.Application.Tests;

public class NoteFlowTests
{
    private readonly InMemoryStore _store = new();
    private GetMatrix GetMatrix => new(_store, _store, _store, new FixedClock());

    [Fact]
    public async Task Notes_and_history_round_trip_and_read_link_is_blocked()
    {
        var t = (await new ImportTournament(new FakeTournamentSource(), _store, new FixedClock()).ExecuteAsync("demo-trio-2026"))!;
        var own = t.Participants[0];
        var opp = t.Participants[1];
        var prep = await TestPreparation.StartAsync(_store, t, own.Id);
        var edit = prep.Guest; // guests write notes, under the name their device sends
        var cell = new CellKey(own.Roster[0].Id, opp.Roster[0].Id);

        await new SetRating(GetMatrix, _store, new FixedClock()).ExecuteAsync(edit, opp.Slug, cell, "plus", "A");
        await new SetRating(GetMatrix, _store, new FixedClock()).ExecuteAsync(edit, opp.Slug, cell, "zero", "B");
        await new SetCellNote(GetMatrix, _store, new FixedClock()).ExecuteAsync(edit, opp.Slug, cell, "Table with forest!", "A");
        await new SetPlayerNote(_store, _store, new FixedClock()).ExecuteAsync(edit, opp.Roster[1].Id, "Achtung Flieger", "A");

        var view = await GetMatrix.ExecuteAsync(prep.Edit, opp.Slug);
        Assert.Equal("Table with forest!", view.Matrix.NoteAt(cell)!.Text);
        Assert.Equal("Achtung Flieger", view.Preparation.PlayerNotes[opp.Roster[1].Id].Text);

        var history = await new GetCellHistory(GetMatrix).ExecuteAsync(prep.Edit, opp.Slug, cell);
        Assert.Equal(2, history.Count);
        await Assert.ThrowsAsync<DomainException>(() =>
            new SetPlayerNote(_store, _store, new FixedClock()).ExecuteAsync(edit, PlayerId.New(), "x", "A"));
    }
}
