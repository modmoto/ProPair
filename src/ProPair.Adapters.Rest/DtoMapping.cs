using ProPair.Application.UseCases;
using ProPair.Contracts;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Matrices;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Rules;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Adapters.Rest;

internal static class DtoMapping
{
    public static TournamentDto ToDto(this Tournament t) =>
        new(t.Id.Value, t.ExternalId, t.Name, t.TeamSize?.Value, t.StartDate, t.Participants.Select(ToDto).ToList(),
            t.EndDate, t.ListsVisible, t.LastSyncedAt, t.IsDemo, t.Slug, t.IsShowcase, IsSingle: t.IsSingle);

    public static TournamentSummaryDto ToSummaryDto(this Tournament t) =>
        new(t.Id.Value, t.ExternalId, t.Name, t.TeamSize?.Value, t.StartDate, t.EndDate, t.Participants.Count,
            t.ListsVisible, t.LastSyncedAt, t.IsDemo, t.Participants.Count(p => p.IsIncomplete), t.Slug, IsSingle: t.IsSingle,
            GameSystemId: t.GameSystemId);

    public static ParticipantDto ToDto(this Participant p) =>
        new(p.Id.Value, p.Name, p.Roster.Select(ToDto).ToList(), p.LeftOut, p.Slug);

    public static PlayerDto ToDto(this Player p)
    {
        var army = GameSystem.FindAnyArmy(p.ArmyId);
        return new(p.Id.Value, p.Name, p.ArmyId, army?.Name ?? p.ArmyId, army?.Short ?? p.ArmyId, p.ListText, p.ListChangedAt, p.IsDummy,
            army?.Icon, p.FormerIds?.Select(i => i.Value).ToList(),
            Disposition: GameSystem.HasRules(p.ArmyId) ? null : ForceDisposition.Of(p.ListText),
            HasRules: GameSystem.HasRules(p.ArmyId));
    }

    public static ListRulesDto ToDto(this AnnotatedList list) => new(
        list.Lines.Select(l => new RuleLineDto(l.Index,
            l.Terms.Select(t => new RuleTermDto(t.Start, t.Length, t.Card)).ToList())).ToList(),
        list.Cards.ToDictionary(c => c.Key, c => new RuleCardDto(c.Value.Name,
            c.Value.Sections.Select(s => new RuleSectionDto(s.Title, s.Kind,
                s.Fields.Select(f => new RuleFieldDto(f.Label,
                    f.Text.Select(r => new TextRunDto(r.Text, r.Bold, r.Italic, r.Card)).ToList())).ToList())).ToList(),
            c.Value.Profile.Select(ToDto).ToList(),
            c.Value.Unit is { } u ? new UnitFactsDto(u.Character, u.Models, u.Base) : null)));

    private static ProfileSectionDto ToDto(this ProfileSection s) => new(s.Kind,
        s.Rows.Select(r => new ProfileRowDto(r.Name,
            r.Mount is { } m ? new MountRefDto(m.Name, m.Card, m.Upgrade) : null,
            r.Cells.Select(c => new ProfileCellDto(c.Label, c.Value, c.Now, c.Conditional)).ToList(),
            r.Rules.Select(ToDto).ToList(), r.Tags, r.OpenWeapon)).ToList(),
        s.Rules.Select(ToDto).ToList());

    private static RuleRefDto ToDto(this RuleRef r) => new(r.Name, r.Card, r.Upgrade);

    public static IReadOnlyList<RatingLevelDto> ToDto(this RatingScale s) =>
        s.Levels.Select(l => new RatingLevelDto(l.Key, l.Label, l.Color, l.Score)).ToList();

    public static PreparationDto ToDto(this PreparationView v)
    {
        var t = v.Tournament;
        return new(t.Name, t.TeamSize?.Value ?? v.Own.Roster.Count, Role(v.Access),
            v.Own.ToDto(),
            v.Opponents.Select(o => new OpponentDto(o.Participant.ToDto(), o.Team.ToDto(), o.Mine?.ToDto(), o.Rating)).ToList(),
            v.Preparation.RatingScale.ToDto(), t.Id.Value, t.ListsVisible, t.LastSyncedAt, t.IsDemo, t.Slug,
            v.Caller?.Name, v.Caller?.Player?.Value,
            v.Access == AccessLevel.Admin ? v.Preparation.Members.Count : 0, t.IsShowcase,
            v.Preparation.Id.Value, v.Exit.CanDelete, v.Exit.CanLeave, v.Caller?.NonPlaying ?? false,
            v.Team.ToDto(), v.Mine?.ToDto(), t.IsSingle);
    }

