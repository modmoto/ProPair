using MongoDB.Bson.Serialization.Attributes;

namespace ProPair.Adapters.Mongo.Documents;

// Persistence models. Kept separate from the domain so the domain stays free of Mongo attributes.

public interface IVersionedDocument
{
    Guid Id { get; }
    long Version { get; set; }
}

public sealed class RatingLevelDoc
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Color { get; set; } = "";
    public decimal Score { get; set; }
}

public sealed class NoteDoc
{
    public string Text { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class PlayerNoteDoc
{
    public Guid PlayerId { get; set; }
    public NoteDoc Note { get; set; } = new();
}

public sealed class ListMarkDoc
{
    public Guid PlayerId { get; set; }
    public int LineIndex { get; set; }
    public string LineText { get; set; } = "";
    public string Color { get; set; } = "";
    public string? Note { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class CombatDoc
{
    public Guid Id { get; set; }
    public Guid PlayerId { get; set; }
    public Guid OwnPlayerId { get; set; }
    public string Case { get; set; } = "";
    public List<CombatUnitDoc> Ours { get; set; } = [];
    public List<CombatUnitDoc> Theirs { get; set; } = [];
    public double OurScore { get; set; }
    public double TheirScore { get; set; }
    public double WoundsOnUs { get; set; }
    public double WoundsOnThem { get; set; }
    public double BreakChance { get; set; }
    public List<UnitBreakDoc>? Breaks { get; set; }
    public string? Holds { get; set; }
    public bool Wiped { get; set; }
    public double? OurBreakChance { get; set; }
    public bool Unstable { get; set; }
    public List<string>? Rules { get; set; }
    public double? FirstWoundsOnUs { get; set; }
    public double? FirstWoundsOnThem { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class UnitBreakDoc
{
    public string Name { get; set; } = "";
    public double Chance { get; set; }
}

public sealed class CombatUnitDoc
{
    public int Line { get; set; }
    public string LineText { get; set; } = "";
    public string Name { get; set; } = "";
    public int Models { get; set; }
    public bool Character { get; set; }
    public int? Width { get; set; }
    public int? X { get; set; }
    public int? File { get; set; }
    public bool Crush { get; set; }
    public List<WeaponPickDoc> Weapons { get; set; } = [];
}

public sealed class WeaponPickDoc
{
    public int Row { get; set; }
    public string Weapon { get; set; } = "";
    public bool Later { get; set; }
}

public sealed class CellNoteDoc
{
    public Guid Own { get; set; }
    public Guid Opponent { get; set; }
    public NoteDoc Note { get; set; } = new();
}

public sealed class TeamDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public string Name { get; set; } = "";
    public List<RatingLevelDoc> DefaultRatingScale { get; set; } = [];
}

public sealed class PlayerDoc
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string ArmyId { get; set; } = "";
    public string ListText { get; set; } = "";
    public DateTimeOffset? ListChangedAt { get; set; }
    public bool IsDummy { get; set; }
    public List<Guid>? FormerIds { get; set; }
}

public sealed class ParticipantDoc
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public List<PlayerDoc> Roster { get; set; } = [];
    public List<string>? LeftOut { get; set; }
    public string Slug { get; set; } = "";
}

public sealed class TournamentDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public string ExternalId { get; set; } = "";
    public string Name { get; set; } = "";
    public string GameSystemId { get; set; } = "";
    public int? TeamSize { get; set; }
    public bool IsSingle { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool ListsVisible { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }
    public List<ParticipantDoc> Participants { get; set; } = [];
    public string Slug { get; set; } = "";
    public List<string> PreviousSlugs { get; set; } = [];
}

public sealed class PreparationDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public Guid TeamId { get; set; }
    public Guid TournamentId { get; set; }
    public Guid OwnParticipantId { get; set; }
    public List<RatingLevelDoc> RatingScale { get; set; } = [];
    public InviteDoc? Invite { get; set; }
    public List<PlayerNoteDoc> PlayerNotes { get; set; } = [];
    public List<ListMarkDoc> ListMarks { get; set; } = [];
    public List<CombatDoc> Combats { get; set; } = [];
    public List<MemberDoc> Members { get; set; } = [];
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class InviteDoc
{
    public string Token { get; set; } = "";
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
}

public sealed class MemberDoc
{
    public Guid UserId { get; set; }
    public bool IsAdmin { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}

public sealed class PlayerLinkDoc
{
    public Guid PreparationId { get; set; }
    public string PlayerName { get; set; } = "";
}

public sealed class UserDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public string Subject { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public Guid? PinnedTournamentId { get; set; }
    public string? NewRecruitName { get; set; }
    public List<PlayerLinkDoc> PlayerLinks { get; set; } = [];
}

public sealed class CellDoc
{
    public Guid Own { get; set; }
    public Guid Opponent { get; set; }
    public string Level { get; set; } = "";
}

public sealed class RatingChangeDoc
{
    public Guid Own { get; set; }
    public Guid Opponent { get; set; }
    public string? Old { get; set; }
    public string? New { get; set; }
    public string Author { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

public sealed class MatrixDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public Guid PreparationId { get; set; }
    public Guid OpponentParticipantId { get; set; }
    public List<Guid> OwnPlayerIds { get; set; } = [];
    public List<Guid> OpponentPlayerIds { get; set; } = [];
    public List<CellDoc> Cells { get; set; } = [];
    public List<RatingChangeDoc> History { get; set; } = [];
    public List<CellNoteDoc> Notes { get; set; } = [];
}

public sealed class PairingMoveDoc
{
    public string Step { get; set; } = "";   // "defenders" | "attackers" | "choices"
    public List<Guid> Own { get; set; } = [];
    public List<Guid> Opponent { get; set; } = [];
}

public sealed class PairingSessionDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public Guid PreparationId { get; set; }
    public Guid OpponentParticipantId { get; set; }
    public List<Guid> OwnPlayerIds { get; set; } = [];
    public List<Guid> OpponentPlayerIds { get; set; } = [];
    public List<PairingMoveDoc> Moves { get; set; } = [];
    public Guid? RunId { get; set; }
    public bool HintsShown { get; set; }
    public bool FromOnline { get; set; }
    public int Revision { get; set; }
}

public sealed class OnlinePairingDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public Guid TournamentId { get; set; }
    public Guid HostPreparationId { get; set; }
    public Guid HostParticipantId { get; set; }
    public Guid GuestParticipantId { get; set; }
    public List<Guid> HostPlayerIds { get; set; } = [];
    public List<Guid> GuestPlayerIds { get; set; } = [];
    public string Code { get; set; } = "";
    public Guid RunId { get; set; }
    public List<PairingMoveDoc> Moves { get; set; } = [];
    public List<Guid>? HostPick { get; set; }
    public List<Guid>? GuestPick { get; set; }
    public string? SeatKey { get; set; }
    public Guid? HostUser { get; set; }
    public Guid? GuestUser { get; set; }
    public Guid? GuestPreparationId { get; set; }
    public bool HostSawHints { get; set; }
    public bool GuestSawHints { get; set; }
    public bool ResultAtHost { get; set; }
    public bool ResultAtGuest { get; set; }
}

public sealed class RecordedPlayerDoc
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string ArmyId { get; set; } = "";
}

public sealed class RecordedRatingDoc
{
    public Guid Own { get; set; }
    public Guid Opponent { get; set; }
    public string Level { get; set; } = "";
    public decimal Score { get; set; }
}

public sealed class RecordedSideDoc
{
    public string TeamName { get; set; } = "";
    public List<RecordedPlayerDoc> Players { get; set; } = [];
    public List<RatingLevelDoc> Scale { get; set; } = [];
    public List<RecordedRatingDoc> Ratings { get; set; } = [];
    public bool? HintsShown { get; set; }
    public Guid? UserId { get; set; }
    public Guid? PreparationId { get; set; }
}

/// <summary>A finished pairing, collection "pairingRecords". Filter on IsPractice to tell practice from real ones.</summary>
public sealed class PairingRecordDoc
{
    [BsonId] public Guid Id { get; set; }
    public bool IsPractice { get; set; }
    public string Kind { get; set; } = "";
    public Guid? TournamentId { get; set; }
    public RecordedSideDoc Own { get; set; } = new();
    public RecordedSideDoc Opponent { get; set; } = new();
    public List<PairingMoveDoc> Moves { get; set; } = [];
    public DateTime RecordedAt { get; set; }
}

public sealed class QuizAnswerDoc
{
    public int Index { get; set; }
    public List<int> Picks { get; set; } = [];
    public DateTime AnsweredAt { get; set; }
}

/// <summary>A link of the captain quiz with its answers, collection "quizInvites".</summary>
public sealed class QuizInviteDoc : IVersionedDocument
{
    [BsonId] public Guid Id { get; set; }
    public long Version { get; set; }
    public string Token { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    /// <summary>The set of situations the answers belong to.</summary>
    public int Set { get; set; }
    public List<QuizAnswerDoc> Answers { get; set; } = [];
}

public sealed class RulesDoc
{
    [BsonId] public string Id { get; set; } = "";
    public string Revision { get; set; } = "";
    public string Json { get; set; } = "";
}

public sealed class MeleeSpreadDoc
{
    [BsonId] public string Key { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime CalculatedAt { get; set; }
}

/// <summary>The results of one tournament as JSON: they are read and replaced as a whole.</summary>
public sealed class GameResultsDoc
{
    [BsonId] public Guid TournamentId { get; set; }
    public string Json { get; set; } = "";
    public DateTime FetchedAt { get; set; }
}

public sealed class ForeignNamesDoc
{
    [BsonId] public string Language { get; set; } = "";
    public string Json { get; set; } = "";
}

public sealed class PlayerMmrDoc
{
    [BsonId] public string Key { get; set; } = "";
    public string GameSystemId { get; set; } = "";
    public int Mmr { get; set; }
}
