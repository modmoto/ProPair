using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

/// <summary>A started preparation with the two ways in, as the links would give them.</summary>
internal sealed record TestPreparation(Preparation Preparation, PreparationRef Edit, PreparationRef Read)
{
    public static async Task<TestPreparation> StartAsync(InMemoryStore store, Tournament tournament, ParticipantId own)
    {
        var started = await new StartPreparation(store, store, store, new FixedClock()).ExecuteAsync(tournament.Id, own);
        var at = new PreparationRef(tournament.Slug, started.Own.Slug, null);
        return new TestPreparation(started.Preparation, at with { Key = started.Preparation.EditToken.Value },
            at with { Key = started.Preparation.ReadToken.Value });
    }
}
