using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Application.Ports;
using ProPair.Domain.Players;

namespace ProPair.Adapters.Mongo;

internal sealed class MmrRepository(MongoContext db) : IMmrRepository
{
    public async Task<IReadOnlyDictionary<string, int>> FindAsync(IReadOnlyCollection<string> keys,
        CancellationToken ct = default) =>
        (await db.PlayerMmr.Find(Builders<PlayerMmrDoc>.Filter.In(d => d.Key, keys)).ToListAsync(ct))
        .ToDictionary(d => d.Key, d => d.Mmr);

    public async Task ReplaceAsync(IReadOnlyList<PlayerMmr> all, CancellationToken ct = default)
    {
        var writes = all.Select(p => new ReplaceOneModel<PlayerMmrDoc>(
            Builders<PlayerMmrDoc>.Filter.Eq(d => d.Key, p.Key), new PlayerMmrDoc { Key = p.Key, Mmr = p.Mmr })
            { IsUpsert = true });
        await db.PlayerMmr.BulkWriteAsync(writes, new BulkWriteOptions { IsOrdered = false }, ct);
        await db.PlayerMmr.DeleteManyAsync(Builders<PlayerMmrDoc>.Filter.Nin(d => d.Key, all.Select(p => p.Key)), ct);
    }
}
