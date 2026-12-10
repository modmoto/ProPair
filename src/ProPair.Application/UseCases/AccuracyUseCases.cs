using ProPair.Application.Ports;
using ProPair.Domain.Accuracy;
using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

public sealed record GameResultSyncReport(int Found, int Fetched, IReadOnlyList<string> Failed);

/// <summary>
/// Fetches the results of finished tournaments. A tournament is fetched again every day for a week after it ended
/// (results arrive late), then it stays as it is. Nothing is fetched for demos or for tournaments that have not ended.
/// </summary>
public sealed class SyncGameResults(
    ITournamentRepository tournaments, IGameResultSource source, IGameResultRepository results, IClock clock)
{
    /// <summary>Tournaments that ended longer ago than this are not fetched.</summary>
    public const int ReachBackDays = 90;

    /// <summary>After this many days a stored set is final.</summary>
    public const int FinalAfterDays = 7;

    public async Task<GameResultSyncReport> RecentlyEndedAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(clock.Now.UtcDateTime);
        int found = 0, fetched = 0;
        var failed = new List<string>();
        foreach (var tournament in await tournaments.ListAsync(ct))
        {
            // the results translation knows T9A reports only
            if (tournament.IsDemo || tournament.GameSystemId != GameSystem.NinthAge.Id) continue;
            var ended = tournament.EndDate ?? tournament.StartDate;
            if (ended is not { } end || end >= today || today.DayNumber - end.DayNumber > ReachBackDays) continue;
            found++;
            try
            {
                var stored = await results.GetAsync(tournament.Id, ct);
                if (stored is not null && today.DayNumber - end.DayNumber > FinalAfterDays) continue;
                await FetchAsync(tournament, ct);
                fetched++;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failed.Add($"{tournament.ExternalId} {tournament.Name}: {e.Message}"); // one tournament must not stop the rest
            }
        }
        return new GameResultSyncReport(found, fetched, failed);
    }

    /// <returns>How many games were stored; null when the tournament is unknown.</returns>
    public async Task<int?> OneAsync(string externalId, CancellationToken ct = default) =>
        await tournaments.FindByExternalIdAsync(externalId, ct) is { } tournament ? await FetchAsync(tournament, ct) : null;

    private async Task<int> FetchAsync(Tournament tournament, CancellationToken ct)
    {
        var games = await source.GetGamesAsync(tournament.ExternalId, ct);
        await results.SaveAsync(new TournamentResults(tournament.Id, clock.Now, games), ct);
        return games.Count;
    }
}

/// <summary>Entry points for the background jobs (Hangfire calls these in the sync process).</summary>
public sealed class GameResultSyncJob(SyncGameResults sync)
{
    public Task<GameResultSyncReport> SyncRecentAsync() => sync.RecentlyEndedAsync();

    public Task<int?> SyncOneAsync(string externalId) => sync.OneAsync(externalId);
}

/// <summary>A played game of our team with what was predicted for it.</summary>
/// <param name="Author">Who rated the cell: the last change before the game, see <see cref="AccuracyGames"/>.</param>
public sealed record AccuracyGame(
    int? Round, Player Own, Participant OpponentTeam, Player Opponent, string Author, RatedGame Rated,
    decimal OwnPoints, decimal OpponentPoints, DateTimeOffset? PlayedAt);

/// <param name="Unrated">Games without a rating in the cell: nobody predicted them, so they do not count.</param>
/// <param name="Unmatched">Reported games that could not be put into a cell (the lists changed, a name is not unique).</param>
public sealed record CollectedGames(IReadOnlyList<AccuracyGame> Games, int Unrated, int Unmatched);

internal static class AccuracyGames
{
    /// <summary>
    /// Every reported game of the team, with the rating that stood in its cell at the end of the day it was played
    /// (later changes would predict nothing), or the last one when the day is unknown, and who set it.
    /// </summary>
    public static CollectedGames Collect(Preparation preparation, Tournament tournament, Participant own,
        IReadOnlyList<Matrix> matrices, TournamentResults results)
    {
        var games = new List<AccuracyGame>();
        int unrated = 0, unmatched = 0;
        foreach (var reported in results.Games.Where(g => g.HasResult))
        {
            var resolved = ResultMatcher.Resolve(tournament, own, reported);
            if (resolved is null)
            {
                // games of other teams are not ours: only count what a name of ours was part of
                if (Involves(own, reported)) unmatched++;
                continue;
            }

            var cell = new CellKey(resolved.Own.Id, resolved.Opponent.Id);
            var matrix = matrices.FirstOrDefault(m => m.OpponentParticipantId == resolved.OpponentTeam.Id);
            var standing = matrix is null ? null : StandingAt(matrix, cell, reported.PlayedAt);
            if (standing is not { } rating)
            {
                unrated++;
                continue;
            }

            var scale = preparation.RatingScale;
            var total = resolved.OwnPoints + resolved.OpponentPoints;
            var actual = ResultBands.LevelFor(scale, resolved.OwnPoints, total);
            games.Add(new AccuracyGame(reported.Round, resolved.Own, resolved.OpponentTeam, resolved.Opponent,
                rating.Author, RatedGame.Create(rating.Author, scale, rating.LevelKey, actual.Key),
                resolved.OwnPoints, resolved.OpponentPoints, reported.PlayedAt));
        }
        return new CollectedGames(games, unrated, unmatched);
    }

