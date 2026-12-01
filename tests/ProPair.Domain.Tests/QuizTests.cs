using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Quiz;
using ProPair.Domain.Preparations;

namespace ProPair.Domain.Tests;

public class QuizSituationTests
{
    private static IReadOnlyList<QuizSituation> All => QuizSituations.All;

    [Fact]
    public void There_are_eighteen_situations_in_order()
    {
        Assert.Equal(18, All.Count);
        Assert.Equal(Enumerable.Range(0, 18), All.Select(s => s.Index));
    }

    [Fact]
    public void Every_situation_is_a_legal_undecided_state_of_an_eight_player_pairing()
    {
        foreach (var s in All)
        {
            Assert.Equal(64, s.Matrix.Length);
            Assert.All(s.Matrix, c => Assert.InRange(c - '0', 0, QuizSituation.Scale.Levels.Count - 1));
            Assert.Equal(8, s.Own.Count);
            Assert.Equal(8, s.Opponent.Count);
            Assert.Equal(8, s.Own.Select(p => p.Name).Distinct().Count());
            Assert.All(s.Own.Concat(s.Opponent), p => Assert.Contains(GameSystem.NinthAge.Armies, a => a.Id == p.ArmyId));
            var state = s.State; // replays the prior moves with the pairing rules: throws if one is illegal
            Assert.NotEqual(PairingStep.Done, state.Step);
            Assert.NotEmpty(s.Options());
        }
    }

    [Fact]
    public void The_frozen_picks_of_the_strategies_are_legal_options()
    {
        foreach (var s in All)
        {
            Assert.True(s.IsOption(s.SafePick), $"Safe in {s.Index}");
            Assert.True(s.IsOption(s.BestAveragePick), $"Best average in {s.Index}");
            Assert.True(s.IsOption(s.AvoidMinusPick), $"Avoid minus in {s.Index}");
            Assert.All(s.SafeTopPicks, p => Assert.True(s.IsOption(p)));
            Assert.Contains(s.SafeTopPicks, p => p.SequenceEqual(s.SafePick)); // the first option is one of the equally good ones
        }
    }

    [Fact]
    public void Rounds_come_one_after_the_other_each_with_three_defender_and_three_attacker_decisions()
    {
        Assert.Equal([1, 2, 3], All.Chunk(6).Select(c => c.Select(s => s.State.Round).Distinct().Single()));
        Assert.All(All.Chunk(3).Select((c, i) => (c, i)), block =>
            Assert.All(block.c, s => Assert.Equal(block.i % 2 == 0 ? PairingStep.Defenders : PairingStep.Attackers, s.State.Step)));
    }

    [Fact]
    public void Every_situation_is_numbered_within_its_round()
    {
        Assert.Equal(Enumerable.Range(0, 18).Select(i => i % 6 + 1), All.Select(s => s.Example));
        Assert.All(All, s => Assert.Equal(6, s.ExamplesInRound));
    }

    [Fact]
    public void The_set_mixes_ties_controls_and_disagreements()
    {
        Assert.Equal(3, All.Count(s => s.Tied));
        Assert.Equal(3, All.Count(s => !s.Tied && AllAgree(s)));
        Assert.Equal(12, All.Count(s => !s.Tied && !AllAgree(s)));
    }

    private static bool AllAgree(QuizSituation s) =>
        s.SafePick.SequenceEqual(s.BestAveragePick) && s.SafePick.SequenceEqual(s.AvoidMinusPick);

    [Fact]
    public void Options_depend_on_the_step()
    {
        var defender = All.First(s => s.State.Step == PairingStep.Defenders);
        Assert.Equal(defender.State.RemainingOwn.Count, defender.Options().Count);

        var attackers = All.First(s => s.State.Step == PairingStep.Attackers);
        var free = attackers.State.RemainingOwn.Count - 1;
        Assert.Equal(free * (free - 1) / 2, attackers.Options().Count);
        Assert.All(attackers.Options(), o => Assert.Equal(2, o.Count));
    }

    [Fact]
    public void Picks_must_be_distinct_options()
    {
        var attackers = All.First(s => s.State.Step == PairingStep.Attackers);
        var option = attackers.Options()[0];
        Assert.True(attackers.IsOption([option[1], option[0]])); // order does not matter
        Assert.False(attackers.IsOption([option[0], option[0]]));
        Assert.False(attackers.IsOption([option[0]]));
        Assert.False(attackers.IsOption([attackers.State.OwnDefender is { } d ? QuizSituation.Position(d) : -1, option[0]]));
    }
}

