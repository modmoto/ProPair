using ProPair.Application.Ports;
using ProPair.Application.UseCases;

namespace ProPair.Application.Tests;

public class DatabaseResetTests
{
    private readonly List<string> _done = [];

    [Fact]
    public async Task Empties_the_database_and_then_syncs_everything()
    {
        await new ResetDatabase(new Database(_done), new Queue(_done)).ExecuteAsync();

        Assert.Equal(["wipe", "full sync"], _done);
    }

    [Fact]
    public async Task Syncs_nothing_when_the_database_could_not_be_emptied()
    {
        var reset = new ResetDatabase(new Database(_done, broken: true), new Queue(_done));

        await Assert.ThrowsAsync<InvalidOperationException>(() => reset.ExecuteAsync());
        Assert.Empty(_done);
    }

    [Fact]
    public void The_request_only_queues_the_reset()
    {
        new RequestDatabaseReset(new Queue(_done)).Execute();

        Assert.Equal(["reset"], _done);
    }

    private sealed class Database(List<string> done, bool broken = false) : IDatabaseReset
    {
        public Task WipeAsync(CancellationToken ct = default)
        {
            if (broken) throw new InvalidOperationException("no database");
            done.Add("wipe");
            return Task.CompletedTask;
        }
    }

    private sealed class Queue(List<string> done) : ISyncQueue
    {
        public void RequestTournamentSync(string externalId) => done.Add(externalId);
        public void RequestUpcomingSync() => done.Add("upcoming sync");
        public void RequestFullSync() => done.Add("full sync");
        public void RequestDatabaseReset() => done.Add("reset");
    }
}
