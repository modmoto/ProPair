using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

/// <summary>A started preparation with an invite link: the way in of its admin and the one of a guest.</summary>
internal sealed record TestPreparation(Preparation Preparation, PreparationRef Edit, PreparationRef Guest, User Captain)
{
    public static async Task<TestPreparation> StartAsync(InMemoryStore store, Tournament tournament, ParticipantId own)
    {
        var clock = new FixedClock();
        var captain = await new SignInUser(store).ExecuteAsync($"captain-{Guid.NewGuid()}", "Captain");
        var started = await new StartPreparation(store, store, store, store, clock).ExecuteAsync(tournament.Id, own, captain);
        var link = started.Preparation.CreateInvite(new Actor(captain.Id, AccessLevel.Admin), clock.Now);
        await store.SaveAsync(started.Preparation);
        var guest = new PreparationRef(tournament.Slug, started.Own.Slug, link.Token.Value);
        return new TestPreparation(started.Preparation, guest with { Caller = captain }, guest, captain);
    }
}
