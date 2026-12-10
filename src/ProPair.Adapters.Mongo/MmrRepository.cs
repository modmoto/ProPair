using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Application.Ports;
using ProPair.Domain.Players;

namespace ProPair.Adapters.Mongo;

internal sealed class MmrRepository(MongoContext db) : IMmrRepository
{
    public async Task<IReadOnlyDictionary<string, int>> FindAsync(string gameSystemId, IReadOnlyCollection<string> keys,
        CancellationToken ct = default) =>
        (await db.PlayerMmr.Find(Builders<PlayerMmrDoc>.Filter.In(d => d.Key, keys.Select(k => Id(gameSystemId, k))))
            .ToListAsync(ct))
        .ToDictionary(d => d.Key[(gameSystemId.Length + 1)..], d => d.Mmr);

    private static string Id(string gameSystemId, string key) => $"{gameSystemId}:{key}";

    public async Task ReplaceAsync(string gameSystemId, IReadOnlyList<PlayerMmr> all, CancellationToken ct = default)
    {
        var writes = all.Select(p => new ReplaceOneModel<PlayerMmrDoc>(
            Builders<PlayerMmrDoc>.Filter.Eq(d => d.Key, Id(gameSystemId, p.Key)),
            new PlayerMmrDoc { Key = Id(gameSystemId, p.Key), GameSystemId = gameSystemId, Mmr = p.Mmr })
            { IsUpsert = true });
        await db.PlayerMmr.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false }, ct);
        await db.PlayerMmr.DeleteManyAsync(
            Builders<PlayerMmrDoc>.Filter.Eq(d => d.GameSystemId, gameSystemId) &
            Builders<PlayerMmrDoc>.Filter.Nin(d => d.Key, all.Select(p => Id(gameSystemId, p.Key))), ct);
    }
}
