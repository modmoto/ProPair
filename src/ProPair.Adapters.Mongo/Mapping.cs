using ProPair.Adapters.Mongo.Documents;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Online;
using ProPair.Domain.Pairing.Quiz;
using ProPair.Domain.Pairing.Records;
using ProPair.Domain.Preparations;
using ProPair.Domain.Ratings;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Adapters.Mongo;

internal static class Mapping
{
    public static List<RatingLevelDoc> ToDoc(RatingScale s) =>
        s.Levels.Select(l => new RatingLevelDoc { Key = l.Key, Label = l.Label, Color = l.Color, Score = l.Score }).ToList();

    public static RatingScale ToDomain(List<RatingLevelDoc> d) =>
        new(d.Select(l => new RatingLevel(l.Key, l.Label, l.Color, l.Score)));

    private static NoteDoc ToDoc(Note n) => new() { Text = n.Text, Author = n.Author, UpdatedAt = n.UpdatedAt };
    private static Note ToDomain(NoteDoc n) => new(n.Text, n.Author, n.UpdatedAt);

    public static TeamDoc ToDoc(Team t) => new()
    {
        Id = t.Id.Value, Version = t.Version, Name = t.Name, DefaultRatingScale = ToDoc(t.DefaultRatingScale),
    };

    public static Team ToDomain(TeamDoc d) =>
        WithVersion(new Team(new TeamId(d.Id), d.Name, ToDomain(d.DefaultRatingScale)), d.Version);

    public static TournamentDoc ToDoc(Tournament t) => new()
    {
        Id = t.Id.Value, Version = t.Version, ExternalId = t.ExternalId, Name = t.Name,
        GameSystemId = t.GameSystemId, TeamSize = t.TeamSize?.Value, IsSingle = t.IsSingle, StartDate = t.StartDate,
        EndDate = t.EndDate, ListsVisible = t.ListsVisible, LastSyncedAt = t.LastSyncedAt,
        Slug = t.Slug, PreviousSlugs = t.PreviousSlugs.ToList(),
        Participants = t.Participants.Select(p => new ParticipantDoc
        {
            Id = p.Id.Value, Name = p.Name, LeftOut = p.LeftOut.ToList(), Slug = p.Slug,
            Roster = p.Roster.Select(r => new PlayerDoc
                { Id = r.Id.Value, Name = r.Name, ArmyId = r.ArmyId, ListText = r.ListText,
                    ListChangedAt = r.ListChangedAt, IsDummy = r.IsDummy,
                    FormerIds = r.FormerIds?.Select(i => i.Value).ToList() }).ToList(),
        }).ToList(),
    };

    public static Tournament ToDomain(TournamentDoc d) => WithVersion(new Tournament(
        new TournamentId(d.Id), d.ExternalId, d.Name, d.GameSystemId, d.TeamSize is { } size ? new TeamSize(size) : null,
        d.StartDate,
        d.Participants.Select(p => new Participant(new ParticipantId(p.Id), p.Name,
            p.Roster.Select(r => new Player(new PlayerId(r.Id), r.Name, r.ArmyId, r.ListText, r.ListChangedAt, r.IsDummy,
                r.FormerIds?.Select(i => new PlayerId(i)).ToList())).ToList(),
            p.LeftOut, p.Slug)),
        d.EndDate, d.ListsVisible, d.LastSyncedAt, d.Slug, d.PreviousSlugs, d.IsSingle), d.Version);