    private static bool Involves(Participant own, GameResult game)
    {
        var keys = own.Roster.Select(p => ProPair.Domain.Players.PlayerMmr.KeyOf(p.Name)).ToHashSet();
        return keys.Contains(ProPair.Domain.Players.PlayerMmr.KeyOf(game.PlayerA))
               || keys.Contains(ProPair.Domain.Players.PlayerMmr.KeyOf(game.PlayerB));
    }

    private sealed record Standing(string LevelKey, string Author);

    private static Standing? StandingAt(Matrix matrix, CellKey cell, DateTimeOffset? playedAt)
    {
        var history = matrix.HistoryOf(cell).OrderBy(h => h.OccurredAt).ToList();
        if (playedAt is null && history.Count == 0)
            return matrix.RatingAt(cell) is { } now ? new Standing(now, "Unknown") : null;

        var cutoff = playedAt is { } day
            ? new DateTimeOffset(day.UtcDateTime.Date.AddDays(1), TimeSpan.Zero)
            : DateTimeOffset.MaxValue;
        var last = history.LastOrDefault(h => h.OccurredAt < cutoff);
        return last?.NewLevelKey is { } key ? new Standing(key, last.Author) : null;
    }
}

/// <summary>Everything the accuracy views of one team show.</summary>
public sealed record TeamAccuracy(
    Preparation Preparation, Tournament Tournament, Participant Own, bool ResultsAvailable,
    IReadOnlyList<AccuracyGame> Games, int Unrated, int Unmatched, AccuracyStats Stats,
    IReadOnlyList<RaterAccuracy> Ranking, IReadOnlyList<ConfusionCell> Cloud, IReadOnlyList<CalibrationRow> Calibration);

/// <summary>How well the team predicted its games, once the results are in.</summary>
public sealed class GetTeamAccuracy(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IGameResultRepository results, IClock clock)
{
    /// <param name="author">Only the games this person rated (stats, cloud and games); the ranking always shows everybody.</param>
    public async Task<TeamAccuracy> ExecuteAsync(PreparationRef at, string? author = null, CancellationToken ct = default)
    {
        var (preparation, _, tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
        var own = tournament.GetParticipant(preparation.OwnParticipantId);
        var stored = await results.GetAsync(tournament.Id, ct);
        if (stored is null)
            return new TeamAccuracy(preparation, tournament, own, false, [], 0, 0, AccuracyStats.None, [], [], []);

        var all = await matrices.ListFollowingAsync(preparation, own, ct);
        var collected = AccuracyGames.Collect(preparation, tournament, own, all, stored);
        var shown = string.IsNullOrWhiteSpace(author)
            ? collected.Games
            : collected.Games.Where(g => string.Equals(g.Author, author, StringComparison.OrdinalIgnoreCase)).ToList();
        var rated = shown.Select(g => g.Rated).ToList();
        return new TeamAccuracy(preparation, tournament, own, true, shown, collected.Unrated,
            collected.Unmatched, AccuracyStats.Of(rated), AccuracyReport.Ranking(collected.Games.Select(g => g.Rated)),
            AccuracyReport.Cloud(rated), AccuracyReport.Calibration(rated));
    }
}

/// <summary>One tournament of somebody's accuracy history.</summary>
public sealed record TournamentAccuracy(Tournament Tournament, AccuracyStats Stats);

/// <summary>The accuracy of one person over everything they rated.</summary>
public sealed record MyAccuracy(
    GlobalAccuracy Global, IReadOnlyList<TournamentAccuracy> Tournaments, IReadOnlyList<CalibrationRow> Calibration);

/// <summary>
/// The games a signed-in user rated, over all their preparations. Whose rating it was is the name that signed the
/// change – the display name at that time – so a changed name starts a new history.
/// </summary>
public sealed class GetMyAccuracy(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IGameResultRepository results)
{
    public async Task<MyAccuracy> ExecuteAsync(User user, CancellationToken ct = default)
    {
        var all = new List<RatedGame>();
        var perTournament = new List<TournamentAccuracy>();
        foreach (var preparation in await preparations.ListByMemberAsync(user.Id, ct))
        {
            var tournament = await tournaments.GetAsync(preparation.TournamentId, ct);
            var stored = tournament is null ? null : await results.GetAsync(tournament.Id, ct);
            if (tournament is null || stored is null) continue;

            var own = tournament.GetParticipant(preparation.OwnParticipantId);
            var collected = AccuracyGames.Collect(preparation, tournament, own,
                await matrices.ListFollowingAsync(preparation, own, ct), stored);
            var mine = collected.Games
                .Where(g => string.Equals(g.Author, user.DisplayName, StringComparison.OrdinalIgnoreCase))
                .Select(g => g.Rated).ToList();
            if (mine.Count == 0) continue;
            all.AddRange(mine);
            perTournament.Add(new TournamentAccuracy(tournament, AccuracyStats.Of(mine)));
        }

        return new MyAccuracy(GlobalAccuracy.Of(all),
            perTournament.OrderBy(t => t.Tournament.StartDate ?? DateOnly.MinValue).ToList(),
            AccuracyReport.Calibration(all));
    }
}
