using ProPair.Application.UseCases;
using ProPair.Contracts;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Adapters.Rest;

internal static class DtoMapping
{
    public static TournamentDto ToDto(this Tournament t) =>
        new(t.Id.Value, t.ExternalId, t.Name, t.TeamSize?.Value, t.StartDate, t.Participants.Select(ToDto).ToList(),
            t.EndDate, t.ListsVisible, t.LastSyncedAt, t.IsDemo, t.Slug);

    public static TournamentSummaryDto ToSummaryDto(this Tournament t) =>
        new(t.Id.Value, t.ExternalId, t.Name, t.TeamSize?.Value, t.StartDate, t.EndDate, t.Participants.Count,
            t.ListsVisible, t.LastSyncedAt, t.IsDemo, t.Participants.Count(p => p.IsIncomplete), t.Slug);

    public static ParticipantDto ToDto(this Participant p) =>
        new(p.Id.Value, p.Name, p.Roster.Select(ToDto).ToList(), p.LeftOut, p.Slug);

    public static PlayerDto ToDto(this Player p)
    {
        var army = GameSystem.NinthAge.FindArmy(p.ArmyId);
        return new(p.Id.Value, p.Name, p.ArmyId, army?.Name ?? p.ArmyId, army?.Short ?? p.ArmyId, p.ListText, p.ListChangedAt, p.IsDummy,
            army?.Icon);
    }

    public static IReadOnlyList<RatingLevelDto> ToDto(this RatingScale s) =>
        s.Levels.Select(l => new RatingLevelDto(l.Key, l.Label, l.Color, l.Score)).ToList();

    public static PreparationDto ToDto(this PreparationView v)
    {
        var canEdit = v.Access == AccessLevel.Edit;
        var t = v.Tournament;
        return new(t.Name, t.TeamSize?.Value ?? v.Own.Roster.Count, canEdit,
            v.Own.ToDto(),
            v.Opponents.Select(o => new OpponentDto(o.Participant.ToDto(), o.Team.ToDto(), o.Mine?.ToDto())).ToList(),
            v.Preparation.RatingScale.ToDto(), t.Id.Value, t.ListsVisible, t.LastSyncedAt, t.IsDemo, t.Slug,
            v.Caller?.Name, v.Caller?.Player?.Value,
            canEdit ? v.Preparation.Members.Count : 0, canEdit ? v.Preparation.Links.Count : 0, t.IsShowcase,
            v.Preparation.Id.Value, v.Exit.CanTakeBack, v.Exit.CanLeave);
    }

    private static ProgressDto ToDto(this RatingProgress p) => new(p.Rated, p.Total, p.IsComplete);

    public static MatrixDto ToDto(this MatrixView v) =>
        new(v.Tournament.Name, v.Access == AccessLevel.Edit,
            v.Tournament.IsDemo, v.Own.ToDto(), v.Opponent.ToDto(),
            v.Preparation.RatingScale.ToDto(),
            v.Matrix.Cells.Select(c => new CellDto(c.Key.OwnPlayerId.Value, c.Key.OpponentPlayerId.Value, c.Value))
                .ToList(),
            v.Matrix.Notes.Select(n => new CellNoteDto(n.Key.OwnPlayerId.Value, n.Key.OpponentPlayerId.Value, n.Value.ToDto()))
                .ToList(),
            v.Preparation.PlayerNotes
                .Where(n => v.Own.Roster.Concat(v.Opponent.Roster).Any(p => p.Id == n.Key))
                .Select(n => new PlayerNoteDto(n.Key.Value, n.Value.ToDto())).ToList(),
            v.Own.Roster.Concat(v.Opponent.Roster)
                .SelectMany(p => v.Preparation.MarksFor(p.Id, p.ListText).Select(m => new ListMarkDto(
                    p.Id.Value, m.LineIndex, m.Color.ToString().ToLowerInvariant(), m.Note, m.Author, m.UpdatedAt)))
                .ToList(),
            v.Tournament.Slug, v.Caller?.Name, v.Caller?.Player?.Value, v.Tournament.IsShowcase);

    public static MeDto ToDto(this IReadOnlyList<MyTeam> teams, User user) => new(user.DisplayName,
        teams.Select(t => new MyTeamDto(t.Preparation.Id.Value, t.Tournament.Name, t.Tournament.Slug,
            t.Tournament.StartDate, t.Tournament.EndDate, t.Own.Name, t.Own.Slug,
            t.Access.ToString().ToLowerInvariant(), t.Player?.Name, t.CanLeave, t.Tournament.Id.Value, t.IsPinned))
        .ToList());

    public static StartDto ToDto(this StartPage page) => new(page.HasTeams, page.Featured?.ToDto(),
        page.ToDos.Select(t => new ToDoDto(t.ToDo.Kind.ToString().ToLowerInvariant(), t.Tournament.Name,
            t.Tournament.Slug, t.Own.Name, t.Own.Slug, t.Opponent?.Name, t.Opponent?.Slug, t.ToDo.Opponents)).ToList());