    public static PreparationDoc ToDoc(Preparation p) => new()
    {
        Id = p.Id.Value, Version = p.Version, TeamId = p.TeamId.Value, TournamentId = p.TournamentId.Value,
        OwnParticipantId = p.OwnParticipantId.Value, RatingScale = ToDoc(p.RatingScale),
        Invite = p.Invite is { } i
            ? new InviteDoc
                { Token = i.Token.Value, CreatedBy = i.CreatedBy?.Value, CreatedAt = i.CreatedAt, ExpiresAt = i.ExpiresAt }
            : null,
        PlayerNotes = p.PlayerNotes.Select(n => new PlayerNoteDoc { PlayerId = n.Key.Value, Note = ToDoc(n.Value) }).ToList(),
        ListMarks = p.ListMarks.Select(m => new ListMarkDoc
        {
            PlayerId = m.Key.PlayerId.Value, LineIndex = m.Value.LineIndex, LineText = m.Value.LineText,
            Color = m.Value.Color.ToString(), Note = m.Value.Note, Author = m.Value.Author, UpdatedAt = m.Value.UpdatedAt,
        }).ToList(),
        Members = p.Members.Select(m => new MemberDoc
            { UserId = m.UserId.Value, IsAdmin = m.IsAdmin, JoinedAt = m.JoinedAt }).ToList(),
        CreatedBy = p.CreatedBy?.Value, CreatedAt = p.CreatedAt,
        Combats = p.Combats.Select(ToDoc).ToList(),
    };

    public static Preparation ToDomain(PreparationDoc d) => WithVersion(new Preparation(
        new PreparationId(d.Id), new TeamId(d.TeamId), new TournamentId(d.TournamentId),
        new ParticipantId(d.OwnParticipantId), ToDomain(d.RatingScale),
        d.Invite is { } i
            ? new InviteLink(new ShareToken(i.Token), i.CreatedBy is { } by ? new UserId(by) : null, i.CreatedAt,
                i.ExpiresAt)
            : null,
        d.PlayerNotes.ToDictionary(n => new PlayerId(n.PlayerId), n => ToDomain(n.Note)),
        d.ListMarks.ToDictionary(m => new ListLineKey(new PlayerId(m.PlayerId), m.LineIndex),
            m => new ListMark(m.LineIndex, m.LineText, Enum.Parse<MarkColor>(m.Color), m.Note, m.Author, m.UpdatedAt)),
        d.Members.Select(m => new Member(new UserId(m.UserId), m.IsAdmin, m.JoinedAt)),
        d.CreatedBy is { } creator ? new UserId(creator) : null, d.CreatedAt, d.Combats.Select(ToDomain)),
        d.Version);

    private static CombatDoc ToDoc(SavedCombat c) => new()
    {
        Id = c.Id, PlayerId = c.PlayerId.Value, OwnPlayerId = c.OwnPlayerId.Value, Case = c.Case.ToString(),
        Ours = c.Ours.Select(ToDoc).ToList(), Theirs = c.Theirs.Select(ToDoc).ToList(),
        OurScore = c.Summary.OurScore, TheirScore = c.Summary.TheirScore, WoundsOnUs = c.Summary.WoundsOnUs,
        WoundsOnThem = c.Summary.WoundsOnThem, BreakChance = c.Summary.BreakChance, Holds = c.Summary.Holds,
        Wiped = c.Summary.Wiped, OurBreakChance = c.Summary.OurBreakChance, Unstable = c.Summary.Unstable, Rules = c.Summary.Rules?.ToList(),
        FirstWoundsOnUs = c.Summary.FirstWoundsOnUs, FirstWoundsOnThem = c.Summary.FirstWoundsOnThem,
        Breaks = c.Summary.Breaks?.Select(b => new UnitBreakDoc { Name = b.Name, Chance = b.Chance }).ToList(),
        Author = c.Author, UpdatedAt = c.UpdatedAt,
    };

    private static CombatUnitDoc ToDoc(CombatUnit u) => new()
    {
        Line = u.Line, LineText = u.LineText, Name = u.Name, Models = u.Models, Character = u.Character,
        Width = u.Width, X = u.X, File = u.File, Crush = u.Crush,
        Weapons = u.Weapons.Select(w => new WeaponPickDoc { Row = w.Row, Weapon = w.Weapon, Later = w.Later }).ToList(),
    };

