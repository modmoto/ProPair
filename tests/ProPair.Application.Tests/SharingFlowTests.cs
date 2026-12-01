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
    private CreateShareLink Create => new(_store, _store, _clock);
    private SearchPeople Search => new(_store, _store, _store, _clock);
    private SetMemberAccess SetMember => new(_store, _store, _store, _clock);

    private async Task<(TestPreparation Prep, User Me)> SetUpAsync()
    {
        var tournament = (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        return (prep, await new SignInUser(_store).ExecuteAsync("sub-me", "Simon"));
    }

    [Fact]
    public async Task A_new_link_works_until_it_is_revoked()
    {
        var (prep, _) = await SetUpAsync();
        var link = await Create.ExecuteAsync(prep.Edit, AccessLevel.Read, "Team chat");
        var theirs = prep.Edit with { Key = link.Token.Value };

        Assert.Equal(AccessLevel.Read, (await Overview.ExecuteAsync(theirs)).Access);
        var listed = (await Access.ExecuteAsync(prep.Edit)).Links.Single(l => l.Link.Id == link.Id);
        Assert.True(listed.CanRevoke);
        Assert.False(listed.IsCurrent);

        await new RevokeShareLink(_store, _store, _clock).ExecuteAsync(prep.Edit, link.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(theirs));
    }

    [Fact]
    public async Task Sharing_needs_edit_rights()
    {
        var (prep, _) = await SetUpAsync();

        await Assert.ThrowsAsync<ForbiddenException>(() => Access.ExecuteAsync(prep.Read));
        await Assert.ThrowsAsync<ForbiddenException>(() => Create.ExecuteAsync(prep.Read, AccessLevel.Read, null));
    }

    [Fact]
    public async Task People_are_found_by_three_letters_added_and_removed()
    {
        var (prep, me) = await SetUpAsync();
        var jonas = await new SignInUser(_store).ExecuteAsync("sub-j", "Jonas Fischer");
        var mine = prep.Edit with { Caller = me };

        Assert.Empty(await Search.ExecuteAsync(mine, "jo"));
        Assert.Equal(jonas.Id, Assert.Single(await Search.ExecuteAsync(mine, " fisch ")).Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => Search.ExecuteAsync(prep.Edit, "jonas")); // anonymous
        await Assert.ThrowsAsync<ForbiddenException>(() => SetMember.ExecuteAsync(prep.Edit, jonas.Id, AccessLevel.Read));
        await Assert.ThrowsAsync<NotFoundException>(() => SetMember.ExecuteAsync(mine, UserId.New(), AccessLevel.Read));

        await SetMember.ExecuteAsync(mine, jonas.Id, AccessLevel.Read);

        Assert.Empty(await Search.ExecuteAsync(mine, "jonas")); // already in
        var theirs = prep.Edit with { Key = null, Caller = jonas };
        Assert.Equal(AccessLevel.Read, (await Overview.ExecuteAsync(theirs)).Access);
        var access = await Access.ExecuteAsync(mine);
        Assert.Equal(["Jonas Fischer", "Simon"], access.Members.Select(m => m.Name));
        Assert.True(access.Members[0].CanRemove);
        Assert.True(access.Members[1].CanRemove); // oneself: the edit link still leads in
        Assert.True(access.CanAddPeople);

        await new RemoveMember(_store, _store, _clock).ExecuteAsync(mine, jonas.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => Overview.ExecuteAsync(theirs));
    }
}
