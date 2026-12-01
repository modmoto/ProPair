using ProPair.Adapters.NewRecruit.Fake;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

public class LoginFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new();

    private SignInUser SignIn => new(_store);
    private GetMatrix GetMatrix => new(_store, _store, _store, _clock);
    private GetPreparation GetPreparation => new(_store, _store, _store, _clock);
    private GetProfile Profile => new(_store, _store);

    private async Task<Tournament> TournamentAsync() =>
        (await new ImportTournament(new FakeTournamentSource(), _store, _clock).ExecuteAsync("demo-trio-2026"))!;

    [Fact]
    public async Task Signing_in_creates_the_user_once_and_follows_the_name()
    {
        var first = await SignIn.ExecuteAsync("sub-1", "Simon");
        var again = await SignIn.ExecuteAsync("sub-1", "Simon H.");

        Assert.Equal(first.Id, again.Id);
        Assert.Equal("Simon H.", again.DisplayName);
    }

    [Fact]
    public async Task Whoever_starts_signed_in_gets_in_without_a_link()
    {
        var tournament = await TournamentAsync();
        var user = await SignIn.ExecuteAsync("sub-1", "Simon");
        var started = await new StartPreparation(_store, _store, _store, _clock)
            .ExecuteAsync(tournament.Id, tournament.Participants[0].Id, user);
        var plain = new PreparationRef(tournament.Slug, started.Own.Slug, null, user);

        Assert.Equal(AccessLevel.Edit, (await GetPreparation.ExecuteAsync(plain)).Access);
        Assert.Equal(user.Id, started.Preparation.CreatedBy);
        var team = Assert.Single(await Profile.ExecuteAsync(user));
        Assert.Equal(started.Own.Id, team.Own.Id);
        Assert.False(team.CanLeave); // the only member who can edit

        var stranger = await SignIn.ExecuteAsync("sub-2", "Eve");
        await Assert.ThrowsAsync<ForbiddenException>(() => GetPreparation.ExecuteAsync(plain with { Caller = stranger }));
    }

    [Fact]
    public async Task Opening_a_link_signed_in_joins_with_its_rights_and_only_upgrades()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var user = await SignIn.ExecuteAsync("sub-1", "Simon");
        var plain = prep.Edit with { Key = null, Caller = user };

        await GetPreparation.ExecuteAsync(prep.Read with { Caller = user });
        Assert.Equal(AccessLevel.Read, (await GetPreparation.ExecuteAsync(plain)).Access);

        await GetPreparation.ExecuteAsync(prep.Edit with { Caller = user });
        Assert.Equal(AccessLevel.Edit, (await GetPreparation.ExecuteAsync(plain)).Access);

        // a read link afterwards takes nothing away
        Assert.Equal(AccessLevel.Edit, (await GetPreparation.ExecuteAsync(prep.Read with { Caller = user })).Access);
        Assert.Single(prep.Preparation.Members);
        Assert.Null(prep.Preparation.CreatedBy);
    }

    [Fact]
    public async Task Signed_in_changes_carry_the_display_name_whatever_the_device_sends()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var opp = tournament.Participants[1];
        var user = await SignIn.ExecuteAsync("sub-1", "Simon");
        var at = prep.Edit with { Caller = user };
        var cell = new CellKey(tournament.Participants[0].Roster[0].Id, opp.Roster[0].Id);

        await new SetRating(GetMatrix, _store, _clock).ExecuteAsync(at, opp.Slug, cell, "plus", "Somebody else");
        await new SetCellNote(GetMatrix, _store, _clock).ExecuteAsync(at, opp.Slug, cell, "note", "");
        await new SetPlayerNote(_store, _store, _clock).ExecuteAsync(at, opp.Roster[0].Id, "note", "Somebody else");

        var view = await GetMatrix.ExecuteAsync(at, opp.Slug);
        Assert.Equal("Simon", Assert.Single(view.Matrix.History).Author);
        Assert.Equal("Simon", view.Matrix.NoteAt(cell)!.Author);
        Assert.Equal("Simon", view.Preparation.PlayerNotes[opp.Roster[0].Id].Author);
        Assert.Equal("Simon", view.Caller!.Name);
    }

    [Fact]
    public async Task Who_am_i_is_stored_for_the_user_and_drives_the_progress()
    {
        var tournament = await TournamentAsync();
        var own = tournament.Participants[0];
        var prep = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var user = await SignIn.ExecuteAsync("sub-1", "Nobody in the roster");
        var at = prep.Edit with { Caller = user };
        var mine = new SetMyPlayer(_store, _store, _store, _clock);

        var before = await GetPreparation.ExecuteAsync(at);
        Assert.Null(before.Caller!.Player);
        Assert.Null(before.Opponents[0].Mine);

        await mine.ExecuteAsync(at, own.Roster[1].Id);
        // the stored link wins over what the device says
        var after = await GetPreparation.ExecuteAsync(at, me: own.Roster[0].Id);
        Assert.Equal(own.Roster[1].Id, after.Caller!.Player);
        Assert.NotNull(after.Opponents[0].Mine);
        Assert.Equal(own.Roster[1].Name, Assert.Single(await Profile.ExecuteAsync(user)).Player!.Name);

        await Assert.ThrowsAsync<DomainException>(() => mine.ExecuteAsync(at, tournament.Participants[1].Roster[0].Id));
        await Assert.ThrowsAsync<ForbiddenException>(() => mine.ExecuteAsync(prep.Edit, own.Roster[0].Id));
    }

    [Fact]
    public async Task Leaving_removes_the_team_but_never_strands_the_preparation()
    {
        var tournament = await TournamentAsync();
        var prep = await TestPreparation.StartAsync(_store, tournament, tournament.Participants[0].Id);
        var first = await SignIn.ExecuteAsync("sub-1", "A");
        var second = await SignIn.ExecuteAsync("sub-2", "B");
        await GetPreparation.ExecuteAsync(prep.Edit with { Caller = first });
        var leave = new LeaveTeam(_store, _store);

        await Assert.ThrowsAsync<NotFoundException>(() => leave.ExecuteAsync(second, prep.Preparation.Id));
        await leave.ExecuteAsync(first, prep.Preparation.Id); // the edit link still leads in
        Assert.Empty(await Profile.ExecuteAsync(first));

        await GetPreparation.ExecuteAsync(prep.Edit with { Caller = second });
        var link = prep.Preparation.Links.Single(l => l.Level == AccessLevel.Edit);
        prep.Preparation.RevokeLink(link.Id, new Actor(second.Id, AccessLevel.Edit), null);
        await _store.SaveAsync(prep.Preparation);

        await Assert.ThrowsAsync<DomainException>(() => leave.ExecuteAsync(second, prep.Preparation.Id));
        Assert.Single(await Profile.ExecuteAsync(second));
    }
}