    private static SavedCombat ToDomain(CombatDoc c) => new(c.Id, new PlayerId(c.PlayerId), new PlayerId(c.OwnPlayerId),
        Enum.Parse<CombatCase>(c.Case), c.Ours.Select(ToDomain).ToList(), c.Theirs.Select(ToDomain).ToList(),
        new CombatSummary(c.OurScore, c.TheirScore, c.WoundsOnUs, c.WoundsOnThem, c.BreakChance, c.Holds, c.Wiped, c.OurBreakChance,
            c.Unstable, c.Rules, c.FirstWoundsOnUs, c.FirstWoundsOnThem,
            c.Breaks?.Select(b => new UnitBreak(b.Name, b.Chance)).ToList()),
        c.Author, c.UpdatedAt);

    private static CombatUnit ToDomain(CombatUnitDoc u) => new(u.Line, u.LineText, u.Name, u.Models, u.Character,
        u.Width, u.X, u.File, u.Crush, u.Weapons.Select(w => new Domain.Melee.WeaponPick(w.Row, w.Weapon, w.Later)).ToList());

    public static UserDoc ToDoc(User u) => new()
    {
        Id = u.Id.Value, Version = u.Version, Subject = u.Subject, DisplayName = u.DisplayName,
        PinnedTournamentId = u.PinnedTournamentId?.Value, NewRecruitName = u.NewRecruitName,
        PlayerLinks = u.PlayerLinks
            .Select(l => new PlayerLinkDoc { PreparationId = l.Key.Value, PlayerName = l.Value }).ToList(),
    };

    public static User ToDomain(UserDoc d) => WithVersion(new User(
        new UserId(d.Id), d.Subject, d.DisplayName,
        d.PinnedTournamentId is { } pinned ? new TournamentId(pinned) : null,
        d.PlayerLinks.ToDictionary(l => new PreparationId(l.PreparationId), l => l.PlayerName), d.NewRecruitName), d.Version);

    public static MatrixDoc ToDoc(Matrix m) => new()
    {
        Id = m.Id.Value, Version = m.Version, PreparationId = m.PreparationId.Value,
        OpponentParticipantId = m.OpponentParticipantId.Value,
        OwnPlayerIds = m.OwnPlayerIds.Select(i => i.Value).ToList(),
        OpponentPlayerIds = m.OpponentPlayerIds.Select(i => i.Value).ToList(),
        Cells = m.Cells.Select(c => new CellDoc
            { Own = c.Key.OwnPlayerId.Value, Opponent = c.Key.OpponentPlayerId.Value, Level = c.Value }).ToList(),
        History = m.History.Select(h => new RatingChangeDoc
        {
            Own = h.Cell.OwnPlayerId.Value, Opponent = h.Cell.OpponentPlayerId.Value,
            Old = h.OldLevelKey, New = h.NewLevelKey, Author = h.Author, At = h.OccurredAt,
        }).ToList(),
        Notes = m.Notes.Select(n => new CellNoteDoc
            { Own = n.Key.OwnPlayerId.Value, Opponent = n.Key.OpponentPlayerId.Value, Note = ToDoc(n.Value) }).ToList(),
    };

    public static Matrix ToDomain(MatrixDoc d)
    {
        var id = new MatrixId(d.Id);
        return WithVersion(new Matrix(id, new PreparationId(d.PreparationId), new ParticipantId(d.OpponentParticipantId),
            d.OwnPlayerIds.Select(i => new PlayerId(i)).ToList(),
            d.OpponentPlayerIds.Select(i => new PlayerId(i)).ToList(),
            d.Cells.ToDictionary(c => new CellKey(new PlayerId(c.Own), new PlayerId(c.Opponent)), c => c.Level),
            d.History.Select(h => new RatingChanged(id, new CellKey(new PlayerId(h.Own), new PlayerId(h.Opponent)),
                h.Old, h.New, h.Author, h.At)),
            d.Notes.ToDictionary(n => new CellKey(new PlayerId(n.Own), new PlayerId(n.Opponent)), n => ToDomain(n.Note))),
            d.Version);
    }

