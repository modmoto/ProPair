using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing.Quiz;
using ProPair.Domain.Preparations;

namespace ProPair.Application.UseCases;

// The captain quiz: strong pairing captains answer 20 fixed situations, to learn how they decide. Not part of the normal
// workflow. The admin creates one link per person; the person needs no sign-in, the token is the key. Admin use cases
// are guarded by the admin policy at the endpoint.

/// <summary>Admin: a new link for one person.</summary>
public sealed class CreateQuizInvite(IQuizInviteRepository invites, IClock clock)
{
    public async Task<QuizInvite> ExecuteAsync(string? name, CancellationToken ct = default)
    {
        var invite = QuizInvite.Create(name, clock.Now);
        await invites.SaveAsync(invite, ct);
        return invite;
    }
}

/// <summary>All links, oldest first, and how many are finished, started and untouched.</summary>
public sealed record QuizInviteOverview(IReadOnlyList<QuizInvite> Invites, int Finished, int Started, int NotStarted);

/// <summary>Admin: all links with their progress.</summary>
public sealed class ListQuizInvites(IQuizInviteRepository invites)
{
    public async Task<QuizInviteOverview> ExecuteAsync(CancellationToken ct = default)
    {
        var all = await invites.ListInvitesAsync(ct);
        return new QuizInviteOverview(all, all.Count(i => i.IsFinished), all.Count(i => i.AnsweredCount > 0 && !i.IsFinished),
            all.Count(i => i.AnsweredCount == 0));
    }
}

/// <summary>Admin: takes the link away together with the answers.</summary>
public sealed class DeleteQuizInvite(IQuizInviteRepository invites)
{
    public async Task ExecuteAsync(QuizInviteId id, CancellationToken ct = default)
    {
        if (await invites.GetAsync(id, ct) is null) throw new NotFoundException("Quiz link");
        await invites.DeleteAsync(id, ct);
    }
}

/// <summary>Admin: every link with its answers; the situations (frozen data) are added by the caller.</summary>
public sealed class ExportQuiz(IQuizInviteRepository invites)
{
    public Task<IReadOnlyList<QuizInvite>> ExecuteAsync(CancellationToken ct = default) => invites.ListInvitesAsync(ct);
}

/// <summary>Anonymous: the quiz of one link, with the answers so far (to continue where the person stopped).</summary>
public sealed class GetQuiz(IQuizInviteRepository invites)
{
    public async Task<QuizInvite> ExecuteAsync(string token, CancellationToken ct = default) =>
        await invites.FindByTokenAsync(token.Trim().ToLowerInvariant(), ct) ?? throw new NotFoundException("Quiz");
}

/// <summary>Anonymous: answers one situation (again: replaces the answer).</summary>
public sealed class AnswerQuiz(IQuizInviteRepository invites, IClock clock)
{
    public async Task<QuizInvite> ExecuteAsync(string token, int index, IReadOnlyList<int> picks, CancellationToken ct = default)
    {
        var invite = await invites.FindByTokenAsync(token.Trim().ToLowerInvariant(), ct) ?? throw new NotFoundException("Quiz");
        invite.Answer(index, picks, clock.Now);
        await invites.SaveAsync(invite, ct);
        return invite;
    }
}
