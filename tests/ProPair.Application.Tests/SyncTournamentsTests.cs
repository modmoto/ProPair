using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Application.Tests;

public class SyncTournamentsTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);
    private readonly ScriptedSource _source = new();
    private readonly InMemoryStore _store = new();

    private SyncTournaments Sync() =>
        new(_source, new ImportTournament(_source, _store, new FixedClock()), new FixedClock());

    private const string EoS = "Empire of Sonnstahl\n400 - General\n";
    private const string OK = "Ogre Khans\n500 - Great Khan\n";

    [Fact]
    public async Task Upcoming_skips_closed_finished_and_leagues()
    {
        _source.Add("next", Today.AddDays(10), Today.AddDays(11), SourceStatus.Open);
        _source.Add("closed", Today.AddDays(10), Today.AddDays(11), SourceStatus.Closed);
        _source.Add("past", Today.AddDays(-3), Today.AddDays(-2), SourceStatus.Ongoing);
        _source.Add("league", Today.AddDays(-30), Today.AddDays(60), SourceStatus.Ongoing);
        _source.Add("single", Today.AddDays(5), Today.AddDays(5), SourceStatus.Open, team: false);

        var report = await Sync().UpcomingAsync();

        Assert.Equal(2, report.Synced);
        Assert.Equal(3, report.Skipped);
        Assert.Equal(["next", "single"], (await _store.ListAsync()).Select(t => t.ExternalId).Order());
    }

    [Fact]
    public async Task A_single_tournament_has_one_player_per_participant()
    {
        _source.Add("single", Today.AddDays(5), Today.AddDays(5), SourceStatus.Open, team: false);
        await Sync().OneAsync("single");
        var tournament = (await _store.FindByExternalIdAsync("single"))!;

        Assert.True(tournament.IsSingle);
        Assert.Null(tournament.TeamSize);
        Assert.All(tournament.Participants, p => Assert.False(Assert.Single(p.Roster).IsDummy));

        var own = tournament.Participants[0];
        var preparation = await TestPreparation.StartAsync(_store, tournament, own.Id);
        var status = PreparationStatus.Of(tournament, own, null,
            new Dictionary<ParticipantId, IReadOnlyCollection<CellKey>>());
        Assert.Equal(own.Roster[0].Id, tournament.SoloPlayer(own));
        Assert.DoesNotContain(status.ToDos, d => d.Kind == ToDoKind.PickPlayer);
        Assert.Equal(own.Id, preparation.Preparation.OwnParticipantId);
        Assert.Equal(own.Roster[0].Name, preparation.Captain.NewRecruitName);
        await new DeletePreparation(_store, _store, _store, _store, _store, _store, new FixedClock())
            .ExecuteAsync(preparation.Edit);
        Assert.Null(preparation.Captain.NewRecruitName);
    }

    [Fact]
    public async Task Backfill_takes_finished_tournaments_too()
    {
        _source.Add("past", Today.AddDays(-40), Today.AddDays(-39), SourceStatus.Closed);

        var report = await Sync().RangeAsync(Today.AddYears(-1), Today, includePast: true);

        Assert.Equal(1, report.Synced);
        var t = Assert.Single(await _store.ListAsync());
        Assert.Equal("empire-of-sonnstahl", t.Participants[0].Roster[0].ArmyId);
    }

    [Fact]
    public async Task Changed_list_resets_only_that_player()
    {
        _source.Add("t", Today.AddDays(10), Today.AddDays(11), SourceStatus.Open);
        await Sync().OneAsync("t");
        var before = (await _store.FindByExternalIdAsync("t"))!.Participants[0].Roster.Select(p => p.Id).ToList();

        _source.SetList("t", player: 0, OK);
        await Sync().OneAsync("t");

        var roster = (await _store.FindByExternalIdAsync("t"))!.Participants[0].Roster;
        Assert.NotEqual(before[0], roster[0].Id);
        Assert.Equal(new FixedClock().Now, roster[0].ListChangedAt);
        Assert.Equal("ogre-khans", roster[0].ArmyId);
        Assert.Equal(before[1], roster[1].Id);
        Assert.Null(roster[1].ListChangedAt);
    }

    [Fact]
    public async Task A_new_list_resets_ratings_only_for_the_opposing_team()
    {
        _source.Add("t", Today.AddDays(10), Today.AddDays(11), SourceStatus.Open);
        await Sync().OneAsync("t");
        var tournament = (await _store.FindByExternalIdAsync("t"))!;
        var (a, b) = (tournament.Participants[0], tournament.Participants[1]);
        var ours = await TestPreparation.StartAsync(_store, tournament, a.Id);
        var theirs = await TestPreparation.StartAsync(_store, tournament, b.Id);
        var (changed, other) = (a.Roster[0].Id, b.Roster[0].Id);
        var getMatrix = new GetMatrix(_store, _store, _store, new FixedClock());
        var rate = new SetRating(getMatrix, _store, new FixedClock());
        var note = new SetPlayerNote(_store, _store, new FixedClock());
        await rate.ExecuteAsync(ours.Edit, b.Slug, new CellKey(changed, other), "plus", "A");
        await rate.ExecuteAsync(theirs.Edit, a.Slug, new CellKey(other, changed), "minus", "B");
        await note.ExecuteAsync(ours.Edit, changed, "our own list", "A");
        var pairing = new PlayPairingMove(
            new GetPairing(getMatrix, _store, new DefaultPairingAdvisorProvider()), _store, _store.Recorder);
        await pairing.ExecuteAsync(ours.Edit, b.Slug, new DefendersMove(changed, other));

        _source.SetList("t", player: 0, OK); // a player of team A
        await Sync().OneAsync("t");
        var now = (await _store.FindByExternalIdAsync("t"))!.Participants[0].Roster[0].Id;

        // own team: everything is still there, also before the matrix is opened
        var overview = new GetPreparation(_store, _store, _store, new FixedClock());
        var own = await overview.ExecuteAsync(ours.Edit);
        Assert.Equal(1, own.Opponents.Single().Team.Rated);
        Assert.Equal("our own list", own.Preparation.PlayerNotes[now].Text);
        var matrix = (await getMatrix.ExecuteAsync(ours.Edit, b.Slug)).Matrix;
        Assert.Equal("plus", matrix.RatingAt(new CellKey(now, other)));
        var live = await new GetPairing(getMatrix, _store, new DefaultPairingAdvisorProvider()).ExecuteAsync(ours.Edit, b.Slug);
        Assert.Equal(new DefendersMove(now, other), Assert.Single(live.Session.Moves));

        // opposing team: the rating against the changed list is gone
        Assert.Equal(0, (await overview.ExecuteAsync(theirs.Edit)).Opponents.Single().Team.Rated);
        Assert.Empty((await getMatrix.ExecuteAsync(theirs.Edit, a.Slug)).Matrix.Cells);
    }

    [Fact]
    public async Task Hidden_lists_keep_the_last_rosters()
    {
        _source.Add("t", Today.AddDays(10), Today.AddDays(11), SourceStatus.Open);
        await Sync().OneAsync("t");
        var ids = (await _store.FindByExternalIdAsync("t"))!.Participants[0].Roster.Select(p => p.Id).ToList();

        _source.HideLists("t");
        await Sync().OneAsync("t");

        var t = (await _store.FindByExternalIdAsync("t"))!;
        Assert.False(t.ListsVisible);
        Assert.Equal(ids, t.Participants[0].Roster.Select(p => p.Id));
    }

    [Fact]
    public async Task Members_without_a_list_are_not_players()
    {
        _source.Add("t", Today.AddDays(10), Today.AddDays(11), SourceStatus.Open);
        // coaches first, more members than the largest team size
        _source.AddMembers("t", Member("Coach", ""), Member("Judge", ""),
            Member("A3", OK), Member("A4", OK), Member("A5", OK), Member("A6", OK), Member("A7", OK));

        await Sync().OneAsync("t");

        var t = (await _store.FindByExternalIdAsync("t"))!;
        Assert.Equal(["A3", "A4", "A5", "A6", "A7", "A0", "A1", "A2"], t.Participants[0].Roster.Select(p => p.Name));
        Assert.Equal(8, t.TeamSize!.Value.Value);
        Assert.Equal(5, t.Participants[1].Roster.Count(p => p.IsDummy));
    }

    [Fact]
    public async Task Update_request_goes_to_the_queue_but_not_for_demos()
    {
        var queue = new RecordingQueue();
        _source.Add("t", Today.AddDays(10), Today.AddDays(11), SourceStatus.Open);
        await Sync().OneAsync("t");
        var real = (await _store.FindByExternalIdAsync("t"))!;
        var demo = new Tournament(TournamentId.New(), "demo-x", "Demo", ProPair.Domain.GameSystems.GameSystem.NinthAge.Id, null, Today, []);
        await _store.SaveAsync(demo);

        var request = new RequestTournamentSync(_store, queue);
        await request.ExecuteAsync(real.Id);
        await Assert.ThrowsAsync<DomainException>(() => request.ExecuteAsync(demo.Id));

        Assert.Equal(["t"], queue.Requested);
    }

    private sealed class RecordingQueue : ISyncQueue
    {
        public List<string> Requested { get; } = [];
        public void RequestTournamentSync(string externalId) => Requested.Add(externalId);
        public void RequestUpcomingSync() => Requested.Add("*");
        public void RequestFullSync() => Requested.Add("full");
        public void RequestDatabaseReset() => Requested.Add("reset");
    }

    private static SourcePlayer Member(string name, string list) =>
        new(name, ProPair.Domain.GameSystems.ArmyDetector.Detect(list), list);

    /// <summary>Two teams of three; lists can be changed or hidden between syncs.</summary>
    private sealed class ScriptedSource : ITournamentSource
    {
        private readonly Dictionary<string, (SourceTournamentSummary Summary, SourceTournament Data)> _all = [];

        public void Add(string id, DateOnly start, DateOnly end, SourceStatus status, bool team = true)
        {
            var teams = new[] { "A", "B" }.Select(n => new SourceTeam(n,
                Enumerable.Range(0, 3).Select(i => Member($"{n}{i}", i == 0 ? EoS : OK)).ToList())).ToList();
            _all[id] = (new SourceTournamentSummary(id, id, start, end, status),
                new SourceTournament(id, id, null, null, team, ListsVisible: true, teams));
        }

        /// <summary>Puts more members in front of team A.</summary>
        public void AddMembers(string id, params SourcePlayer[] members)
        {
            var (summary, data) = _all[id];
            var first = data.Teams[0];
            _all[id] = (summary, data with { Teams = [first with { Players = [.. members, .. first.Players] }, .. data.Teams.Skip(1)] });
        }

        public void SetList(string id, int player, string list)
        {
            var (summary, data) = _all[id];
            var first = data.Teams[0];
            var players = first.Players.Select((p, i) => i == player ? Member(p.Name, list) : p).ToList();
            _all[id] = (summary, data with { Teams = [first with { Players = players }, .. data.Teams.Skip(1)] });
        }

        public void HideLists(string id)
        {
            var (summary, data) = _all[id];
            _all[id] = (summary, data with { ListsVisible = false, Teams = data.Teams.Select(t => t with { Players = [] }).ToList() });
        }

        public Task<IReadOnlyList<SourceTournamentSummary>> SearchAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SourceTournamentSummary>>(_all.Values.Select(v => v.Summary).ToList());

        public Task<SourceTournament?> GetAsync(string externalId, string? gameSystemId = null, CancellationToken ct = default) =>
            Task.FromResult(_all.TryGetValue(externalId, out var v) ? v.Data : null);
    }
}