    public static PairingSessionDoc ToDoc(PairingSession s) => new()
    {
        Id = s.Id.Value, Version = s.Version, PreparationId = s.PreparationId.Value,
        OpponentParticipantId = s.OpponentParticipantId.Value,
        OwnPlayerIds = s.OwnPlayerIds.Select(i => i.Value).ToList(),
        OpponentPlayerIds = s.OpponentPlayerIds.Select(i => i.Value).ToList(),
        Moves = s.Moves.Select(ToDoc).ToList(),
        RunId = s.RunId, HintsShown = s.HintsShown, FromOnline = s.FromOnline, Revision = s.Revision,
    };

    public static OnlinePairingDoc ToDoc(OnlinePairing p) => new()
    {
        Id = p.Id.Value, Version = p.Version, TournamentId = p.TournamentId.Value,
        HostPreparationId = p.HostPreparationId.Value, HostParticipantId = p.HostParticipantId.Value,
        GuestParticipantId = p.GuestParticipantId.Value,
        HostPlayerIds = p.HostPlayerIds.Select(i => i.Value).ToList(),
        GuestPlayerIds = p.GuestPlayerIds.Select(i => i.Value).ToList(),
        Code = p.InviteCode.Value, RunId = p.RunId, Moves = p.Moves.Select(ToDoc).ToList(),
        HostPick = p.PickOf(PairingSide.Host)?.Select(i => i.Value).ToList(),
        GuestPick = p.PickOf(PairingSide.Guest)?.Select(i => i.Value).ToList(),
        SeatKey = p.SeatKey, HostUser = p.HostUser?.Value, GuestUser = p.GuestUser?.Value,
        GuestPreparationId = p.GuestPreparationId?.Value, HostSawHints = p.HostSawHints, GuestSawHints = p.GuestSawHints,
        ResultAtHost = p.ResultAtHost, ResultAtGuest = p.ResultAtGuest,
    };

    public static OnlinePairing ToDomain(OnlinePairingDoc d) => WithVersion(new OnlinePairing(
        new OnlinePairingId(d.Id), new TournamentId(d.TournamentId), new PreparationId(d.HostPreparationId),
        new ParticipantId(d.HostParticipantId), new ParticipantId(d.GuestParticipantId),
        d.HostPlayerIds.Select(i => new PlayerId(i)).ToList(), d.GuestPlayerIds.Select(i => new PlayerId(i)).ToList(),
        new ShareToken(d.Code), d.RunId, d.Moves.Select(ToDomain),
        d.HostPick?.Select(i => new PlayerId(i)).ToList(), d.GuestPick?.Select(i => new PlayerId(i)).ToList(),
        d.SeatKey, d.HostUser is { } h ? new UserId(h) : null, d.GuestUser is { } g ? new UserId(g) : null,
        d.GuestPreparationId is { } gp ? new PreparationId(gp) : null, d.HostSawHints, d.GuestSawHints, d.ResultAtHost,
        d.ResultAtGuest), d.Version);

    public static QuizInviteDoc ToDoc(QuizInvite q) => new()
    {
        Id = q.Id.Value, Version = q.Version, Token = q.Token.Value, Name = q.Name, CreatedAt = q.CreatedAt.UtcDateTime,
        Set = QuizSituations.Set,
        Answers = q.Answers.Select(a => new QuizAnswerDoc
            { Index = a.Index, Picks = a.Picks.ToList(), AnsweredAt = a.AnsweredAt.UtcDateTime }).ToList(),
    };

    public static QuizInvite ToDomain(QuizInviteDoc d) => WithVersion(new QuizInvite(new QuizInviteId(d.Id),
        new ShareToken(d.Token), d.Name, new DateTimeOffset(DateTime.SpecifyKind(d.CreatedAt, DateTimeKind.Utc)),
        d.Answers.Select(a => new QuizAnswer(a.Index, a.Picks,
            new DateTimeOffset(DateTime.SpecifyKind(a.AnsweredAt, DateTimeKind.Utc)))), d.Set), d.Version);

    public static PairingRecordDoc ToDoc(PairingRecord r) => new()
    {
        Id = r.Id, IsPractice = r.IsPractice, Kind = r.Kind.ToString(), TournamentId = r.TournamentId?.Value,
        Own = ToDoc(r.Own), Opponent = ToDoc(r.Opponent), Moves = r.Moves.Select(ToDoc).ToList(),
        RecordedAt = r.RecordedAt.UtcDateTime,
    };

