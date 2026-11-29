using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class PreparationStatusTests
{
    private static Participant Team(string name, DateTimeOffset? changed = null) => new(ParticipantId.New(), name,
        Enumerable.Range(0, 3).Select(i => new Player(PlayerId.New(), $"{name}{i}", "x", "list",
            i == 0 ? changed : null)).ToList());

    private static Tournament Cup(params Participant[] teams) =>
        new(TournamentId.New(), "x", "Cup", "t9a", null, null, teams);

    private static Dictionary<ParticipantId, IReadOnlyCollection<CellKey>> Rated(Participant own, params (Participant Team, int Row, int Column)[] cells) =>
        cells.GroupBy(c => c.Team.Id).ToDictionary(g => g.Key,
            IReadOnlyCollection<CellKey> (g) => g.Select(c => new CellKey(own.Roster[c.Row].Id, c.Team.Roster[c.Column].Id)).ToList());

    [Fact]
    public void Counts_progress_and_the_opponents_left_in_my_row()
    {
        Participant us = Team("us"), a = Team("a"), b = Team("b");
        var rated = Rated(us, (a, 0, 0), (a, 0, 1), (a, 0, 2), (b, 1, 0));

        var status = PreparationStatus.Of(Cup(us, a, b), us, us.Roster[0].Id, AccessLevel.Edit, rated);

        Assert.Equal(new RatingProgress(4, 18), status.Team);
        Assert.Equal(new RatingProgress(3, 6), status.Mine);
        Assert.Equal(new ToDo(ToDoKind.Unrated, b.Id, 1), Assert.Single(status.ToDos));
    }

    [Fact]
    public void A_new_list_has_its_own_entry_until_rated()
    {
        Participant us = Team("us"), a = Team("a", DateTimeOffset.UnixEpoch);
        var me = us.Roster[0].Id;

        var open = PreparationStatus.Of(Cup(us, a), us, me, AccessLevel.Edit, Rated(us, (a, 0, 1), (a, 0, 2)));
        var done = PreparationStatus.Of(Cup(us, a), us, me, AccessLevel.Edit, Rated(us, (a, 0, 0), (a, 0, 1), (a, 0, 2)));

        Assert.Equal(new ToDo(ToDoKind.NewList, a.Id), Assert.Single(open.ToDos)); // not counted a second time
        Assert.Empty(done.ToDos);
    }

    [Fact]
    public void Without_a_player_one_is_asked_to_pick_and_still_told_about_new_lists()
    {
        Participant us = Team("us"), a = Team("a", DateTimeOffset.UnixEpoch);

        var status = PreparationStatus.Of(Cup(us, a), us, null, AccessLevel.Edit, Rated(us));

        Assert.Null(status.Mine);
        Assert.Equal([ToDoKind.PickPlayer, ToDoKind.NewList], status.ToDos.Select(t => t.Kind));
    }

    [Fact]
    public void Placeholders_need_no_rating_and_readers_have_nothing_to_do()
    {
        var us = Team("us");
        var dummies = new Participant(ParticipantId.New(), "d", [Player.Dummy(1), Player.Dummy(2), Player.Dummy(3)]);
        var a = Team("a");

        Assert.Empty(PreparationStatus.Of(Cup(us, dummies), us, us.Roster[0].Id, AccessLevel.Edit, Rated(us)).ToDos);
        Assert.Empty(PreparationStatus.Of(Cup(us, a), us, us.Roster[0].Id, AccessLevel.Read, Rated(us)).ToDos);
    }

    [Fact]
    public void Without_lists_there_is_only_the_information()
    {
        var us = Team("us");
        var hidden = new Participant(ParticipantId.New(), "h", []);

        var status = PreparationStatus.Of(Cup(us, hidden), us, us.Roster[0].Id, AccessLevel.Edit, Rated(us));

        var todo = Assert.Single(status.ToDos);
        Assert.Equal(ToDoKind.ListsHidden, todo.Kind);
        Assert.False(todo.IsActionable);
    }
}
