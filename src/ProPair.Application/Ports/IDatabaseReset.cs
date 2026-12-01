namespace ProPair.Application.Ports;

public interface IDatabaseReset
{
    /// <summary>
    /// Throws away everything stored and leaves a database as a first start finds it. Waiting and running jobs stay:
    /// the reset is one of them.
    /// </summary>
    Task WipeAsync(CancellationToken ct = default);
}
