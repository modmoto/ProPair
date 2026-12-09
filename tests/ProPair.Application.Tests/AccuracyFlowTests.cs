using System.Text.Json.Nodes;
using ProPair.Adapters.NewRecruit.Acl;
using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Accuracy;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

public class AccuracyFlowTests
{
    private sealed class Results : IGameResultRepository, IGameResultSource
    {
        public TournamentResults? Stored { get; set; }
        public List<GameResult> Reported { get; } = [];
        public int Fetches { get; private set; }

        public Task<TournamentResults?> GetAsync(TournamentId tournamentId, CancellationToken ct = default) =>
            Task.FromResult(Stored?.TournamentId == tournamentId ? Stored : null);

        public Task SaveAsync(TournamentResults results, CancellationToken ct = default)
        {
            Stored = results;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<GameResult>> GetGamesAsync(string externalId, CancellationToken ct = default)
        {
            Fetches++;
            return Task.FromResult<IReadOnlyList<GameResult>>(Reported.ToList());
        }
    }

    private readonly InMemoryStore _store = new();
    private readonly Results _results = new();
    private readonly FixedClock _clock = new();

    private async Task<(Tournament Tournament, Participant Own, Participant Opp, TestPreparation Prep)> StartAsync()
    {
        var tournament = (await new ImportTournament(new FakeTournamentSource(), _store, _clock)
            .ExecuteAsync("demo-etc-2026"))!;
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        return (tournament, own, opp, await TestPreparation.StartAsync(_store, tournament, own.Id));
    }

    private async Task Rate(TestPreparation prep, Participant opp, Player own, Player them, string level, string author,
        DateTimeOffset? at = null)
    {
        var view = await new GetMatrix(_store, _store, _store, _clock).ExecuteAsync(prep.Edit, opp.Slug);
        view.Matrix.SetRating(new CellKey(own.Id, them.Id), level, author, view.Preparation.RatingScale, at ?? _clock.Now);
        await _store.SaveAsync(view.Matrix);
    }

    private GetTeamAccuracy Get => new(_store, _store, _store, _results, _clock);

    [Fact]
    public async Task Without_results_the_report_says_so()
    {
        var (_, _, _, prep) = await StartAsync();
        var report = await Get.ExecuteAsync(prep.Guest, null);
        Assert.False(report.ResultsAvailable);
        Assert.Empty(report.Games);
    }

    [Fact]
    public async Task A_played_game_is_compared_with_the_rating_in_its_cell_and_credited_to_its_author()
    {
        var (tournament, own, opp, prep) = await StartAsync();
        await Rate(prep, opp, own.Roster[0], opp.Roster[0], "plus", "Eve");
        // we scored 15 of 20: "+" – exactly what Eve said
        _results.Stored = new TournamentResults(tournament.Id, _clock.Now,
            [new GameResult(1, own.Roster[0].Name, opp.Roster[0].Name, 15, 5, _clock.Now)]);

        var report = await Get.ExecuteAsync(prep.Guest, null);

        var game = Assert.Single(report.Games);
        Assert.Equal("Eve", game.Author);
        Assert.True(game.Rated.Exact);
        Assert.Equal(100, report.Stats.Accuracy);
        Assert.Equal("Eve", Assert.Single(report.Ranking).Author);
    }

    [Fact]
    public async Task One_person_can_be_picked_while_the_ranking_stays_complete()
    {
        var (tournament, own, opp, prep) = await StartAsync();
        await Rate(prep, opp, own.Roster[0], opp.Roster[0], "plus", "Eve");
        await Rate(prep, opp, own.Roster[1], opp.Roster[1], "zero", "Bob");
        _results.Stored = new TournamentResults(tournament.Id, _clock.Now,
        [
            new GameResult(1, own.Roster[0].Name, opp.Roster[0].Name, 15, 5),
            new GameResult(1, own.Roster[1].Name, opp.Roster[1].Name, 15, 5),
        ]);

        var report = await Get.ExecuteAsync(prep.Guest, "eve");

        Assert.Equal("Eve", Assert.Single(report.Games).Author);
        Assert.Equal(1, report.Stats.Games);
        Assert.Equal(2, report.Ranking.Count);
    }

    [Fact]
    public async Task The_game_counts_from_either_side_of_the_report()
    {
        var (tournament, own, opp, prep) = await StartAsync();
        await Rate(prep, opp, own.Roster[0], opp.Roster[0], "minus", "Eve");
        // reported the other way round: they scored 17, we got 3 → "-"
        _results.Stored = new TournamentResults(tournament.Id, _clock.Now,
            [new GameResult(1, opp.Roster[0].Name, own.Roster[0].Name, 17, 3)]);

        var game = Assert.Single((await Get.ExecuteAsync(prep.Guest, null)).Games);

        Assert.Equal(3, game.OwnPoints);
        Assert.True(game.Rated.Exact);
    }

