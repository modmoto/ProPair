using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

public class SharingFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new();

    private GetPreparation Overview => new(_store, _store, _store, _clock);
    private GetAccess Access => new(_store, _store, _store, _clock);
    private CreateInviteLink Create => new(_store, _store, _clock);
    private SearchPeople Search => new(_store, _store, _store, _clock);
    private SetMemberAccess SetMember => new(_store, _store, _store, _clock);
    private RemoveMember Remove => new(_store, _store, _clock);

    private async Task<(TestPreparation Prep, User Other)> SetUpAsync()
    {
        var tournament = (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        return (prep, await new SignInUser(_store).ExecuteAsync("sub-j", "Jonas Fischer"));
    }

    [Fact]
    public async Task A_reset_link_replaces_the_old_one()
    {
        var (prep, _) = await SetUpAsync();

        var link = await Create.ExecuteAsync(prep.Edit);

        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(prep.Guest));
        var theirs = prep.Guest with { Key = link.Token.Value };
        Assert.Equal(AccessLevel.Guest, (await Overview.ExecuteAsync(theirs)).Access);
        Assert.Equal(link, (await Access.ExecuteAsync(prep.Edit)).Invite);
    }

    [Fact]
    public async Task An_expired_link_opens_nothing_and_is_shown_as_such()
    {
        var (prep, _) = await SetUpAsync();
        await new SetInviteExpiry(_store, _store, _clock).ExecuteAsync(prep.Edit, TimeSpan.FromDays(1));
        Assert.False((await Access.ExecuteAsync(prep.Edit)).IsExpired);

        _clock.Now = _clock.Now.AddDays(2);

        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(prep.Guest));
        Assert.True((await Access.ExecuteAsync(prep.Edit with { Key = null })).IsExpired);
    }

    [Fact]
    public async Task Managing_access_takes_an_admin()
    {
        var (prep, jonas) = await SetUpAsync();
        prep.Preparation.Join(jonas.Id, _clock.Now);

        foreach (var at in new[] { prep.Guest, prep.Edit with { Caller = jonas } })
        {
            await Assert.ThrowsAsync<ForbiddenException>(() => Access.ExecuteAsync(at));
            await Assert.ThrowsAsync<ForbiddenException>(() => Create.ExecuteAsync(at));
            await Assert.ThrowsAsync<ForbiddenException>(() => Search.ExecuteAsync(at, "capt"));
            await Assert.ThrowsAsync<ForbiddenException>(() => SetMember.ExecuteAsync(at, jonas.Id, true));
            await Assert.ThrowsAsync<ForbiddenException>(() => Remove.ExecuteAsync(at, prep.Captain.Id));
        }

        await Remove.ExecuteAsync(prep.Edit with { Caller = jonas }, jonas.Id); // leaving is everybody's right
        Assert.Single(prep.Preparation.Members);
    }

    [Fact]
    public async Task People_are_found_by_three_letters_added_made_admin_and_removed()
    {
        var (prep, jonas) = await SetUpAsync();
        var mine = prep.Edit with { Key = null };

        Assert.Empty(await Search.ExecuteAsync(mine, "jo"));
        Assert.Equal(jonas.Id, Assert.Single(await Search.ExecuteAsync(mine, " fisch ")).Id);
        await Assert.ThrowsAsync<NotFoundException>(() => SetMember.ExecuteAsync(mine, UserId.New(), false));

        await SetMember.ExecuteAsync(mine, jonas.Id, false);

        Assert.Empty(await Search.ExecuteAsync(mine, "jonas")); // already in
        var theirs = prep.Edit with { Key = null, Caller = jonas };
        Assert.Equal(AccessLevel.Member, (await Overview.ExecuteAsync(theirs)).Access);

        await SetMember.ExecuteAsync(mine, jonas.Id, true);

        var access = await Access.ExecuteAsync(theirs);
        Assert.Equal(["Captain", "Jonas Fischer"], access.Members.Select(m => m.Name));
        Assert.All(access.Members, m => Assert.True(m is { IsAdmin: true, CanRemove: true }));

        await Remove.ExecuteAsync(theirs, prep.Captain.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(mine));
    }
}
