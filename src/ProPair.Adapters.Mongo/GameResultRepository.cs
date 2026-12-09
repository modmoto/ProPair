using System.Text.Json;
using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Application.Ports;
using ProPair.Domain.Accuracy;
using ProPair.Domain.Common;

namespace ProPair.Adapters.Mongo;

internal sealed class GameResultRepository(MongoContext db) : IGameResultRepository
{
    public async Task<TournamentResults?> GetAsync(TournamentId tournamentId, CancellationToken ct = default)
    {
        if (await db.GameResults.Find(d => d.TournamentId == tournamentId.Value).FirstOrDefaultAsync(ct) is not { } doc)
            return null;
        var games = JsonSerializer.Deserialize<List<GameResult>>(doc.Json) ?? [];
        return new TournamentResults(tournamentId, new DateTimeOffset(DateTime.SpecifyKind(doc.FetchedAt, DateTimeKind.Utc)), games);
    }

    public async Task SaveAsync(TournamentResults results, CancellationToken ct = default) =>
        await db.GameResults.ReplaceOneAsync(d => d.TournamentId == results.TournamentId.Value,
            new GameResultsDoc
            {
                TournamentId = results.TournamentId.Value,
                Json = JsonSerializer.Serialize(results.Games),
                FetchedAt = results.FetchedAt.UtcDateTime,
            },
            new ReplaceOptions { IsUpsert = true }, ct);
}
