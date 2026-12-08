using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

public class StartPageTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new(); // 2026-11-27

    private GetStartPage Start => new(_store, _store, _store, _clock);

    private async Task<Tournament> TournamentAsync(string name, DateOnly start, bool lists = true)
    {
        Participant Team(string team) => new(ParticipantId.New(), team, !lists && team != "Us" ? [] :
            Enumerable.Range(0, 3).Select(i => new Player(PlayerId.New(), $"{team} {i}", "ogre-khans", "list")).ToList());
        var tournament = new Tournament(TournamentId.New(), name, name, "t9a", null, start,
            [Team("Us"), Team("Them")], start.AddDays(1));
        tournament.AssignSlug(Slug.From(name, "t"));
        await _store.SaveAsync(tournament);
        return tournament;
    }

    private async Task JoinAsync(User user, Tournament tournament) =>
        await new StartPreparation(_store, _store, _store, _store, _clock)
            .ExecuteAsync(tournament.Id, tournament.Participants[0].Id, user);

    private async Task<User> UserAsync() => await new SignInUser(_store).ExecuteAsync("sub", "Us 0");

    [Fact]
    public async Task Without_teams_the_page_is_empty()
    {
        var page = await Start.ExecuteAsync(await UserAsync());

        Assert.False(page.HasTeams);
        Assert.Null(page.Featured);
        Assert.Empty(page.ToDos);
    }

    [Fact]
    public async Task Features_the_soonest_tournament_with_work_and_lists_all_to_dos_by_date()
    {
        var user = await UserAsync();
        var later = await TournamentAsync("Later", new DateOnly(2027, 3, 1));
        var soonButHidden = await TournamentAsync("Hidden", new DateOnly(2026, 12, 1), lists: false);
        var soon = await TournamentAsync("Soon", new DateOnly(2026, 12, 10));
        var past = await TournamentAsync("Past", new DateOnly(2026, 5, 1));
        foreach (var t in new[] { later, soonButHidden, soon, past }) await JoinAsync(user, t);

        var page = await Start.ExecuteAsync(user);

        Assert.Equal("Soon", page.Featured!.Tournament.Name);
        Assert.False(page.Featured.IsPinned);
        Assert.Equal(13, page.Featured.DaysUntil);
        Assert.Equal(NextStepKind.Rate, page.Featured.Next.Kind);
        Assert.Equal("Them", page.Featured.Next.Opponent!.Name);
        Assert.Equal(["Hidden", "Soon", "Later"], page.ToDos.Select(t => t.Tournament.Name));
    }

    [Fact]
    public async Task A_pinned_tournament_wins_until_unpinned()
    {
        var user = await UserAsync();
        var soon = await TournamentAsync("Soon", new DateOnly(2026, 12, 10));
        var later = await TournamentAsync("Later", new DateOnly(2027, 3, 1));
        await JoinAsync(user, soon);
        await JoinAsync(user, later);
        var pin = new PinTournament(_store, _store);

        await pin.ExecuteAsync(user, later.Id);
        var pinned = await Start.ExecuteAsync(user);
        await pin.ExecuteAsync(user, null);

        Assert.Equal("Later", pinned.Featured!.Tournament.Name);
        Assert.True(pinned.Featured.IsPinned);
        Assert.Equal("Soon", (await Start.ExecuteAsync(user)).Featured!.Tournament.Name);
        await Assert.ThrowsAsync<NotFoundException>(() => pin.ExecuteAsync(user, TournamentId.New()));
    }

    [Fact]
    public async Task On_the_tournament_day_the_next_step_is_the_tournament()
    {
        var user = await UserAsync();
        await JoinAsync(user, await TournamentAsync("Today", new DateOnly(2026, 11, 26)));

        var featured = (await Start.ExecuteAsync(user)).Featured!;

        Assert.True(featured.Running);
        Assert.Equal(NextStepKind.OpenTournament, featured.Next.Kind);
    }
}
