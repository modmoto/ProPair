using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Preparations;

namespace ProPair.Application.Tests;

public class DemoTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTournamentSource _source = new();
    private readonly FixedClock _clock = new();

    private OpenDemo Open => new(_source, _store, _store, _store, _store, _clock);
    private GetPreparation Overview => new(_store, _store, _store, _clock);

    private static PreparationRef At(DemoPreparation demo) => new(demo.Tournament.Slug, demo.Own.Slug, demo.Key);

    [Fact]
    public async Task Leads_into_one_shared_preparation_that_is_ready_to_try()
    {
        var first = await Open.ExecuteAsync();
        var second = await Open.ExecuteAsync();

        Assert.True(first.Tournament.IsDemo);
        Assert.Equal(first.Key, second.Key);
        Assert.Single(await _store.ListAsync());
        var view = await Overview.ExecuteAsync(At(first), first.Own.Roster[0].Id);
        Assert.Equal(AccessLevel.Edit, view.Access);
        Assert.All(view.Opponents, o => Assert.True(o.Team.Rated > 0));
        Assert.False(view.Opponents[0].Mine!.Value.IsComplete); // something left to rate
        Assert.NotEmpty(view.Preparation.PlayerNotes);
        Assert.NotEmpty(view.Preparation.ListMarks);
    }

    [Fact]
    public async Task Shows_Germany_against_all_nations_of_ETC_2026()
    {
        var demo = await Open.ExecuteAsync();

        Assert.Equal("Germany", demo.Own.Name);
        Assert.Equal(26, demo.Tournament.Participants.Count);
        Assert.All(demo.Tournament.Participants, p =>
        {
            Assert.Equal(8, p.Roster.Count);
            Assert.False(p.IsIncomplete);
            Assert.All(p.Roster, player =>
            {
                Assert.Contains(GameSystem.NinthAge.Armies, a => a.Id == player.ArmyId);
                Assert.NotEmpty(player.ListText);
                Assert.DoesNotContain('@', player.Name);
            });
        });
    }

    [Fact]
    public async Task Leaves_other_demo_preparations_alone()
    {
        var imported = (await new ImportTournament(_source, _store, _clock).ExecuteAsync("demo-etc-2026"))!;
        var mine = await TestPreparation.StartAsync(_store, imported, imported.Participants[0].Id);

        var demo = await Open.ExecuteAsync();

        Assert.NotEqual(imported.Id, demo.Tournament.Id);
        Assert.Equal(AccessLevel.None, mine.Preparation.AccessFor(demo.Key));
        Assert.Empty(await _store.ListAsync(mine.Preparation.Id));
    }

    [Fact]
    public async Task Visiting_signed_in_does_not_add_it_to_my_teams()
    {
        var demo = await Open.ExecuteAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub", "Visitor");

        await Overview.ExecuteAsync(At(demo) with { Caller = user });

        Assert.Empty(await new GetProfile(_store, _store).ExecuteAsync(user));
    }

    [Fact]
    public async Task Gets_a_new_link_when_the_last_edit_link_is_gone()
    {
        var demo = await Open.ExecuteAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub", "Visitor");
        var preparation = (await _store.ListByParticipantAsync(demo.Tournament.Id, demo.Own.Id)).Single();
        preparation.Join(user.Id, AccessLevel.Edit, _clock.Now);
        foreach (var link in preparation.Links.ToList())
            preparation.RevokeLink(link.Id, new Actor(user.Id, AccessLevel.Edit), null);

        var again = await Open.ExecuteAsync();

        Assert.NotEqual(demo.Key, again.Key);
        Assert.Equal(AccessLevel.Edit, (await Overview.ExecuteAsync(At(again))).Access);
    }
}
