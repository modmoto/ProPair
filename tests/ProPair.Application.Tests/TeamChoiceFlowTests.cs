using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

/// <summary>"That's us" and taking it back.</summary>
public class TeamChoiceFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new();

    private StartPreparation Start => new(_store, _store, _store, _clock);
    private TakeBackPreparation TakeBack => new(_store, _store, _store, _store, _store, _store, _clock);
    private GetPreparation Overview => new(_store, _store, _store, _clock);
    private GetMatrix Matrices => new(_store, _store, _store, _clock);

    private async Task<Tournament> TournamentAsync() =>
        (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;

    [Fact]
    public async Task Taking_it_back_removes_everything_and_frees_the_team()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var opp = tournament.Participants[1];
        var prep = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var cell = new CellKey(own.Roster[0].Id, opp.Roster[0].Id);
        await new SetRating(Matrices, _store, _clock).ExecuteAsync(prep.Edit, opp.Slug, cell, "plus", "Simon");
        var exit = (await Overview.ExecuteAsync(prep.Edit)).Exit;
        Assert.True(exit is { CanTakeBack: true, CanLeave: true });
        await Assert.ThrowsAsync<DomainException>(() => TakeBack.ExecuteAsync(prep.Read));

        await TakeBack.ExecuteAsync(prep.Edit);

        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(prep.Edit));
        Assert.Empty(await _store.ListAsync(prep.Preparation.Id));
        await Start.ExecuteAsync(tournament.Id, own.Id); // free again
    }

    [Fact]
    public async Task Signed_in_one_prepares_one_team_per_tournament()
    {
        var tournament = await TournamentAsync();
        var user = await new SignInUser(_store).ExecuteAsync("sub-1", "Simon");
        var first = await Start.ExecuteAsync(tournament.Id, tournament.Participants[0].Id, user);
        var at = new PreparationRef(tournament.Slug, first.Own.Slug, null, user);

        var second = await Assert.ThrowsAsync<ConflictException>(
            () => Start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user));
        Assert.Equal(StartPreparation.AlreadyInATeam, second.Message);
        Assert.Empty(first.Preparation.Links);
        var exit = (await Overview.ExecuteAsync(at)).Exit;
        Assert.True(exit is { CanTakeBack: true, CanLeave: false }); // leaving would strand the preparation

        await TakeBack.ExecuteAsync(at);

        await Start.ExecuteAsync(tournament.Id, tournament.Participants[1].Id, user);
    }

    [Fact]
    public async Task With_others_in_the_team_one_leaves_instead()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var signIn = new SignInUser(_store);
        var first = await signIn.ExecuteAsync("sub-1", "A");
        var second = await signIn.ExecuteAsync("sub-2", "B");
        await Overview.ExecuteAsync(prep.Edit with { Caller = first });
        await Overview.ExecuteAsync(prep.Edit with { Caller = second });

        var exit = (await Overview.ExecuteAsync(prep.Edit with { Caller = first })).Exit;

        Assert.True(exit is { CanTakeBack: false, CanLeave: true });
        await Assert.ThrowsAsync<DomainException>(() => TakeBack.ExecuteAsync(prep.Edit with { Caller = first }));
    }

    [Fact]
    public async Task The_demo_cannot_be_taken_back()
    {
        var demo = await new OpenDemo(new FakeTournamentSource(), _store, _store, _store, _store, _clock).ExecuteAsync();
        var at = new PreparationRef(demo.Tournament.Slug, demo.Own.Slug, demo.Key);

        Assert.True((await Overview.ExecuteAsync(at)).Exit is { CanTakeBack: false, CanLeave: false });
        await Assert.ThrowsAsync<ForbiddenException>(() => TakeBack.ExecuteAsync(at));
    }
}
