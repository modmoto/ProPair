using System.Text;
using Microsoft.Extensions.DependencyInjection;
using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Adapters.Pdf;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

public class PdfExportTests
{
    private readonly InMemoryStore _store = new();

    private static readonly IPreparationPdfRenderer Renderer =
        new ServiceCollection().AddPdfExport().BuildServiceProvider().GetRequiredService<IPreparationPdfRenderer>();

    [Fact]
    public async Task Exports_all_or_selected_opponents_also_with_the_read_link()
    {
        var t = (await new ImportTournament(new FakeTournamentSource(), _store, new FixedClock()).ExecuteAsync("demo-trio-2026"))!;
        var prep = await TestPreparation.StartAsync(_store, t, t.Participants[0].Id);
        var renderer = new RecordingRenderer();
        var export = new ExportPreparationPdf(_store, _store, _store, renderer, new FixedClock());

        var file = await export.ExecuteAsync(prep.Guest, []);
        Assert.Equal(t.Participants.Count - 1, renderer.Report!.Opponents.Count);
        Assert.DoesNotContain(renderer.Report.Opponents, o => o.Team.Id == prep.Preparation.OwnParticipantId);
        Assert.EndsWith(".pdf", file.FileName);

        await export.ExecuteAsync(prep.Edit, [t.Participants[1].Id]);
        Assert.Equal(t.Participants[1].Id, Assert.Single(renderer.Report.Opponents).Team.Id);
        Assert.False(renderer.Report.SummaryOnly);

        await export.ExecuteAsync(prep.Guest, [], summaryOnly: true);
        Assert.True(renderer.Report.SummaryOnly);

        await Assert.ThrowsAsync<DomainException>(() => export.ExecuteAsync(prep.Guest, [prep.Preparation.OwnParticipantId]));
        await Assert.ThrowsAsync<ForbiddenException>(() => export.ExecuteAsync(prep.Guest with { Key = "unknown" }, []));
    }

    [Theory]
    [InlineData(false), InlineData(true)]
    public async Task Renders_a_single_tournament(bool summaryOnly)
    {
        var t = (await new ImportTournament(new FakeTournamentSource(), _store, new FixedClock()).ExecuteAsync("demo-single-2026"))!;
        var prep = await TestPreparation.StartAsync(_store, t, t.Participants[0].Id);
        var export = new ExportPreparationPdf(_store, _store, _store, Renderer, new FixedClock());

        var file = await export.ExecuteAsync(prep.Guest, [], summaryOnly);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(file.Content, 0, 4));
    }

    /// <summary>The layout works with fixed heights: every team size must render, with short and with huge content.</summary>
    [Theory]
    [InlineData(3, 1), InlineData(4, 12), InlineData(5, 30), InlineData(6, 15), InlineData(7, 60), InlineData(8, 0)]
    [InlineData(8, 15), InlineData(8, 150)]
    public void Renders_every_team_size(int teamSize, int listLines)
    {
        var list = string.Join('\n', Enumerable.Range(1, listLines).Select(i =>
            $"{i * 10} - Unit {i}, Great Weapon, Standard Bearer, Musician, Champion with a rather long name"));
        Participant Team(string name) => new(ParticipantId.New(), name, Enumerable.Range(1, teamSize)
            .Select(i => i == teamSize && listLines == 0
                ? Player.Dummy(i)
                : new Player(PlayerId.New(), $"A player with a very long name {i}", "sylvan-elves", list))
            .ToList());

        var own = Team("Own");
        var opponent = Team("An opponent with a very long team name that does not fit into one line of the header");
        var tournament = new Tournament(TournamentId.New(), "x", "Tournament", "t9a", null, null, [own, opponent]);
        var preparation = Preparation.Start(ProPair.Domain.Teams.Team.Create(own.Name), tournament, own.Id, new FixedClock().Now, UserId.New());
        var matrix = Matrix.Create(preparation.Id, opponent.Id, own.Roster.Select(p => p.Id).ToList(),
            opponent.Roster.Select(p => p.Id).ToList());
        var now = DateTimeOffset.UnixEpoch;
        var target = opponent.Roster[0];
        var note = string.Concat(Enumerable.Repeat("Careful with the flyers 🎲 ", 70));
        foreach (var player in own.Roster)
        {
            var cell = new CellKey(player.Id, target.Id);
            matrix.SetRating(cell, "plus", "A", preparation.RatingScale, now);
            matrix.SetNote(cell, note, "A", now);
        }
        preparation.SetPlayerNote(target.Id, note + new string('x', 100), "A", now);
        if (listLines > 0)
            preparation.MarkListLine(target.Id, target.ListText, 0, target.ListText.Split('\n')[0], MarkColor.Red,
                "can take flamethrower", "A", now);

        var pdf = Renderer.Render(new PreparationReport(tournament, preparation, own,
            [new OpponentReport(opponent, matrix), new OpponentReport(Team("Not opened yet"), null)], now));

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));

        var summary = Renderer.Render(new PreparationReport(tournament, preparation, own,
            [new OpponentReport(opponent, matrix)], now, SummaryOnly: true));

        Assert.Equal("%PDF", Encoding.ASCII.GetString(summary, 0, 4));
    }

    private sealed class RecordingRenderer : IPreparationPdfRenderer
    {
        public PreparationReport? Report { get; private set; }

        public byte[] Render(PreparationReport report)
        {
            Report = report;
            return [];
        }
    }
}