    private static FeaturedTeamDto ToDto(this FeaturedTeam f) => new(f.Tournament.Id.Value, f.Tournament.Name,
        f.Tournament.Slug, f.Own.Name, f.Own.Slug, f.Tournament.TeamSize?.Value, f.IsPinned, f.DaysUntil, f.Running,
        f.Over, f.Status.Team.ToDto(), f.Status.Mine?.ToDto(),
        new NextStepDto(f.Next.Kind.ToString().ToLowerInvariant(), f.Next.Opponent?.Name, f.Next.Opponent?.Slug));

    public static AccessDto ToDto(this AccessList a) => new(
        a.Members.Select(m => new MemberDto(m.UserId.Value, m.Name, Level(m.Level), m.IsCreator, m.IsYou, m.CanRemove)).ToList(),
        a.Links.Select(l => l.Link.ToDto(l.CreatedBy, l.IsCurrent, l.CanRevoke)).ToList(),
        a.CanAddPeople);

    public static ShareLinkDto ToDto(this ShareLink l, string? createdBy, bool isCurrent, bool canRevoke) => new(
        l.Id.Value, l.Token.Value, Level(l.Level), l.Label, createdBy,
        l.CreatedAt == DateTimeOffset.UnixEpoch ? null : l.CreatedAt, isCurrent, canRevoke);

    private static string Level(AccessLevel level) => level.ToString().ToLowerInvariant();

    public static NoteDto ToDto(this Domain.Common.Note n) => new(n.Text, n.Author, n.UpdatedAt);

    public static PairingDto ToDto(this PairingView v)
    {
        var matrix = v.Matrix.ToDto();
        var state = v.Session.State;
        var scale = v.Matrix.Preparation.RatingScale;
        double Score(Domain.Pairing.Game g) =>
            v.Matrix.Matrix.RatingAt(new CellKey(g.Own, g.Opponent)) is { } key ? (double)(scale.Find(key)?.Score ?? 0) : 0;

        return new PairingDto(matrix.TournamentName, matrix.CanEdit, matrix.Own, matrix.Opponent, matrix.Scale, matrix.Cells,
            state.Step.ToString().ToLowerInvariant(), state.Round,
            state.RemainingOwn.Select(p => p.Value).ToList(), state.RemainingOpponent.Select(p => p.Value).ToList(),
            state.OwnDefender?.Value, state.OpponentDefender?.Value,
            state.OwnAttackers.Select(p => p.Value).ToList(), state.OpponentAttackers.Select(p => p.Value).ToList(),
            state.Games.Select(g => new GameDto(g.Own.Value, g.Opponent.Value, Score(g))).ToList(),
            v.FixedScore, v.Advice is { } advice ? advice.ToDto(v.Mode!.Value, scale) : null,
            v.UnratedCells, v.Session.Moves.Count, v.Session.Moves.Select(ToDto).ToList(),
            matrix.ListMarks, matrix.PlayerNotes, matrix.CellNotes, // lists and notes during the pairing, also offline
            matrix.TournamentSlug, matrix.IsShowcase);
    }

    public static PairingMoveDto ToDto(this Domain.Pairing.PairingMove move) => move switch
    {
        Domain.Pairing.DefendersMove d => new("defenders", [d.Own.Value], [d.Opponent.Value]),
        Domain.Pairing.AttackersMove a => new("attackers", [a.OwnA.Value, a.OwnB.Value], [a.OpponentA.Value, a.OpponentB.Value]),
        Domain.Pairing.ChoicesMove c => new("choices", [c.OwnAccepts.Value], [c.OpponentAccepts.Value]),
        _ => throw new ArgumentOutOfRangeException(nameof(move)),
    };

    public static Domain.Pairing.PairingMove ToDomain(this PairingMoveDto m)
    {
        static Domain.Common.PlayerId P(Guid g) => new(g);
        return m.Step switch
        {
            "defenders" when m.Own.Count == 1 && m.Opponent.Count == 1 => new Domain.Pairing.DefendersMove(P(m.Own[0]), P(m.Opponent[0])),
            "attackers" when m.Own.Count == 2 && m.Opponent.Count == 2 =>
                new Domain.Pairing.AttackersMove(P(m.Own[0]), P(m.Own[1]), P(m.Opponent[0]), P(m.Opponent[1])),
            "choices" when m.Own.Count == 1 && m.Opponent.Count == 1 => new Domain.Pairing.ChoicesMove(P(m.Own[0]), P(m.Opponent[0])),
            _ => throw new Domain.Common.DomainException($"Invalid move '{m.Step}'."),
        };
    }

    private static List<Guid> Ids(IEnumerable<Domain.Common.PlayerId> ids) => ids.Select(i => i.Value).ToList();

    public static OnlineDto ToDto(this OnlineView v, string? seatKey = null) => new(
        new OnlineSetupDto(v.Tournament.Name, v.Tournament.Slug, v.Own.ToDto(), v.Opponent.ToDto()),
        v.ToStateDto(), seatKey);