    [Fact]
    public async Task A_rating_changed_after_the_game_day_does_not_count()
    {
        var (tournament, own, opp, prep) = await StartAsync();
        var day = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);
        await Rate(prep, opp, own.Roster[0], opp.Roster[0], "zero-minus", "Eve", day.AddDays(-2));
        // afterwards somebody "corrects" it to what happened
        await Rate(prep, opp, own.Roster[0], opp.Roster[0], "plus", "Bob", day.AddDays(3));
        _results.Stored = new TournamentResults(tournament.Id, _clock.Now,
            [new GameResult(1, own.Roster[0].Name, opp.Roster[0].Name, 16, 4, day)]);

        var game = Assert.Single((await Get.ExecuteAsync(prep.Guest, null)).Games);

        Assert.Equal("Eve", game.Author);
        Assert.Equal("zero-minus", game.Rated.Predicted.Key);
        Assert.False(game.Rated.Exact);
    }

    [Fact]
    public async Task A_rating_set_on_the_game_day_before_the_pairing_still_counts()
    {
        var (tournament, own, opp, prep) = await StartAsync();
        var day = new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);
        await Rate(prep, opp, own.Roster[0], opp.Roster[0], "zero", "Eve", day.AddHours(8));
        _results.Stored = new TournamentResults(tournament.Id, _clock.Now,
            [new GameResult(1, own.Roster[0].Name, opp.Roster[0].Name, 10, 10, day.AddHours(12))]);

        var game = Assert.Single((await Get.ExecuteAsync(prep.Guest, null)).Games);
        Assert.Equal("Eve", game.Author);
    }

    [Fact]
    public async Task Games_without_a_rating_or_a_known_player_are_counted_apart()
    {
        var (tournament, own, opp, prep) = await StartAsync();
        _results.Stored = new TournamentResults(tournament.Id, _clock.Now,
        [
            new GameResult(1, own.Roster[0].Name, opp.Roster[0].Name, 12, 8),   // nobody rated it
            new GameResult(2, own.Roster[1].Name, "Somebody Else", 12, 8),      // not in the lists
            new GameResult(2, opp.Roster[1].Name, opp.Roster[2].Name, 12, 8),   // not our game at all
        ]);

        var report = await Get.ExecuteAsync(prep.Guest, null);

        Assert.Empty(report.Games);
        Assert.Equal(1, report.Unrated);
        Assert.Equal(1, report.Unmatched);
    }

    [Fact]
    public async Task A_game_between_two_players_of_our_own_team_is_nobodys_to_rate()
    {
        var (tournament, own, _, _) = await StartAsync();
        Assert.Null(ResultMatcher.Resolve(tournament, own,
            new GameResult(1, own.Roster[0].Name, own.Roster[1].Name, 10, 10)));
    }

    [Fact]
    public async Task The_sync_fetches_a_tournament_that_ended_and_keeps_it_final_after_a_week()
    {
        var (tournament, _, _, _) = await StartAsync();
        var sync = new SyncGameResults(_store, _results, _results, _clock);

        // the demo is never fetched
        Assert.Equal(0, (await sync.RecentlyEndedAsync()).Found);

        Assert.Equal(0, await sync.OneAsync("demo-etc-2026"));
        Assert.NotNull(_results.Stored);
        Assert.Equal(1, _results.Fetches);
    }

    [Fact]
    public void The_reports_answer_is_translated()
    {
        var json = JsonNode.Parse("""
            [
              { "round": 2, "date": "2026-11-20T09:00:00Z",
                "players": [ { "alias": " Eve ", "score": { "VP": 1500 } }, { "alias": "Bob", "score": { "VP": 900 } } ] },
              { "round": -1, "players": [ { "alias": "A", "score": { "VP": 100 } }, { "alias": "B", "score": { "VP": 0 } } ] },
              { "round": 1, "players": [ { "alias": "OnlyOne" } ] }
            ]
            """);

        var games = ReportsTranslator.Translate(json);

        Assert.Equal(2, games.Count);
        Assert.Equal(new GameResult(2, "Eve", "Bob", 1500, 900, new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero)), games[0]);
        Assert.Null(games[1].Round);
        Assert.Empty(ReportsTranslator.Translate(JsonNode.Parse("{}")));
    }
}
