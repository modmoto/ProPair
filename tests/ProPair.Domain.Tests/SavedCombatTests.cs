using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Tests;

public class SavedCombatTests
{
    private const string Ours = "Highborn Elves\n300 - 12x Knights\n680";
    private const string Theirs = "Empire of Sonnstahl\n150 - Marshal\n165 - 20x State Militia\n680";

    [Theory]
    [InlineData(12, 8, .8, null, false, CombatVerdict.Good)]
    [InlineData(12, 8, .5, null, false, CombatVerdict.Close)]
    [InlineData(12, 8, .2, null, false, CombatVerdict.Bad)]
    [InlineData(12, 8, .9, "Steadfast", false, CombatVerdict.Close)]
    [InlineData(8, 12, 0, null, false, CombatVerdict.Bad)]
    [InlineData(8, 8, 0, null, false, CombatVerdict.Close)]
    [InlineData(8, 12, 0, null, true, CombatVerdict.Good)]
    public void Verdict_is_told_from_our_side(double ours, double theirs, double breaks, string? holds, bool wiped,
        CombatVerdict expected) =>
        Assert.Equal(expected, new CombatSummary(ours, theirs, 4, 5, breaks, holds, wiped).Verdict);

    private static (Preparation, Player Own, Player Opponent) New()
    {
        var own = new Player(PlayerId.New(), "A", "highborn-elves", Ours);
        var opponent = new Player(PlayerId.New(), "B", "empire-of-sonnstahl", Theirs);
        var t = new Tournament(TournamentId.New(), "x", "Cup", "t9a", new TeamSize(3), null,
            [new Participant(ParticipantId.New(), "A", [own]), new Participant(ParticipantId.New(), "B", [opponent])]);
        return (Preparation.Start(Team.Create("A"), t, t.Participants[0].Id, DateTimeOffset.UnixEpoch, UserId.New()),
            own, opponent);
    }

    private static CombatUnit Unit(string list, int line, bool character = false) =>
        new(line, list.Split('\n')[line], "Unit", 10, character, null, null, null, true, []);

    private static SavedCombat Combat(Player own, Player opponent, CombatCase fight) => new(Guid.NewGuid(), opponent.Id,
        own.Id, fight, [Unit(Ours, 1)], [Unit(Theirs, 1, character: true), Unit(Theirs, 2)],
        new CombatSummary(12, 8, 4, 5, .8, null, false), "Simon", DateTimeOffset.UnixEpoch);

    [Fact]
    public void The_same_fight_replaces_the_old_one_and_every_case_stays()
    {
        var (prep, own, opponent) = New();

        prep.SaveCombat(Combat(own, opponent, CombatCase.WeCharge), Theirs, Ours);
        prep.SaveCombat(Combat(own, opponent, CombatCase.WeCharge), Theirs, Ours);
        prep.SaveCombat(Combat(own, opponent, CombatCase.TheyCharge), Theirs, Ours);

        var kept = prep.CombatsFor(opponent, [own]);
        Assert.Equal([CombatCase.WeCharge, CombatCase.TheyCharge], kept.Select(c => c.Case));
        Assert.Equal(2, kept[0].Anchor.Line);

        prep.RemoveCombat(opponent.Id, kept[0].Id);
        Assert.Single(prep.CombatsFor(opponent, [own]));
    }

    [Fact]
    public void A_changed_list_moves_the_entry_with_its_line_or_hides_it()
    {
        var (prep, own, opponent) = New();
        prep.SaveCombat(Combat(own, opponent, CombatCase.WeCharge), Theirs, Ours);

        var moved = opponent with { ListText = "Empire of Sonnstahl\nnew\n150 - Marshal\n165 - 20x State Militia" };
        Assert.Equal(3, Assert.Single(prep.CombatsFor(moved, [own])).Anchor.Line);
        Assert.Empty(prep.CombatsFor(opponent, [own with { ListText = "Highborn Elves\n300 - 10x Knights" }]));
    }

    [Fact]
    public void Rejects_a_line_that_does_not_match()
    {
        var (prep, own, opponent) = New();
        Assert.Throws<DomainException>(() =>
            prep.SaveCombat(Combat(own, opponent, CombatCase.WeCharge), "Empire of Sonnstahl\nx\ny", Ours));
    }
}