    private static ProgressDto ToDto(this RatingProgress p) => new(p.Rated, p.Total, p.IsComplete);

    private static ParticipantDto WithMmr(this ParticipantDto p, IReadOnlyDictionary<Domain.Common.PlayerId, int>? mmr) =>
        mmr is null ? p : p with
        {
            Players = p.Players.Select(x => mmr.TryGetValue(new(x.Id), out var value) ? x with { Mmr = value } : x).ToList(),
        };

    public static MatrixDto ToDto(this MatrixView v, IReadOnlyDictionary<Domain.Common.PlayerId, int>? mmr = null) =>
        new(v.Tournament.Name, v.Access == AccessLevel.Guest,
            v.Tournament.IsDemo, v.Own.ToDto(), v.Opponent.ToDto().WithMmr(mmr),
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
            v.Tournament.Slug, v.Caller?.Name, v.Caller?.Player?.Value, v.Tournament.IsShowcase,
            v.Caller?.NonPlaying ?? false, v.Preparation.Id.Value, v.Tournament.IsSingle,
            v.Opponent.Roster.SelectMany(p => v.Preparation.CombatsFor(p, v.Own.Roster)).Select(ToDto).ToList());

    private static SavedCombatDto ToDto(Domain.Preparations.SavedCombat c) => new(c.Id, c.PlayerId.Value, c.Anchor.Line,
        c.OwnPlayerId.Value, Camel(c.Case), c.Ours.Select(ToDto).ToList(), c.Theirs.Select(ToDto).ToList(),
        new CombatSummaryDto(c.Summary.OurScore, c.Summary.TheirScore, c.Summary.WoundsOnUs, c.Summary.WoundsOnThem,
            c.Summary.BreakChance, c.Summary.Holds, c.Summary.Wiped,
            c.Summary.OurBreakChance, c.Summary.Unstable, c.Summary.Rules, c.Summary.FirstWoundsOnUs,
            c.Summary.FirstWoundsOnThem,
            c.Summary.Breaks?.Select(b => new UnitBreakDto(b.Name, b.Chance)).ToList()),
        Camel(c.Summary.Outcome), Camel(c.Summary.Verdict), c.Author, c.UpdatedAt);

    private static CombatUnitDto ToDto(Domain.Preparations.CombatUnit u) => new(u.Line, u.LineText, u.Name, u.Models,
        u.Character, u.Width, u.X, u.File, u.Crush,
        u.Weapons.Select(w => new WeaponPickDto(w.Row, w.Weapon, w.Later)).ToList());

    private static string Camel(Enum value) =>
        value.ToString() is var name ? char.ToLowerInvariant(name[0]) + name[1..] : "";

    public static MeDto ToDto(this IReadOnlyList<MyTeam> teams, User user) => new(user.DisplayName,
        teams.Select(t => new MyTeamDto(t.Preparation.Id.Value, t.Tournament.Name, t.Tournament.Slug,
            t.Tournament.StartDate, t.Tournament.EndDate, t.Own.Name, t.Own.Slug,
            Role(t.Access), t.Player?.Name, t.CanLeave, t.Tournament.Id.Value, t.IsPinned, t.NonPlaying))
        .ToList(), user.NewRecruitName);

    public static StartDto ToDto(this StartPage page) => new(page.HasTeams, page.Featured?.ToDto(),
        page.ToDos.Select(t => new ToDoDto(t.ToDo.Kind.ToString().ToLowerInvariant(), t.Tournament.Name,
            t.Tournament.Slug, t.Own.Name, t.Own.Slug, t.Opponent?.Name, t.Opponent?.Slug, t.ToDo.Opponents)).ToList());

