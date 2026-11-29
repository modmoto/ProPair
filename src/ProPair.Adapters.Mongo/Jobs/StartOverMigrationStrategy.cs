using Hangfire.Mongo;
using Hangfire.Mongo.Migration.Strategies;
using MongoDB.Driver;

namespace ProPair.Adapters.Mongo.Jobs;

/// <summary>
/// The job storage holds nothing worth keeping: the sync registers its daily job at every start and queues a run.
/// So whenever the storage is not set up as the library expects, all of it is dropped and set up anew instead of
/// being migrated. That also repairs what a database wiped under a running process is left with – a state the
/// migration cannot get past, so the container would crash at every start.
/// </summary>
internal sealed class StartOverMigrationStrategy : DropMongoMigrationStrategy
{
    protected override void ExecuteStrategy(IMongoDatabase database, MongoSchema fromSchema, MongoSchema toSchema)
    {
        // the library's own drop only knows the collections of the recorded version, which may be missing or wrong
        var prefix = StorageOptions.Prefix + ".";
        var heldRightNow = prefix + "migrationLock";
        var ours = database.ListCollectionNames().ToList()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name != heldRightNow);
        foreach (var name in ours) database.DropCollection(name);
    }
}
