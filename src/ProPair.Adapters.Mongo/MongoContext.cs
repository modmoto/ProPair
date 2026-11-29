using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;

namespace ProPair.Adapters.Mongo;

public sealed class MongoOptions
{
    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string Database { get; set; } = "propair";
}

internal sealed class MongoContext
{
    static MongoContext()
    {
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        BsonSerializer.TryRegisterSerializer(new DecimalSerializer(BsonType.Decimal128));
    }

    public MongoContext(MongoOptions options)
    {
        var db = new MongoClient(options.ConnectionString).GetDatabase(options.Database);
        Teams = db.GetCollection<TeamDoc>("teams");
        Tournaments = db.GetCollection<TournamentDoc>("tournaments");
        Preparations = db.GetCollection<PreparationDoc>("preparations");
        Matrices = db.GetCollection<MatrixDoc>("matrices");
        PairingSessions = db.GetCollection<PairingSessionDoc>("pairingSessions");
        Users = db.GetCollection<UserDoc>("users");
    }

    public IMongoCollection<TeamDoc> Teams { get; }
    public IMongoCollection<TournamentDoc> Tournaments { get; }
    public IMongoCollection<PreparationDoc> Preparations { get; }
    public IMongoCollection<MatrixDoc> Matrices { get; }
    public IMongoCollection<PairingSessionDoc> PairingSessions { get; }
    public IMongoCollection<UserDoc> Users { get; }

    /// <summary>Preparations stored with two fixed tokens get two share links instead. Safe to run again.</summary>
    private async Task ConvertFixedTokensAsync()
    {
        // their unique indexes would not allow documents without the old fields
        var existing = (await (await Preparations.Indexes.ListAsync()).ToListAsync()).Select(i => i["name"].AsString);
        foreach (var name in existing.Intersect(["EditToken_1", "ReadToken_1"]).ToList())
        {
            try { await Preparations.Indexes.DropOneAsync(name); }
            catch (MongoCommandException e) when (e.CodeName == "IndexNotFound") { /* the other process was faster */ }
        }

        var old = await Preparations.Find(Builders<PreparationDoc>.Filter.Eq(d => d.Links, null)).ToListAsync();
        foreach (var doc in old)
        {
            var converted = Mapping.ToDoc(Mapping.ToDomain(doc));
            converted.Version = doc.Version + 1;
            // only if unchanged meanwhile; otherwise the next start takes care of it
            await Preparations.ReplaceOneAsync(d => d.Id == doc.Id && d.Version == doc.Version, converted);
        }
    }

    public async Task EnsureIndexesAsync()
    {
        await ConvertFixedTokensAsync();
        await Tournaments.Indexes.CreateOneAsync(new CreateIndexModel<TournamentDoc>(
            Builders<TournamentDoc>.IndexKeys.Ascending(d => d.ExternalId), new() { Unique = true }));
        await Tournaments.Indexes.CreateManyAsync([
            // only documents that already have a slug: older ones get theirs right after the start
            new(Builders<TournamentDoc>.IndexKeys.Ascending(d => d.Slug), new CreateIndexOptions<TournamentDoc>
                { Unique = true, PartialFilterExpression = Builders<TournamentDoc>.Filter.Gt(d => d.Slug, "") }),
            new(Builders<TournamentDoc>.IndexKeys.Ascending(d => d.PreviousSlugs)),
        ]);
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<UserDoc>(
            Builders<UserDoc>.IndexKeys.Ascending(d => d.Subject), new() { Unique = true }));
        await Preparations.Indexes.CreateManyAsync([
            new(Builders<PreparationDoc>.IndexKeys.Ascending("Members.UserId")),
            new(Builders<PreparationDoc>.IndexKeys.Ascending(d => d.TournamentId).Ascending(d => d.OwnParticipantId)),
            // one token opens one preparation (documents whose links are all revoked have none to index)
            new(Builders<PreparationDoc>.IndexKeys.Ascending("Links.Token"), new CreateIndexOptions<PreparationDoc>
            {
                Unique = true,
                PartialFilterExpression = Builders<PreparationDoc>.Filter.Exists("Links.Token"),
            }),
            new(Builders<PreparationDoc>.IndexKeys.Ascending(d => d.TeamId).Ascending(d => d.TournamentId),
                new() { Unique = true }),
        ]);
        await Matrices.Indexes.CreateOneAsync(new CreateIndexModel<MatrixDoc>(
            Builders<MatrixDoc>.IndexKeys.Ascending(d => d.PreparationId).Ascending(d => d.OpponentParticipantId),
            new() { Unique = true }));
        await PairingSessions.Indexes.CreateOneAsync(new CreateIndexModel<PairingSessionDoc>(
            Builders<PairingSessionDoc>.IndexKeys.Ascending(d => d.PreparationId).Ascending(d => d.OpponentParticipantId),
            new() { Unique = true }));
        await Teams.Indexes.CreateOneAsync(new CreateIndexModel<TeamDoc>(
            Builders<TeamDoc>.IndexKeys.Ascending(d => d.Name), new() { Unique = true }));
    }
}
