using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing.Quiz;

namespace ProPair.Application.Tests;

public class QuizFlowTests
{
    private readonly InMemoryStore _store = new();
    private readonly FixedClock _clock = new();

    private CreateQuizInvite Create => new(_store, _clock);
    private ListQuizInvites List => new(_store);
    private GetQuiz Get => new(_store);
    private AnswerQuiz Answer => new(_store, _clock);

    private static IReadOnlyList<int> FirstOption(int index) => QuizSituations.All[index].Options()[0];

    [Fact]
    public async Task Create_answer_resume_export_and_delete()
    {
        var thomas = await Create.ExecuteAsync("Thomas");
        var list = (await List.ExecuteAsync()).Invites;
        Assert.Equal("Thomas", Assert.Single(list).Name);
        Assert.Equal(0, list[0].AnsweredCount);

        // the person answers three situations and leaves
        for (var i = 0; i < 3; i++) await Answer.ExecuteAsync(thomas.Token.Value, i, FirstOption(i));
        Assert.Equal(3, (await List.ExecuteAsync()).Invites.Single().AnsweredCount);

        // opens the link again: the answers are there, the next situation is the fourth
        var again = await Get.ExecuteAsync(thomas.Token.Value);
        Assert.Equal(3, again.AnsweredCount);
        Assert.Equal(3, again.NextUnanswered);
        Assert.Equal(FirstOption(1), again.Answers.Single(a => a.Index == 1).Picks);

        for (var i = 3; i < QuizSituations.All.Count; i++) await Answer.ExecuteAsync(thomas.Token.Value, i, FirstOption(i));
        Assert.True((await Get.ExecuteAsync(thomas.Token.Value)).IsFinished);

        var export = await new ExportQuiz(_store).ExecuteAsync();
        Assert.Equal(QuizSituations.All.Count, Assert.Single(export).Answers.Count);

        await new DeleteQuizInvite(_store).ExecuteAsync(thomas.Id);
        Assert.Empty((await List.ExecuteAsync()).Invites);
        await Assert.ThrowsAsync<NotFoundException>(() => Get.ExecuteAsync(thomas.Token.Value));
    }

    [Fact]
    public async Task Answering_a_situation_again_changes_the_answer_but_not_the_progress()
    {
        var invite = await Create.ExecuteAsync("Thomas");
        var options = QuizSituations.All[0].Options();
        await Answer.ExecuteAsync(invite.Token.Value, 0, options[0]);
        await Answer.ExecuteAsync(invite.Token.Value, 0, options[1]);

        var quiz = await Get.ExecuteAsync(invite.Token.Value);
        Assert.Equal(1, quiz.AnsweredCount);
        Assert.Equal(options[1], quiz.Answers.Single().Picks);
    }

    [Fact]
    public async Task Every_link_has_its_own_answers()
    {
        var thomas = await Create.ExecuteAsync("Thomas");
        var anna = await Create.ExecuteAsync("Anna");
        await Answer.ExecuteAsync(thomas.Token.Value, 0, FirstOption(0));

        Assert.NotEqual(thomas.Token, anna.Token);
        Assert.Equal(0, (await Get.ExecuteAsync(anna.Token.Value)).AnsweredCount);
    }

    [Fact]
    public async Task A_wrong_token_finds_nothing()
    {
        await Create.ExecuteAsync("Thomas");

        await Assert.ThrowsAsync<NotFoundException>(() => Get.ExecuteAsync("0000000000"));
        await Assert.ThrowsAsync<NotFoundException>(() => Answer.ExecuteAsync("0000000000", 0, FirstOption(0)));
    }

    [Fact]
    public async Task The_token_is_found_in_any_case()
    {
        var invite = await Create.ExecuteAsync("Thomas");

        Assert.Equal(invite.Id, (await Get.ExecuteAsync(" " + invite.Token.Value.ToUpperInvariant() + " ")).Id);
    }

    [Fact]
    public async Task An_illegal_answer_is_refused_and_not_saved()
    {
        var invite = await Create.ExecuteAsync("Thomas");

        await Assert.ThrowsAsync<DomainException>(() => Answer.ExecuteAsync(invite.Token.Value, 0, [42]));
        await Assert.ThrowsAsync<DomainException>(() => Answer.ExecuteAsync(invite.Token.Value, 99, FirstOption(0)));
        Assert.Equal(0, (await Get.ExecuteAsync(invite.Token.Value)).AnsweredCount);
    }

    [Fact]
    public async Task Deleting_an_unknown_link_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => new DeleteQuizInvite(_store).ExecuteAsync(QuizInviteId.New()));
    }

    [Fact]
    public async Task A_link_needs_a_name()
    {
        await Assert.ThrowsAsync<DomainException>(() => Create.ExecuteAsync(" "));
        Assert.Empty((await List.ExecuteAsync()).Invites);
    }

    [Fact]
    public async Task The_overview_counts_finished_started_and_untouched_links()
    {
        var done = await Create.ExecuteAsync("Done");
        var started = await Create.ExecuteAsync("Started");
        await Create.ExecuteAsync("Fresh");
        for (var i = 0; i < QuizSituations.All.Count; i++) await Answer.ExecuteAsync(done.Token.Value, i, FirstOption(i));
        await Answer.ExecuteAsync(started.Token.Value, 0, FirstOption(0));

        var overview = await List.ExecuteAsync();

        Assert.Equal((1, 1, 1), (overview.Finished, overview.Started, overview.NotStarted));
        Assert.Equal(["Done", "Started", "Fresh"], overview.Invites.Select(i => i.Name));
    }
}
