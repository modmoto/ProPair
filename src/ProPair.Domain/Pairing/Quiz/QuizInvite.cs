using ProPair.Domain.Common;
using ProPair.Domain.Preparations;

namespace ProPair.Domain.Pairing.Quiz;

public readonly record struct QuizInviteId(Guid Value)
{
    public static QuizInviteId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString();
}

/// <summary>What was picked in one situation: positions of the players, sorted.</summary>
public sealed record QuizAnswer(int Index, IReadOnlyList<int> Picks, DateTimeOffset AnsweredAt);

/// <summary>How far one round of the quiz is answered.</summary>
public sealed record QuizRoundProgress(int Round, int Answered, int Total);

/// <summary>
/// A link for one person to answer the captain quiz (<see cref="QuizSituations"/>): "how would a strong captain decide?".
/// The token opens the quiz without a sign-in; the answers stay with the invite, so the person can leave and come back.
/// </summary>
public sealed class QuizInvite : AggregateRoot<QuizInviteId>
{
    public const int MaxNameLength = 40;

    private readonly List<QuizAnswer> _answers;

    /// <param name="answeredSet">The set of situations the answers were given to (<see cref="QuizSituations.Set"/>).</param>
    public QuizInvite(QuizInviteId id, ShareToken token, string name, DateTimeOffset createdAt, IEnumerable<QuizAnswer>? answers = null,
        int answeredSet = QuizSituations.Set)
        : base(id)
    {
        Token = token;
        Name = name;
        CreatedAt = createdAt;
        // answers belong to a position in the set: those of an earlier set would answer other situations
        _answers = answeredSet == QuizSituations.Set ? answers?.ToList() ?? [] : [];
    }

    public ShareToken Token { get; }

    /// <summary>The nickname the admin gave, shown as "Hi {Name}".</summary>
    public string Name { get; }

    public DateTimeOffset CreatedAt { get; }
    public IReadOnlyList<QuizAnswer> Answers => _answers;

    public static QuizInvite Create(string? name, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) throw new DomainException("Give the person a name.");
        if (trimmed.Length > MaxNameLength) throw new DomainException($"The name can have at most {MaxNameLength} characters.");
        return new QuizInvite(QuizInviteId.New(), ShareToken.New(), trimmed, now);
    }

    public int Total => QuizSituations.All.Count;
    public int AnsweredCount => _answers.Count;
    public bool IsFinished => AnsweredCount >= Total;

    /// <summary>The progress of every round, first round first.</summary>
    public IReadOnlyList<QuizRoundProgress> Rounds => QuizSituations.All
        .GroupBy(s => s.State.Round)
        .OrderBy(g => g.Key)
        .Select(g => new QuizRoundProgress(g.Key, g.Count(s => _answers.Any(a => a.Index == s.Index)), g.Count()))
        .ToList();

    /// <summary>The first situation without an answer, null when all are answered.</summary>
    public int? NextUnanswered => Enumerable.Range(0, Total).Where(i => _answers.All(a => a.Index != i)).Select(i => (int?)i).FirstOrDefault();

    /// <summary>Answers a situation; answering it again replaces the answer.</summary>
    public void Answer(int index, IReadOnlyList<int> picks, DateTimeOffset now)
    {
        if (index < 0 || index >= Total) throw new DomainException("There is no such situation.");
        if (!QuizSituations.All[index].IsOption(picks)) throw new DomainException("That is not one of the options.");
        _answers.RemoveAll(a => a.Index == index);
        _answers.Add(new QuizAnswer(index, picks.Order().ToList(), now));
    }
}