    private static FeaturedTeamDto ToDto(this FeaturedTeam f) => new(f.Tournament.Id.Value, f.Tournament.Name,
        f.Tournament.Slug, f.Own.Name, f.Own.Slug, f.Tournament.TeamSize?.Value, f.IsPinned, f.DaysUntil, f.Running,
        f.Over, f.Status.Team.ToDto(), f.Status.Mine?.ToDto(),
        new NextStepDto(f.Next.Kind.ToString().ToLowerInvariant(), f.Next.Opponent?.Name, f.Next.Opponent?.Slug));

    public static AccessDto ToDto(this AccessList a) => new(
        a.Members.Select(m => new MemberDto(m.UserId.Value, m.Name, m.IsAdmin, m.IsYou, m.CanRemove)).ToList(),
        a.Invite?.ToDto(a.IsExpired));

    public static InviteLinkDto ToDto(this InviteLink l, bool isExpired) =>
        new(l.Token.Value, l.CreatedAt, l.ExpiresAt, isExpired);

    public static InviteDto ToDto(this InviteView v) => new(v.Tournament.Name, v.Tournament.Slug, v.Team.Name,
        v.Team.Slug, v.InvitedBy, v.IsMember,
        v.Other is { } o ? new OtherCopyDto(o.Own.Name, o.Own.Slug, o.Deletes, o.CanRelease, o.GoesSilently) : null, v.Tournament.IsSingle);

    private static string Role(AccessLevel level) => level.ToString().ToLowerInvariant();

    public static NoteDto ToDto(this Domain.Common.Note n) => new(n.Text, n.Author, n.UpdatedAt);