    private static RecordedSideDoc ToDoc(RecordedSide s) => new()
    {
        TeamName = s.TeamName,
        Players = s.Players.Select(p => new RecordedPlayerDoc { Id = p.Id.Value, Name = p.Name, ArmyId = p.ArmyId }).ToList(),
        Scale = s.Scale.Select(l => new RatingLevelDoc { Key = l.Key, Label = l.Label, Color = l.Color, Score = l.Score }).ToList(),
        Ratings = s.Ratings.Select(c => new RecordedRatingDoc
            { Own = c.Own.Value, Opponent = c.Opponent.Value, Level = c.LevelKey, Score = c.Score }).ToList(),
        HintsShown = s.HintsShown, UserId = s.User?.Value, PreparationId = s.Preparation?.Value,
    };

    public static PairingRecord ToDomain(PairingRecordDoc d) => new(d.Id, Enum.Parse<PairingKind>(d.Kind),
        d.TournamentId is { } t ? new TournamentId(t) : null, ToDomain(d.Own), ToDomain(d.Opponent),
        d.Moves.Select(ToDomain).ToList(), new DateTimeOffset(DateTime.SpecifyKind(d.RecordedAt, DateTimeKind.Utc)));

    private static RecordedSide ToDomain(RecordedSideDoc s) => new(s.TeamName,
        s.Players.Select(p => new RecordedPlayer(new PlayerId(p.Id), p.Name, p.ArmyId)).ToList(),
        s.Scale.Select(l => new RatingLevel(l.Key, l.Label, l.Color, l.Score)).ToList(),
        s.Ratings.Select(c => new RecordedRating(new PlayerId(c.Own), new PlayerId(c.Opponent), c.Level, c.Score)).ToList(),
        s.HintsShown, s.UserId is { } u ? new UserId(u) : null,
        s.PreparationId is { } p ? new PreparationId(p) : null);

    private static PairingMoveDoc ToDoc(PairingMove m) => m switch
    {
        DefendersMove d => new() { Step = "defenders", Own = [d.Own.Value], Opponent = [d.Opponent.Value] },
        AttackersMove a => new() { Step = "attackers", Own = [a.OwnA.Value, a.OwnB.Value], Opponent = [a.OpponentA.Value, a.OpponentB.Value] },
        ChoicesMove c => new() { Step = "choices", Own = [c.OwnAccepts.Value], Opponent = [c.OpponentAccepts.Value] },
        _ => throw new ArgumentOutOfRangeException(nameof(m)),
    };

    public static PairingSession ToDomain(PairingSessionDoc d) => WithVersion(new PairingSession(
        new PairingSessionId(d.Id), new PreparationId(d.PreparationId), new ParticipantId(d.OpponentParticipantId),
        d.OwnPlayerIds.Select(i => new PlayerId(i)).ToList(),
        d.OpponentPlayerIds.Select(i => new PlayerId(i)).ToList(),
        d.Moves.Select(ToDomain), d.RunId, d.HintsShown, d.FromOnline, d.Revision), d.Version);

    private static PairingMove ToDomain(PairingMoveDoc m) => m.Step switch
    {
        "defenders" => new DefendersMove(new PlayerId(m.Own[0]), new PlayerId(m.Opponent[0])),
        "attackers" => new AttackersMove(new PlayerId(m.Own[0]), new PlayerId(m.Own[1]),
            new PlayerId(m.Opponent[0]), new PlayerId(m.Opponent[1])),
        "choices" => new ChoicesMove(new PlayerId(m.Own[0]), new PlayerId(m.Opponent[0])),
        _ => throw new InvalidOperationException($"Unknown pairing step '{m.Step}'."),
    };

    private static T WithVersion<T>(T aggregate, long version) where T : IAggregateRoot
    {
        aggregate.SetPersistedVersion(version);
        return aggregate;
    }
}
