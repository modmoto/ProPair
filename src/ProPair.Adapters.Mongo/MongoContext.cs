using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Adapters.Mongo.Jobs;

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

    private readonly IMongoDatabase _db;

    public MongoContext(MongoOptions options)
    {
        var db = _db = new MongoClient(options.ConnectionString).GetDatabase(options.Database);
        Teams = db.GetCollection<TeamDoc>("teams");
        Tournaments = db.GetCollection<TournamentDoc>("tournaments");
        Preparations = db.GetCollection<PreparationDoc>("preparations");
        Matrices = db.GetCollection<MatrixDoc>("matrices");
        PairingSessions = db.GetCollection<PairingSessionDoc>("pairingSessions");
        Users = db.GetCollection<UserDoc>("users");
        PairingRecords = db.GetCollection<PairingRecordDoc>("pairingRecords");
        OnlinePairings = db.GetCollection<OnlinePairingDoc>("onlinePairings");
        QuizInvites = db.GetCollection<QuizInviteDoc>("quizInvites");
        Rules = db.GetCollection<RulesDoc>("rules");
        ForeignNames = db.GetCollection<ForeignNamesDoc>("foreignNames");
        PlayerMmr = db.GetCollection<PlayerMmrDoc>("playerMmr");
        MeleeSpreads = db.GetCollection<MeleeSpreadDoc>("meleeSpreads");
        GameResults = db.GetCollection<GameResultsDoc>("gameResults");
    }

    public IMongoCollection<TeamDoc> Teams { get; }
    public IMongoCollection<TournamentDoc> Tournaments { get; }
    public IMongoCollection<PreparationDoc> Preparations { get; }
    public IMongoCollection<MatrixDoc> Matrices { get; }
    public IMongoCollection<PairingSessionDoc> PairingSessions { get; }
    public IMongoCollection<UserDoc> Users { get; }
    public IMongoCollection<PairingRecordDoc> PairingRecords { get; }
    public IMongoCollection<OnlinePairingDoc> OnlinePairings { get; }
    public IMongoCollection<QuizInviteDoc> QuizInvites { get; }
    public IMongoCollection<RulesDoc> Rules { get; }
    public IMongoCollection<ForeignNamesDoc> ForeignNames { get; }
    public IMongoCollection<PlayerMmrDoc> PlayerMmr { get; }
    public IMongoCollection<MeleeSpreadDoc> MeleeSpreads { get; }
    public IMongoCollection<GameResultsDoc> GameResults { get; }

    /// <summary>
    /// Drops every collection, also those of earlier versions, and sets up the indexes again. The job storage stays
    /// (dropping the database would take the running job with it).
    /// </summary>
    public async Task WipeAsync(CancellationToken ct = default)
    {
        var names = await (await _db.ListCollectionNamesAsync(cancellationToken: ct)).ToListAsync(ct);
        foreach (var name in names.Where(n => !n.StartsWith(ProPairJobStorage.Prefix + ".", StringComparison.Ordinal)
                                              && !n.StartsWith("system.", StringComparison.Ordinal)))
            await _db.DropCollectionAsync(name, ct);
        await EnsureIndexesAsync();
    }

    /// <summary>Databases from before decision 76 still allow only one preparation per team and tournament.</summary>
    private async Task DropOneCopyPerTeamAsync()
    {
        const string name = "TeamId_1_TournamentId_1";
        var indexes = await (await Preparations.Indexes.ListAsync()).ToListAsync();
        if (indexes.Any(i => i["name"] == name)) await Preparations.Indexes.DropOneAsync(name);
    }

    public async Task EnsureIndexesAsync()
    {
        await Tournaments.Indexes.CreateOneAsync(new CreateIndexModel<TournamentDoc>(
            Builders<TournamentDoc>.IndexKeys.Ascending(d => d.ExternalId), new() { Unique = true }));
        await Tournaments.Indexes.CreateManyAsync([
            // slugs are unique once assigned
            new(Builders<TournamentDoc>.IndexKeys.Ascending(d => d.Slug), new CreateIndexOptions<TournamentDoc>
                { Unique = true, PartialFilterExpression = Builders<TournamentDoc>.Filter.Gt(d => d.Slug, "") }),
            new(Builders<TournamentDoc>.IndexKeys.Ascending(d => d.PreviousSlugs)),
        ]);
        await Users.Indexes.CreateOneAsync(new CreateIndexModel<UserDoc>(
            Builders<UserDoc>.IndexKeys.Ascending(d => d.Subject), new() { Unique = true }));
        await Preparations.Indexes.CreateManyAsync([
            new(Builders<PreparationDoc>.IndexKeys.Ascending("Members.UserId")),
            new(Builders<PreparationDoc>.IndexKeys.Ascending(d => d.TournamentId).Ascending(d => d.OwnParticipantId)),
            // one token opens one preparation (most documents have no link, so nothing to index)
            new(Builders<PreparationDoc>.IndexKeys.Ascending("Invite.Token"), new CreateIndexOptions<PreparationDoc>
            {
                Unique = true,
                PartialFilterExpression = Builders<PreparationDoc>.Filter.Exists("Invite.Token"),
            }),
        ]);
        await DropOneCopyPerTeamAsync();
        await Matrices.Indexes.CreateOneAsync(new CreateIndexModel<MatrixDoc>(
            Builders<MatrixDoc>.IndexKeys.Ascending(d => d.PreparationId).Ascending(d => d.OpponentParticipantId),
            new() { Unique = true }));
        await PairingSessions.Indexes.CreateOneAsync(new CreateIndexModel<PairingSessionDoc>(
            Builders<PairingSessionDoc>.IndexKeys.Ascending(d => d.PreparationId).Ascending(d => d.OpponentParticipantId),
            new() { Unique = true }));
        await PairingRecords.Indexes.CreateOneAsync(new CreateIndexModel<PairingRecordDoc>(
            Builders<PairingRecordDoc>.IndexKeys.Ascending(d => d.IsPractice).Ascending(d => d.RecordedAt)));
        await OnlinePairings.Indexes.CreateManyAsync([
            new(Builders<OnlinePairingDoc>.IndexKeys.Ascending(d => d.HostPreparationId).Ascending(d => d.GuestParticipantId),
                new() { Unique = true }),
            new(Builders<OnlinePairingDoc>.IndexKeys.Ascending(d => d.Code), new() { Unique = true }),
        ]);
        await QuizInvites.Indexes.CreateOneAsync(new CreateIndexModel<QuizInviteDoc>(
            Builders<QuizInviteDoc>.IndexKeys.Ascending(d => d.Token), new() { Unique = true }));
        await Teams.Indexes.CreateOneAsync(new CreateIndexModel<TeamDoc>(
            Builders<TeamDoc>.IndexKeys.Ascending(d => d.Name), new() { Unique = true }));
    }
}