public class QuizInviteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static (QuizInvite Invite, QuizSituation First) NewInvite() => (QuizInvite.Create("Thomas", Now), QuizSituations.All[0]);

    [Fact]
    public void A_new_invite_has_a_name_a_token_and_no_answers()
    {
        var (invite, _) = NewInvite();
        Assert.Equal("Thomas", invite.Name);
        Assert.Equal(ShareToken.Length, invite.Token.Value.Length);
        Assert.Equal(0, invite.AnsweredCount);
        Assert.Equal(0, invite.NextUnanswered);
        Assert.False(invite.IsFinished);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void The_name_is_required(string? name) => Assert.Throws<DomainException>(() => QuizInvite.Create(name, Now));

    [Fact]
    public void The_name_is_trimmed_and_limited()
    {
        Assert.Equal("Thomas", QuizInvite.Create("  Thomas ", Now).Name);
        Assert.Throws<DomainException>(() => QuizInvite.Create(new string('x', QuizInvite.MaxNameLength + 1), Now));
    }

    [Fact]
    public void Tokens_differ() =>
        Assert.NotEqual(QuizInvite.Create("A", Now).Token, QuizInvite.Create("B", Now).Token);

    [Fact]
    public void An_answer_counts_and_moves_on_to_the_next_situation()
    {
        var (invite, first) = NewInvite();
        invite.Answer(0, first.Options()[0], Now);

        Assert.Equal(1, invite.AnsweredCount);
        Assert.Equal(1, invite.NextUnanswered);
    }

    [Fact]
    public void Answering_again_replaces_the_answer()
    {
        var (invite, first) = NewInvite();
        invite.Answer(0, first.Options()[0], Now);
        invite.Answer(0, first.Options()[1], Now.AddMinutes(1));

        var answer = Assert.Single(invite.Answers);
        Assert.Equal(first.Options()[1], answer.Picks);
        Assert.Equal(Now.AddMinutes(1), answer.AnsweredAt);
    }

    [Fact]
    public void Picks_are_stored_sorted()
    {
        var invite = QuizInvite.Create("Thomas", Now);
        var attackers = QuizSituations.All.First(s => s.State.Step == PairingStep.Attackers);
        var option = attackers.Options()[0];
        invite.Answer(attackers.Index, [option[1], option[0]], Now);

        Assert.Equal(option, invite.Answers.Single().Picks);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(18)]
    public void An_unknown_situation_is_refused(int index)
    {
        var (invite, first) = NewInvite();
        Assert.Throws<DomainException>(() => invite.Answer(index, first.Options()[0], Now));
    }

    [Fact]
    public void A_pick_that_is_no_option_is_refused()
    {
        var (invite, _) = NewInvite();
        Assert.Throws<DomainException>(() => invite.Answer(0, [99], Now));
        Assert.Throws<DomainException>(() => invite.Answer(0, [], Now));
        Assert.Equal(0, invite.AnsweredCount);
    }

    [Fact]
    public void The_progress_is_counted_per_round()
    {
        var invite = QuizInvite.Create("Thomas", Now);
        foreach (var index in new[] { 0, 1, 6 }) invite.Answer(index, QuizSituations.All[index].Options()[0], Now);

        Assert.Equal([new(1, 2, 6), new(2, 1, 6), new QuizRoundProgress(3, 0, 6)], invite.Rounds);
    }

    [Fact]
    public void Answers_to_an_earlier_set_of_situations_do_not_count()
    {
        var old = new QuizInvite(QuizInviteId.New(), ShareToken.New(), "Thomas", Now, [new QuizAnswer(0, [1], Now)],
            QuizSituations.Set - 1);

        Assert.Empty(old.Answers);
        Assert.Equal(0, old.NextUnanswered);
    }

    [Fact]
    public void Answering_all_finishes_the_quiz_and_a_gap_is_found()
    {
        var invite = QuizInvite.Create("Thomas", Now);
        foreach (var s in QuizSituations.All.Where(s => s.Index != 5)) invite.Answer(s.Index, s.Options()[0], Now);

        Assert.Equal(17, invite.AnsweredCount);
        Assert.Equal(5, invite.NextUnanswered);
        Assert.False(invite.IsFinished);

        invite.Answer(5, QuizSituations.All[5].Options()[0], Now);
        Assert.True(invite.IsFinished);
        Assert.Null(invite.NextUnanswered);
    }
}
