using System.Text.Json;
using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Application.Ports;
using ProPair.Domain.Melee;

namespace ProPair.Adapters.Mongo;

internal sealed class MeleeSpreadRepository(MongoContext db) : IMeleeSpreads
{
    public async Task<ResultSpread?> GetAsync(string key, CancellationToken ct = default) =>
        await db.MeleeSpreads.Find(d => d.Key == key).FirstOrDefaultAsync(ct) is { } d
            ? JsonSerializer.Deserialize<ResultSpread>(d.Json)
            : null;

    public async Task SaveAsync(string key, ResultSpread spread, CancellationToken ct = default) =>
        await db.MeleeSpreads.ReplaceOneAsync(d => d.Key == key,
            new MeleeSpreadDoc { Key = key, Json = JsonSerializer.Serialize(spread), CalculatedAt = DateTime.UtcNow },
            new ReplaceOptions { IsUpsert = true }, ct);
}