    public static OnlineStateDto ToStateDto(this OnlineView v)
    {
        var options = v.Pairing.OptionsFor(v.Side);
        return new OnlineStateDto(v.Pairing.RunId, v.Pairing.MovesFor(v.Side).Select(ToDto).ToList(),
            Ids(options.Players), options.Count,
            v.Pairing.PickOf(v.Side) is { } locked ? Ids(locked) : null,
            v.Pairing.PickOf(v.Other) is not null, // that it is locked, never what
            v.Connection.ToString().ToLowerInvariant(),
            v.Side == Domain.Pairing.Online.PairingSide.Host ? v.Pairing.InviteCode.Value : null);
    }

    public static OnlineInviteDto ToDto(this OnlineInvite i) => new(i.Tournament.Name, i.Tournament.Slug,
        i.Host.Name, i.Host.Slug, i.Guest.Name, i.Guest.Slug, i.SeatTaken);

    private static MoveOptionDto ToDto(this Domain.Pairing.Advice.MoveOption o) =>
        new(Ids(o.Players), o.Expected, o.Worst, o.Probability, o.Average, o.Top);

    private static PairingAdviceDto ToDto(this Domain.Pairing.Advice.PairingAdvice a, Domain.Pairing.Advice.AdviceMode mode,
        Domain.Ratings.RatingScale scale) => new(
        mode.ToString().ToLowerInvariant(),
        scale.Levels.Where(l => l.Score < 0).OrderBy(l => l.Score)
            .Select(l => new MinusFactorDto(l.Key, Domain.Pairing.Advice.AdviceModes.MinusFactor((double)l.Score)))
            .ToList(),
        a.Expected,
        a.Own.Select(ToDto).ToList(),
        a.Opponent.Select(ToDto).ToList(),
        a.TopPicks.Select(p => new PredictedPathDto(p.Option.ToDto(),
            p.Steps.Select(s => new PredictedStepDto(s.Round, s.Step.ToString().ToLowerInvariant(), Ids(s.Own), Ids(s.Opponent),
                s.OwnProbability, s.OpponentProbability)).ToList(),
            p.Games.Select(g => new PredictedGameDto(g.Round, g.Own.Value, g.Opponent.Value, g.Score)).ToList(),
            p.Total,
            new OutcomeDto(p.ThisRound.Value, p.ThisRound.Probability, p.ThisRound.Mean),
            new OutcomeDto(p.Final.Value, p.Final.Probability, p.Final.Mean))).ToList());
}

public static class PracticeMapping
{
    private static List<Guid> Ids(IEnumerable<Domain.Common.PlayerId> ids) => ids.Select(i => i.Value).ToList();

    public static PracticeMatrixDto ToDto(this Application.UseCases.PracticeMatrixEntry e) =>
        new(e.Tournament.Slug, e.Tournament.Name, e.Own.Slug, e.Own.Name, e.Opponent.Slug, e.Opponent.Name);

    public static PracticeDto ToDto(this Application.UseCases.PracticeView v)
    {
        List<CellDto> Cells(int[,] levels) =>
            v.Own.Roster.SelectMany((o, i) => v.Opponent.Roster.Select((p, j) =>
                new CellDto(o.Id.Value, p.Id.Value, v.Scale.Levels[levels[i, j]].Key))).ToList();
        double Score(Domain.Common.PlayerId o, Domain.Common.PlayerId p) =>
            (double)v.Scale.Levels[v.Ours[v.Own.Roster.ToList().FindIndex(x => x.Id == o), v.Opponent.Roster.ToList().FindIndex(x => x.Id == p)]].Score;
        static string Step(Domain.Pairing.PairingStep s) => s.ToString().ToLowerInvariant();

        var s = v.State;
        return new PracticeDto(v.Title, v.Seed, v.Own.ToDto(), v.Opponent.ToDto(), v.Scale.ToDto(), Cells(v.Ours),
            Step(s.Step), s.Round, Ids(s.RemainingOwn), Ids(s.RemainingOpponent), s.OwnDefender?.Value, s.OpponentDefender?.Value,
            Ids(s.OwnAttackers), Ids(s.OpponentAttackers),
            s.Games.Select(g => new GameDto(g.Own.Value, g.Opponent.Value, Score(g.Own, g.Opponent))).ToList(),
            v.Steps.Select(x => new PracticeStepDto(x.Round, Step(x.Step), Ids(x.Ours), Ids(x.Theirs))).ToList(),
            v.Result is { } r
                ? new PracticeResultDto(r.Score, r.Perfect,
                    r.Decisions.Select(d => new PracticeDecisionDto(d.Round, Step(d.Step), Ids(d.Ours), Ids(d.Best), d.Loss)).ToList(),
                    Cells(v.Theirs))
                : null,
            v.Hints.Select(h => new PracticeHintDto(h.StepIndex, h.Mode.ToString().ToLowerInvariant(), Ids(h.Players))).ToList());
    }
}
