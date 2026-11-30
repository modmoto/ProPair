using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Application.Ports;
using ProPair.Domain.Rules;

namespace ProPair.Adapters.Mongo;

/// <summary>An army is read for many lists and changes at most daily, so it is kept in memory.</summary>
internal sealed class RulesCache
{
    public ConcurrentDictionary<string, (string Revision, ArmyRules Rules)> Armies { get; } = new();
}

/// <summary>
/// One document per army, plus one that names the revision once all of them are written. Reference data that is only
/// read and replaced as a whole, so each army is stored as JSON.
/// </summary>
internal sealed class RulesRepository(MongoContext db, RulesCache cache) : IRulesRepository
{
    private const string RevisionId = "_revision";
    private const string French = "fr";

    private static readonly JsonSerializerOptions Json = new()
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    public async Task<ArmyRules?> GetAsync(string armyId, CancellationToken ct = default)
    {
        if (armyId == RevisionId) return null;
        var revision = await GetRevisionAsync(ct);
        if (revision is not null && cache.Armies.TryGetValue(armyId, out var known) && known.Revision == revision)
            return known.Rules;

        if (await db.Rules.Find(d => d.Id == armyId).FirstOrDefaultAsync(ct) is not { } d) return null;
        var rules = JsonSerializer.Deserialize<ArmyRules>(d.Json, Json)!;
        // stored by an earlier version of the app: nothing until the next sync has built them again
        if (rules.Format != ArmyRules.CurrentFormat) return null;
        cache.Armies[armyId] = (d.Revision, rules);
        return rules;
    }

    public async Task<string?> GetRevisionAsync(CancellationToken ct = default) =>
        (await db.Rules.Find(d => d.Id == RevisionId).FirstOrDefaultAsync(ct))?.Revision;

    public async Task<ForeignNames> GetForeignNamesAsync(CancellationToken ct = default) =>
        await db.ForeignNames.Find(d => d.Language == French).FirstOrDefaultAsync(ct) is { } d
            ? JsonSerializer.Deserialize<ForeignNames>(d.Json, Json)!
            : ForeignNames.None;

    public async Task SaveForeignNamesAsync(ForeignNames names, CancellationToken ct = default) =>
        await db.ForeignNames.ReplaceOneAsync(d => d.Language == French,
            new ForeignNamesDoc { Language = French, Json = JsonSerializer.Serialize(names, Json) },
            new ReplaceOptions { IsUpsert = true }, ct);

    public async Task SaveAsync(IReadOnlyList<ArmyRules> armies, string revision, CancellationToken ct = default)
    {
        // interrupted halfway, the next run starts over
        await db.Rules.DeleteOneAsync(d => d.Id == RevisionId, ct);
        var upsert = new ReplaceOptions { IsUpsert = true };
        foreach (var army in armies)
            await db.Rules.ReplaceOneAsync(d => d.Id == army.ArmyId,
                new RulesDoc { Id = army.ArmyId, Revision = revision, Json = JsonSerializer.Serialize(army, Json) }, upsert, ct);
        await db.Rules.DeleteManyAsync(d => d.Revision != revision, ct);
        await db.Rules.ReplaceOneAsync(d => d.Id == RevisionId,
            new RulesDoc { Id = RevisionId, Revision = revision }, upsert, ct);
    }
}