    public static PairingDto ToDto(this PairingView v)
    {
        var matrix = v.Matrix.ToDto();
        var state = v.Session.State;
        var scale = v.Matrix.Preparation.RatingScale;
        double Score(Domain.Pairing.Game g) =>
            v.Matrix.Matrix.RatingAt(new CellKey(g.Own, g.Opponent)) is { } key ? (double)(scale.Find(key)?.Score ?? 0) : 0;

        return new PairingDto(matrix.TournamentName, matrix.IsGuest, matrix.Own, matrix.Opponent, matrix.Scale, matrix.Cells,
            state.Step.ToString().ToLowerInvariant(), state.Round,
            state.RemainingOwn.Select(p => p.Value).ToList(), state.RemainingOpponent.Select(p => p.Value).ToList(),
            state.OwnDefender?.Value, state.OpponentDefender?.Value,
            state.OwnAttackers.Select(p => p.Value).ToList(), state.OpponentAttackers.Select(p => p.Value).ToList(),
            state.Games.Select(g => new GameDto(g.Own.Value, g.Opponent.Value, Score(g))).ToList(),
            v.FixedScore, v.Advice is { } advice ? advice.ToDto(v.Mode!.Value, scale) : null,
            v.UnratedCells, v.Session.Moves.Count, v.Session.Moves.Select(ToDto).ToList(),
            matrix.ListMarks, matrix.PlayerNotes, matrix.CellNotes, // lists and notes during the pairing, also offline
            matrix.TournamentSlug, matrix.IsShowcase, matrix.PreparationId, v.Session.Revision, matrix.Combats);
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
        Input.Required(m.Own, "own");
        Input.Required(m.Opponent, "opponent");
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
            v.Side == Domain.Pairing.Online.PairingSide.Host ? v.Pairing.InviteCode.Value : null, v.Claim?.ToDto());
    }

    private static SeatClaimDto ToDto(this SeatClaim claim) => new(claim.Name);

    public static OnlineInviteDto ToDto(this OnlineInvite i) => new(i.Tournament.Name, i.Tournament.Slug,
        i.Host.Name, i.Host.Slug, i.Guest.Name, i.Guest.Slug, i.SeatTaken, i.YourSeat, i.OwnLink);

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

    // ----- export of the practice pairings -----

    /// <summary>Everything an analysis needs, without names of people or teams.</summary>
    public static PracticeExportDto ToExportDto(this IReadOnlyList<ExportedPairing> pairings, DateTimeOffset now) => new(now,
        "Finished practice pairings against the computer, oldest first. Positions are 0-based in the own / opponent team. " +
        "Matrix and Scores are the person's rating of every game (rows: own players, columns: opponent players); " +
        "OpponentScores is the computer's rating of the same games from its side. In the choice step a pick is the attacker " +
        "of the other team that is taken against the own defender. PlaySafe / BestAverage / AvoidMinus are the first options " +
        "of the app's strategies on the person's matrix; Tied = more than one option of Play safe is equally good. " +
        "Pairings with HintsShown saw these recommendations, so their picks are biased.",
        pairings.Select(ToExportDto).ToList());

    private static PracticeExportPairingDto ToExportDto(ExportedPairing exported)
    {
        var record = exported.Record;
        var own = record.Own.Players.Select(p => p.Id).ToList();
        var opponent = record.Opponent.Players.Select(p => p.Id).ToList();

        static List<PracticeExportPlayerDto> Team(Domain.Pairing.Records.RecordedSide side) => side.Players
            .Select((p, i) => new PracticeExportPlayerDto(i, GameSystem.FindAnyArmy(p.ArmyId)?.Name ?? p.ArmyId)).ToList();
        List<IReadOnlyList<T>> Grid<T>(Func<Domain.Common.PlayerId, Domain.Common.PlayerId, T> cell) =>
            own.Select(o => (IReadOnlyList<T>)opponent.Select(p => cell(o, p)).ToList()).ToList();

        var ratings = record.Own.Ratings.ToDictionary(r => (r.Own, r.Opponent));
        var theirs = record.Opponent.Ratings.ToDictionary(r => (r.Own, r.Opponent));
        var labels = record.Own.Scale.ToDictionary(l => l.Key, l => l.Label);

        var decisions = exported.Decisions.Select(d =>
        {
            // our players, except in the choice step where each side takes an attacker of the other
            var choice = d.Step == Domain.Pairing.PairingStep.Choices;
            List<int> Mine(IEnumerable<Domain.Common.PlayerId> ids) => ids.Select(id => (choice ? opponent : own).IndexOf(id)).ToList();
            var their = d.OpponentPick.Select(id => (choice ? own : opponent).IndexOf(id)).ToList();
            Domain.Pairing.Records.StrategyPick Of(Domain.Pairing.Advice.AdviceMode mode) => d.Strategies.Single(s => s.Mode == mode);
            bool Same(Domain.Pairing.Advice.AdviceMode mode) =>
                Of(mode).Pick.Count == d.Pick.Count && Of(mode).Pick.All(d.Pick.Contains);

            var safe = Of(Domain.Pairing.Advice.AdviceMode.Safe);
            return new PracticeExportDecisionDto(d.Round, d.Step.ToString().ToLowerInvariant(), Mine(d.Pick), their,
                Mine(safe.Pick), Mine(Of(Domain.Pairing.Advice.AdviceMode.Optimal).Pick),
                Mine(Of(Domain.Pairing.Advice.AdviceMode.AvoidMinus).Pick),
                safe.Top.Select(t => (IReadOnlyList<int>)Mine(t)).ToList(), safe.Top.Count > 1,
                Same(Domain.Pairing.Advice.AdviceMode.Safe), Same(Domain.Pairing.Advice.AdviceMode.Optimal),
                Same(Domain.Pairing.Advice.AdviceMode.AvoidMinus));
        }).ToList();

        var games = record.Games;
        return new PracticeExportPairingDto(
            record.Kind == Domain.Pairing.Records.PairingKind.PracticeRandom ? "random" : "matrix",
            exported.Captain, record.Own.HintsShown, record.RecordedAt,
            record.Own.Scale.Select(l => new RatingLevelDto(l.Key, l.Label, l.Color, l.Score)).ToList(),
            Team(record.Own), Team(record.Opponent),
            Grid((o, p) => ratings.TryGetValue((o, p), out var r) ? labels.GetValueOrDefault(r.LevelKey, r.LevelKey) : ""),
            Grid((o, p) => (double)record.Score(o, p)),
            Grid((o, p) => theirs.TryGetValue((p, o), out var r) ? (double)r.Score : 0),
            decisions,
            games.Select(g => new PracticeExportGameDto(own.IndexOf(g.Own), opponent.IndexOf(g.Opponent))).ToList(),
            games.Sum(g => (double)record.Score(g.Own, g.Opponent)));
    }

    // ----- captain quiz -----

    public static QuizInviteDto ToDto(this Domain.Pairing.Quiz.QuizInvite q) =>
        new(q.Id.Value, q.Name, q.Token.Value, q.AnsweredCount, q.Total, q.CreatedAt);

    public static QuizDto ToQuizDto(this Domain.Pairing.Quiz.QuizInvite q) =>
        new(q.Name, Domain.Pairing.Quiz.QuizSituation.Scale.ToDto(),
            Domain.Pairing.Quiz.QuizSituations.All.Select(ToDto).ToList(),
            q.Answers.OrderBy(a => a.Index).Select(a => new QuizAnswerDto(a.Index, a.Picks)).ToList(), Rounds(q),
            q.NextUnanswered);

    public static QuizProgressDto ToProgressDto(this Domain.Pairing.Quiz.QuizInvite q) =>
        new(Rounds(q), q.NextUnanswered);

    private static List<QuizRoundDto> Rounds(Domain.Pairing.Quiz.QuizInvite q) =>
        q.Rounds.Select(r => new QuizRoundDto(r.Round, r.Answered, r.Total)).ToList();

    public static QuizInviteListDto ToDto(this QuizInviteOverview o) =>
        new(o.Invites.Select(i => i.ToDto()).ToList(), o.Finished, o.Started, o.NotStarted);

    private static QuizSituationDto ToDto(Domain.Pairing.Quiz.QuizSituation s)
    {
        static List<int> Positions(IEnumerable<Domain.Common.PlayerId> ids) =>
            ids.Select(Domain.Pairing.Quiz.QuizSituation.Position).ToList();
        PlayerDto Player(Domain.Pairing.Quiz.QuizPlayer p, Domain.Common.PlayerId id)
        {
            var army = GameSystem.FindAnyArmy(p.ArmyId);
            return new PlayerDto(id.Value, p.Name, p.ArmyId, army?.Name ?? p.ArmyId, army?.Short ?? p.ArmyId, "", ArmyIcon: army?.Icon);
        }
        var state = s.State;
        return new QuizSituationDto(s.Index, state.Round, s.Example, s.ExamplesInRound, state.Step.ToString().ToLowerInvariant(),
            s.Own.Select((p, i) => Player(p, Domain.Pairing.Quiz.QuizSituation.OwnId(i))).ToList(),
            s.Opponent.Select((p, i) => Player(p, Domain.Pairing.Quiz.QuizSituation.OpponentId(i))).ToList(),
            Enumerable.Range(0, Domain.Pairing.Quiz.QuizSituation.Players)
                .Select(o => (IReadOnlyList<int>)Enumerable.Range(0, Domain.Pairing.Quiz.QuizSituation.Players).Select(p => s.Level(o, p)).ToList())
                .ToList(),
            Positions(state.RemainingOwn), Positions(state.RemainingOpponent),
            state.OwnDefender is { } od ? Domain.Pairing.Quiz.QuizSituation.Position(od) : null,
            state.OpponentDefender is { } pd ? Domain.Pairing.Quiz.QuizSituation.Position(pd) : null,
            state.Games.Select(g => new QuizGameDto(Domain.Pairing.Quiz.QuizSituation.Position(g.Own),
                Domain.Pairing.Quiz.QuizSituation.Position(g.Opponent))).ToList());
    }

    /// <summary>Everything an analysis needs: the situations (with the strategies' picks) and every answer.</summary>
    public static QuizExportDto ToExportDto(this IReadOnlyList<Domain.Pairing.Quiz.QuizInvite> invites, DateTimeOffset now)
    {
        var situations = Domain.Pairing.Quiz.QuizSituations.All;
        var scale = Domain.Pairing.Quiz.QuizSituation.Scale;
        return new QuizExportDto(now,
            "Captain quiz: each situation is one decision of 'our' team in an 8 v 8 team pairing (its defender or its two " +
            "attackers). Positions are 0-based in the own / opponent team. Matrix and Scores are our rating of every game (rows: " +
            "own players, columns: opponent players). In the prior moves, a choice is the opponent attacker we took and our " +
            "attacker they took. PlaySafe / BestAverage / AvoidMinus are the first options of the app's " +
            "strategies; Tied = more than one option of Play safe is equally good. Answers hold the person's pick per situation.",
            scale.ToDto(), situations.Select(s => ToExportDto(s, scale)).ToList(),
            invites.Select(i => new QuizExportInviteDto(i.Name, i.CreatedAt, i.AnsweredCount,
                i.Answers.OrderBy(a => a.Index).Select(a =>
                {
                    var s = situations[a.Index];
                    bool Same(IReadOnlyList<int> pick) => pick.SequenceEqual(a.Picks);
                    return new QuizExportAnswerDto(a.Index, Pick(s, a.Picks), a.AnsweredAt,
                        Same(s.SafePick), Same(s.BestAveragePick), Same(s.AvoidMinusPick));
                }).ToList())).ToList());
    }

    private static QuizExportSituationDto ToExportDto(Domain.Pairing.Quiz.QuizSituation s, RatingScale scale)
    {
        var state = s.State;
        static string Step(Domain.Pairing.PairingStep step) => step.ToString().ToLowerInvariant();
        static int Pos(Domain.Common.PlayerId id) => Domain.Pairing.Quiz.QuizSituation.Position(id);
        List<QuizExportPlayerDto> Team(IReadOnlyList<Domain.Pairing.Quiz.QuizPlayer> team) => team
            .Select((p, i) => new QuizExportPlayerDto(i, p.Name, GameSystem.FindAnyArmy(p.ArmyId)?.Name ?? p.ArmyId)).ToList();
        // the moves as they were made: ours / theirs per step (choices: the opponent attacker we took / our attacker they took)
        var moves = new List<QuizExportMoveDto>();
        var replay = Domain.Pairing.PairingState.Start(
            Enumerable.Range(0, Domain.Pairing.Quiz.QuizSituation.Players).Select(Domain.Pairing.Quiz.QuizSituation.OwnId).ToList(),
            Enumerable.Range(0, Domain.Pairing.Quiz.QuizSituation.Players).Select(Domain.Pairing.Quiz.QuizSituation.OpponentId).ToList());
        foreach (var move in s.PriorMoves)
        {
            moves.Add(move switch
            {
                Domain.Pairing.DefendersMove d => new QuizExportMoveDto(Step(replay.Step), [Pos(d.Own)], [Pos(d.Opponent)]),
                Domain.Pairing.AttackersMove a => new QuizExportMoveDto(Step(replay.Step), [Pos(a.OwnA), Pos(a.OwnB)], [Pos(a.OpponentA), Pos(a.OpponentB)]),
                Domain.Pairing.ChoicesMove c => new QuizExportMoveDto(Step(replay.Step), [Pos(c.OwnAccepts)], [Pos(c.OpponentAccepts)]),
                _ => throw new InvalidOperationException(),
            });
            replay = replay.Apply(move);
        }

        var step = state.Step;
        return new QuizExportSituationDto(s.Index, state.Round, Step(step), Team(s.Own), Team(s.Opponent),
            Enumerable.Range(0, 8).Select(o => (IReadOnlyList<string>)Enumerable.Range(0, 8).Select(p => scale.Levels[s.Level(o, p)].Label).ToList()).ToList(),
            Enumerable.Range(0, 8).Select(o => (IReadOnlyList<double>)Enumerable.Range(0, 8).Select(p => s.Score(o, p)).ToList()).ToList(),
            moves, state.Games.Select(g => new QuizGameDto(Pos(g.Own), Pos(g.Opponent))).ToList(),
            s.Options().Select(o => Pick(s, o)).ToList(), Pick(s, s.SafePick), Pick(s, s.BestAveragePick), Pick(s, s.AvoidMinusPick),
            s.SafeTopPicks.Select(p => Pick(s, p)).ToList(), s.Tied);
    }

    /// <summary>Positions with the names of our players.</summary>
    private static QuizExportPickDto Pick(Domain.Pairing.Quiz.QuizSituation s, IReadOnlyList<int> positions)
    {
        return new QuizExportPickDto(positions, positions.Select(p => s.Own[p].Name).ToList());
    }
}
