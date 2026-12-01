using ProPair.Application.Ports;

namespace ProPair.Application.UseCases;

/// <summary>A clean state: the database is emptied for good, then filled again from outside.</summary>
public sealed class ResetDatabase(IDatabaseReset database, ISyncQueue queue)
{
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        await database.WipeAsync(ct);
        queue.RequestFullSync();
    }
}

/// <summary>"Reset database" from the UI (admins): the sync process does the work.</summary>
public sealed class RequestDatabaseReset(ISyncQueue queue)
{
    public void Execute() => queue.RequestDatabaseReset();
}
