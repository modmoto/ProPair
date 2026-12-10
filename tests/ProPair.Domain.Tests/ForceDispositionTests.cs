using ProPair.Domain.GameSystems;

namespace ProPair.Domain.Tests;

public class ForceDispositionTests
{
    [Theory]
    [InlineData("+ FORCE DISPOSITION: Reconnaissance", "Reconnaissance")]
    [InlineData("Force Dispositions: Disruption, Take and Hold\nDisposition chosen : Take and hold", "Take and Hold")]
    [InlineData("Tyranides\nDispositions des Forces : Perturbation", "Disruption")]
    [InlineData("Dark Angels\nReconnaissance\n1995/2000 pts", "Reconnaissance")]
    [InlineData("Force Dispositions: Disruption, Take and Hold", null)]
    [InlineData("Necrons\nStrike Force", null)]
    public void Reads_the_disposition(string list, string? expected) => Assert.Equal(expected, ForceDisposition.Of(list));
}
