using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

public class DemoTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTournamentSource _source = new();
    private readonly FixedClock _clock = new();

    private OpenDemo Open => new(_source, _store, _clock);
    private DemoSeed Seed => new(_store, _store, _store, _clock);
    private OpenDemoTeam OpenTeam => new(Open, Seed);
    private DeletePreparation Delete => new(_store, _store, _store, _store, _store, _store, _clock);
    private ResetDemo Reset => new(_store, _store, Delete, Seed);
    private GetPreparation Overview => new(_store, _store, _store, _clock);
    private SetRating Rate => new(new GetMatrix(_store, _store, _store, _clock), _store, _clock);

    /// <summary>The plain address: the demo needs neither a link token nor an account.</summary>
    private static PreparationRef At(DemoPreparation demo) => new(demo.Tournament.Slug, demo.Own.Slug, null);

    private async Task<DemoPreparation> GermanyAsync() =>
        await OpenTeam.ExecuteAsync((await Open.ExecuteAsync()).Participants[0].Id);

    [Fact]
    public async Task Opening_the_demo_leads_to_one_tournament_without_picking_a_team()
    {
        var first = await Open.ExecuteAsync();
        var second = await Open.ExecuteAsync();

        Assert.True(first.IsShowcase);
        Assert.Equal(first.Id, second.Id);
        Assert.Single(await _store.ListAsync());
        Assert.All(await PreparationsAsync(first), Assert.Empty);
    }

    [Fact]
    public async Task The_singles_demo_is_a_tournament_of_its_own()
    {
        var teams = await Open.ExecuteAsync();
        var singles = await Open.SinglesAsync();

        Assert.True(singles is { IsShowcase: true, IsSingle: true });
        Assert.NotEqual(teams.Id, singles.Id);

        var demo = await OpenTeam.ExecuteAsync(singles.Participants[0].Id);
        var view = await Overview.ExecuteAsync(At(demo));
        Assert.Equal(singles.Id, view.Tournament.Id);
        Assert.Contains(view.Opponents, o => o.Rating is null);
        Assert.Contains(view.Opponents, o => o.Rating is not null);

        await Reset.ExecuteAsync();
        Assert.Equal(singles.Id, (await Overview.ExecuteAsync(At(demo))).Tournament.Id);
    }

    [Fact]
    public async Task Picking_a_team_leads_into_its_shared_preparation_where_everybody_is_admin()
    {
        var demo = await GermanyAsync();
        await GermanyAsync();

        Assert.Single((await PreparationsAsync(demo.Tournament))[0]);
        var view = await Overview.ExecuteAsync(At(demo), demo.Own.Roster[0].Id);
        Assert.Equal(AccessLevel.Admin, view.Access);
        Assert.All(view.Opponents, o => Assert.True(o.Team.Rated > 0));
        Assert.False(view.Opponents[0].Mine!.Value.IsComplete); // something left to rate
        Assert.All(view.Preparation.PlayerNotes.Values, note => Assert.Equal("Demo-User", note.Author));
        Assert.NotEmpty(view.Preparation.ListMarks);
    }

    [Fact]
    public async Task Every_team_can_be_picked()
    {
        var tournament = await Open.ExecuteAsync();

        var other = await OpenTeam.ExecuteAsync(tournament.Participants[1].Id);

        var view = await Overview.ExecuteAsync(At(other));
        Assert.Equal("Austria", view.Own.Name);
        Assert.Equal(25, view.Opponents.Count);
        // the demo note is on an opponent's list, never on an own one
        Assert.DoesNotContain(view.Preparation.PlayerNotes.Keys, id => other.Own.Roster.Any(p => p.Id == id));
    }

    [Fact]
    public async Task Shows_all_nations_of_ETC_2026()
    {
        var tournament = await Open.ExecuteAsync();

        Assert.Equal("Germany", tournament.Participants[0].Name);
        Assert.Equal(26, tournament.Participants.Count);
        Assert.All(tournament.Participants, p =>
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

        var demo = await GermanyAsync();
        await Reset.ExecuteAsync();

        Assert.NotEqual(imported.Id, demo.Tournament.Id);
        Assert.NotNull(await _store.GetAsync(mine.Preparation.Id));
        Assert.Empty(await _store.ListAsync(mine.Preparation.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(
            new PreparationRef(imported.Slug, imported.Participants[0].Slug, null)));
    }

    [Fact]
    public async Task Visiting_signed_in_does_not_add_it_to_my_teams()
    {
        var demo = await GermanyAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub", "Visitor");

        await Overview.ExecuteAsync(At(demo) with { Caller = user });

        Assert.Empty(await new GetProfile(_store, _store).ExecuteAsync(user));
    }

    [Fact]
    public async Task Everybody_manages_the_demo_and_stays_in_after_resetting_the_link()
    {
        var demo = await GermanyAsync();

        await new CreateInviteLink(_store, _store, _clock).ExecuteAsync(At(demo), TimeSpan.FromDays(1));
        _clock.Now = _clock.Now.AddDays(2); // the link has expired

        Assert.Equal(AccessLevel.Admin, (await Overview.ExecuteAsync(At(demo))).Access);
    }

    [Fact]
    public async Task Resetting_gives_every_opened_team_a_fresh_preparation_at_the_same_address()
    {
        var demo = await GermanyAsync();
        var before = await Overview.ExecuteAsync(At(demo));
        var opponent = before.Opponents[0].Participant; // the one left half open
        var open = new CellKey(demo.Own.Roster[0].Id, opponent.Roster[^1].Id);
        await Rate.ExecuteAsync(At(demo), opponent.Slug, open, "plus", "Visitor");
        var user = await new SignInUser(_store).ExecuteAsync("sub", "Visitor");
        await new SetMemberAccess(_store, _store, _store, _clock).ExecuteAsync(At(demo), user.Id, isAdmin: true);

        await Reset.ExecuteAsync();

        var after = await Overview.ExecuteAsync(At(demo));
        Assert.NotEqual(before.Preparation.Id, after.Preparation.Id);
        Assert.Equal(before.Team, after.Team);
        Assert.Empty(after.Preparation.Members);
        Assert.Empty(await _store.ListAsync(before.Preparation.Id));
        Assert.Equal([1, .. Enumerable.Repeat(0, 25)], (await PreparationsAsync(demo.Tournament)).Select(p => p.Count));
    }

    [Fact]
    public async Task Resetting_before_anybody_came_does_nothing()
    {
        await Reset.ExecuteAsync();

        Assert.Empty(await _store.ListAsync());
    }

    /// <summary>The copies per team, in tournament order.</summary>
    private async Task<List<IReadOnlyList<Preparation>>> PreparationsAsync(Tournament tournament)
    {
        var all = new List<IReadOnlyList<Preparation>>();
        foreach (var team in tournament.Participants)
            all.Add(await _store.ListByParticipantAsync(tournament.Id, team.Id));
        return all;
    }
}
