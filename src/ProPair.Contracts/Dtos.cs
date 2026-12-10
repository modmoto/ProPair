using System.Text.Json.Serialization;

namespace ProPair.Contracts;

/// <summary>Demo tournament offered for import.</summary>
public sealed record SourceTournamentDto(string ExternalId, string Name, DateOnly? StartDate);

/// <summary>Tournament in our database (synced from New Recruit or a demo).</summary>
public sealed record TournamentSummaryDto(
    Guid Id, string ExternalId, string Name, int? TeamSize, DateOnly? StartDate, DateOnly? EndDate, int TeamCount,
    bool ListsVisible, DateTimeOffset? LastSyncedAt, bool IsDemo, int IncompleteTeams = 0, string Slug = "",
    bool IsSingle = false, string GameSystemId = "t9a");

public sealed record ImportTournamentRequest(string ExternalId);

/// <param name="ListChangedAt">Set when New Recruit delivered a different list: ratings and notes for this player started over.</param>
/// <param name="IsDummy">Placeholder for a missing player or list.</param>
/// <param name="ArmyIcon">Image of the army below img/armies/, if the game system has one.</param>
public sealed record PlayerDto(Guid Id, string Name, string ArmyId, string ArmyName, string ArmyShort, string ListText,
    DateTimeOffset? ListChangedAt = null, bool IsDummy = false, string? ArmyIcon = null,
    IReadOnlyList<Guid>? FormerIds = null, int? Mmr = null, string? Disposition = null, bool HasRules = true);

/// <param name="LeftOut">Players with a list who did not fit into the roster.</param>
public sealed record ParticipantDto(Guid Id, string Name, IReadOnlyList<PlayerDto> Players, IReadOnlyList<string>? LeftOut = null,
    string Slug = "");

public sealed record TournamentDto(
    Guid Id, string ExternalId, string Name, int? TeamSize, DateOnly? StartDate, IReadOnlyList<ParticipantDto> Participants,
    DateOnly? EndDate = null, bool ListsVisible = true, DateTimeOffset? LastSyncedAt = null, bool IsDemo = false,
    string Slug = "", bool IsShowcase = false, bool IsSingle = false);

public sealed record StartPreparationRequest(Guid ParticipantId);

/// <summary>Somebody who already prepares a team. Name null: unknown.</summary>
public sealed record TeamClaimDto(string? Name, DateTimeOffset LastActiveAt);

public sealed record PreparationCreatedDto(string TournamentSlug, string TeamSlug);

/// <summary>
/// What somebody may do in a preparation. A guest came with the invite link (rating, notes, PDF), a member signed in
/// and also pairs, an admin also manages people, the link and the preparation.
/// </summary>
public static class AccessRoles
{
    public const string Guest = "guest";
    public const string Member = "member";
    public const string Admin = "admin";
}

/// <summary>The demo tournament, where visitors pick a team.</summary>
public sealed record DemoDto(string Tournament);

public sealed record RatingLevelDto(string Key, string Label, string Color, decimal Score);

/// <param name="Complete">Nothing left to rate.</param>
public sealed record ProgressDto(int Rated, int Total, bool Complete);

/// <param name="Team">Progress of the whole team against this opponent.</param>
/// <param name="Mine">Progress of the asking player's row; null without ?me=.</param>
public sealed record OpponentDto(ParticipantDto Participant, ProgressDto Team, ProgressDto? Mine = null, string? Rating = null);

/// <param name="Role">See <see cref="AccessRoles"/>.</param>
/// <param name="MemberCount">For admins; 0 otherwise.</param>
/// <param name="CanLeave">False for the last admin.</param>
/// <param name="NotPlaying">The signed-in caller said they don't play: coach, NPC.</param>
/// <param name="TeamProgress">The whole team against all opponents.</param>
/// <param name="MyProgress">The asking player's rows against all opponents; null without ?me=.</param>
public sealed record PreparationDto(
    string TournamentName, int TeamSize, string Role,
    ParticipantDto Own, IReadOnlyList<OpponentDto> Opponents, IReadOnlyList<RatingLevelDto> Scale,
    Guid TournamentId = default, bool ListsVisible = true, DateTimeOffset? LastSyncedAt = null, bool IsDemo = false,
    string TournamentSlug = "", string? CallerName = null, Guid? MyPlayerId = null,
    int MemberCount = 0, bool IsShowcase = false,
    Guid PreparationId = default, bool CanDelete = false, bool CanLeave = false, bool NotPlaying = false,
    ProgressDto? TeamProgress = null, ProgressDto? MyProgress = null, bool IsSingle = false)
{
    [JsonIgnore] public bool IsGuest => Role == AccessRoles.Guest;
    [JsonIgnore] public bool IsAdmin => Role == AccessRoles.Admin;
}

public sealed record CellDto(Guid OwnPlayerId, Guid OpponentPlayerId, string LevelKey);

public sealed record MatrixDto(
    string TournamentName, bool IsGuest, bool IsDemo, ParticipantDto Own, ParticipantDto Opponent,
    IReadOnlyList<RatingLevelDto> Scale, IReadOnlyList<CellDto> Cells,
    IReadOnlyList<CellNoteDto> CellNotes, IReadOnlyList<PlayerNoteDto> PlayerNotes, IReadOnlyList<ListMarkDto> ListMarks,
    string TournamentSlug = "", string? CallerName = null, Guid? MyPlayerId = null, bool IsShowcase = false,
    bool NotPlaying = false, Guid PreparationId = default, bool IsSingle = false,
    IReadOnlyList<SavedCombatDto>? Combats = null);

/// <summary>Color: red | orange | yellow | green | blue | pink.</summary>
public sealed record ListMarkDto(Guid PlayerId, int LineIndex, string Color, string? Note, string Author, DateTimeOffset UpdatedAt);

/// <summary>Color null removes the mark. LineText guards against marking a line of a changed list.</summary>
public sealed record SetListMarkRequest(string LineText, string? Color, string? Note, string Author);

public sealed record WeaponPickDto(int Row, string Weapon, bool Later);

public sealed record CombatUnitDto(int Line, string LineText, string Name, int Models, bool Character,
    int? Width, int? X, int? File, bool Crush, IReadOnlyList<WeaponPickDto> Weapons);

public sealed record UnitBreakDto(string Name, double Chance);

public sealed record CombatSummaryDto(double OurScore, double TheirScore, double WoundsOnUs, double WoundsOnThem,
    double BreakChance, string? Holds, bool Wiped, double? OurBreakChance = null, bool Unstable = false, IReadOnlyList<string>? Rules = null,
    double? FirstWoundsOnUs = null, double? FirstWoundsOnThem = null, IReadOnlyList<UnitBreakDto>? Breaks = null);

public sealed record SavedCombatDto(Guid Id, Guid PlayerId, int Line, Guid OwnPlayerId, string Case,
    IReadOnlyList<CombatUnitDto> Ours, IReadOnlyList<CombatUnitDto> Theirs, CombatSummaryDto Result,
    string Outcome, string Verdict, string Author, DateTimeOffset UpdatedAt);

public sealed record SaveCombatRequest(Guid OwnPlayerId, string Case, IReadOnlyList<CombatUnitDto> Ours,
    IReadOnlyList<CombatUnitDto> Theirs, CombatSummaryDto Result, string Author);

public sealed record NoteDto(string Text, string Author, DateTimeOffset UpdatedAt);

public sealed record CellNoteDto(Guid OwnPlayerId, Guid OpponentPlayerId, NoteDto Note);

public sealed record PlayerNoteDto(Guid PlayerId, NoteDto Note);

/// <summary>Empty text removes the note.</summary>
public sealed record SetNoteRequest(string? Text, string Author);

public sealed record RatingChangeDto(string? OldLevelKey, string? NewLevelKey, string Author, DateTimeOffset At);

public sealed record SetRatingRequest(Guid OwnPlayerId, Guid OpponentPlayerId, string? LevelKey, string Author);

/// <param name="Code">Set where the app has to react to a refusal: "membersOnly".</param>
public sealed record ErrorDto(string Message, string? Code = null)
{
    public const string MembersOnly = "membersOnly";
}

public sealed record GameDto(Guid OwnPlayerId, Guid OpponentPlayerId, double Score);

/// <summary>An option in the current step. Expected/Worst are final totals (our view); Probability 0–1.</summary>
public sealed record MoveOptionDto(IReadOnlyList<Guid> Players, double Expected, double Worst, double Probability,
    double? Average = null, bool Top = false);

/// <summary>Step: defenders | attackers | choices.</summary>
public sealed record PredictedStepDto(int Round, string Step, IReadOnlyList<Guid> Own, IReadOnlyList<Guid> Opponent,
    double OwnProbability, double OpponentProbability);

public sealed record PredictedGameDto(int Round, Guid OwnPlayerId, Guid OpponentPlayerId, double Score);

/// <summary>Real points: most likely value, its probability (0–1), and the average.</summary>
public sealed record OutcomeDto(double Value, double Probability, double Mean);

public sealed record PredictedPathDto(MoveOptionDto Option, IReadOnlyList<PredictedStepDto> Steps,
    IReadOnlyList<PredictedGameDto> Games, double Total, OutcomeDto ThisRound, OutcomeDto Final);

/// <summary>How much a rating level counts in the avoid-minus decision (e.g. "-" 1.5, "0/-" 1.25).</summary>
public sealed record MinusFactorDto(string LevelKey, double Factor);

/// <param name="Mode">optimal | avoidminus. Weighting only affects the order; all shown values are real points.</param>
/// <param name="Expected">Value used for the decision (weighted in avoidminus) – not meant for display.</param>
public sealed record PairingAdviceDto(string Mode, IReadOnlyList<MinusFactorDto> MinusFactors, double Expected, IReadOnlyList<MoveOptionDto> Own, IReadOnlyList<MoveOptionDto> Opponent,
    IReadOnlyList<PredictedPathDto> TopPicks);

/// <summary>Step: defenders | attackers | choices. Own/Opponent: defender (1), attackers (2) or the accepted one (1).</summary>
public sealed record PairingMoveDto(string Step, IReadOnlyList<Guid> Own, IReadOnlyList<Guid> Opponent);

/// <summary>Full move list from a device; replaces the stored one if it was built on its revision.</summary>
/// <param name="BasedOn">The <see cref="PairingDto.Revision"/> the device built the list on.</param>
/// <param name="HintsShown">Recommendations were on screen while the moves were entered.</param>
public sealed record SyncMovesRequest(
    IReadOnlyList<PairingMoveDto> Moves, [property: JsonRequired] int BasedOn, bool HintsShown = false);

/// <summary>The answer (409) to a list built on an older revision: nothing was changed.</summary>
/// <param name="Current">The stored pairing.</param>
public sealed record PairingChangedDto(string Message, PairingDto Current);

/// <summary>Precomputed round-start values for offline advice. Keys/Values are parallel arrays.</summary>
public sealed record RoundValuesDto(string Mode, IReadOnlyList<Guid> OwnOrder, IReadOnlyList<Guid> OpponentOrder,
    IReadOnlyList<int> Keys, IReadOnlyList<double> Values);

public sealed record PairingDto(
    string TournamentName, bool IsGuest, ParticipantDto Own, ParticipantDto Opponent,
    IReadOnlyList<RatingLevelDto> Scale, IReadOnlyList<CellDto> Cells,
    string Step, int Round, IReadOnlyList<Guid> RemainingOwn, IReadOnlyList<Guid> RemainingOpponent,
    Guid? OwnDefender, Guid? OpponentDefender, IReadOnlyList<Guid> OwnAttackers, IReadOnlyList<Guid> OpponentAttackers,
    IReadOnlyList<GameDto> Games, double FixedScore, PairingAdviceDto? Advice,
    int UnratedCells, int MoveCount, IReadOnlyList<PairingMoveDto> Moves,
    IReadOnlyList<ListMarkDto>? ListMarks = null, IReadOnlyList<PlayerNoteDto>? PlayerNotes = null,
    IReadOnlyList<CellNoteDto>? CellNotes = null, string TournamentSlug = "", bool IsShowcase = false,
    Guid PreparationId = default, int Revision = 0, IReadOnlyList<SavedCombatDto>? Combats = null);

public sealed record DefendersRequest(Guid Own, Guid Opponent);

public sealed record AttackersRequest(IReadOnlyList<Guid> Own, IReadOnlyList<Guid> Opponent);

/// <summary>OwnAccepts: their attacker we take. OpponentAccepts: our attacker they take.</summary>
public sealed record ChoicesRequest(Guid OwnAccepts, Guid OpponentAccepts);

/// <summary>How the app signs in (public client, authorization code with PKCE).</summary>
public sealed record AuthConfigDto(string Authority, string ClientId, IReadOnlyList<string> Scopes);

/// <param name="Role">member | admin</param>
/// <param name="PlayerName">The player the user is in this team; null when not known.</param>
/// <param name="CanLeave">False for the last admin.</param>
public sealed record MyTeamDto(
    Guid PreparationId, string TournamentName, string TournamentSlug, DateOnly? StartDate, DateOnly? EndDate,
    string TeamName, string TeamSlug, string Role, string? PlayerName, bool CanLeave,
    Guid TournamentId = default, bool IsPinned = false, bool NotPlaying = false);

public sealed record MeDto(string DisplayName, IReadOnlyList<MyTeamDto> Teams, string? NewRecruitName = null);

/// <summary>Null or empty: the display name again.</summary>
public sealed record SetNewRecruitNameRequest(string? Name);

/// <summary>"That's me": the roster player the signed-in user is, or nobody who plays; neither removes the answer.</summary>
public sealed record SetMyPlayerRequest(Guid? PlayerId, bool NotPlaying = false);

public sealed record MemberDto(Guid UserId, string Name, bool IsAdmin, bool IsYou, bool CanRemove);

/// <summary>The one link into a preparation.</summary>
/// <param name="ExpiresAt">Null: until it is reset.</param>
public sealed record InviteLinkDto(string Token, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, bool IsExpired);

/// <summary>Who has access to a preparation; for admins.</summary>
/// <param name="Invite">Null: no link yet.</param>
public sealed record AccessDto(IReadOnlyList<MemberDto> Members, InviteLinkDto? Invite);

/// <param name="ValidDays">Null: no end.</param>
public sealed record InviteValidityRequest(int? ValidDays);

/// <summary>A user found by name: nothing but the name leaves the server.</summary>
public sealed record PersonDto(Guid UserId, string Name);

public sealed record SetMemberRequest(bool IsAdmin);

/// <summary>The copy the caller already has in the tournament of an invite.</summary>
/// <param name="Deletes">Giving it up deletes it: nobody else is in it.</param>
/// <param name="CanRelease">False for the last admin of a copy others are in.</param>
/// <param name="GoesSilently">Nothing would be lost, so nothing needs to be asked.</param>
public sealed record OtherCopyDto(string TeamName, string TeamSlug, bool Deletes, bool CanRelease, bool GoesSilently);

/// <summary>Where an invite link leads.</summary>
/// <param name="IsMember">Nothing to accept: the caller is in already, or it is the demo.</param>
public sealed record InviteDto(
    string TournamentName, string TournamentSlug, string TeamName, string TeamSlug, string? InvitedBy, bool IsMember,
    OtherCopyDto? Other = null, bool IsSingle = false);

/// <param name="Switch">Give up the other copy in this tournament.</param>
public sealed record AcceptInviteRequest(bool Switch = false);

public sealed record AcceptedInviteDto(string TournamentSlug, string TeamSlug);

/// <param name="Kind">opentournament | pickplayer | checknewlist | rate | open</param>
/// <param name="OpponentSlug">Set for checknewlist and rate.</param>
public sealed record NextStepDto(string Kind, string? OpponentName = null, string? OpponentSlug = null);

/// <summary>The tournament on top of the start page.</summary>
/// <param name="DaysUntil">Days until the first day; negative once begun, null without a date.</param>
public sealed record FeaturedTeamDto(
    Guid TournamentId, string TournamentName, string TournamentSlug, string TeamName, string TeamSlug, int? TeamSize,
    bool IsPinned, int? DaysUntil, bool Running, bool Over, ProgressDto Team, ProgressDto? Mine, NextStepDto Next);

/// <param name="Kind">pickplayer | newlist | unrated | listshidden</param>
/// <param name="Opponents">unrated: how many opponents are still open.</param>
public sealed record ToDoDto(
    string Kind, string TournamentName, string TournamentSlug, string TeamName, string TeamSlug,
    string? OpponentName, string? OpponentSlug, int Opponents);

public sealed record StartDto(bool HasTeams, FeaturedTeamDto? Featured, IReadOnlyList<ToDoDto> ToDos);

/// <summary>Null: show the most urgent tournament again.</summary>
public sealed record PinTournamentRequest(Guid? TournamentId);

// ---------- online pairing ----------

/// <summary>What does not change while an online pairing runs. Own = the team looking.</summary>
public sealed record OnlineSetupDto(string TournamentName, string TournamentSlug, ParticipantDto Own, ParticipantDto Opponent);

/// <summary>An invite link that has been claimed.</summary>
/// <param name="Name">Who claimed it; null without a sign-in.</param>
public sealed record SeatClaimDto(string? Name);

/// <summary>The state of an online pairing as one side may see it – never the other side's unrevealed pick.</summary>
/// <param name="Run">Changes when the pairing starts over.</param>
/// <param name="Moves">Revealed steps, own team first.</param>
/// <param name="Choosable">What this side may pick now; empty once locked in or finished.</param>
/// <param name="Locked">This side's locked pick of the current step.</param>
/// <param name="Opponent">waiting | joined | lost</param>
/// <param name="Code">The invite code – only for the inviting team.</param>
/// <param name="Claim">Set once that code has been claimed – only for the inviting team.</param>
public sealed record OnlineStateDto(
    Guid Run, IReadOnlyList<PairingMoveDto> Moves, IReadOnlyList<Guid> Choosable, int ChooseCount,
    IReadOnlyList<Guid>? Locked, bool OpponentLocked, string Opponent, string? Code = null, SeatClaimDto? Claim = null);

/// <param name="SeatKey">The guest's secret for every further call; null for the inviting team.</param>
public sealed record OnlineDto(OnlineSetupDto Setup, OnlineStateDto State, string? SeatKey = null);

/// <summary>Where an invite link leads.</summary>
/// <param name="YourSeat">The signed-in caller claimed it before.</param>
/// <param name="OwnLink">The signed-in caller is in the inviting team.</param>
public sealed record OnlineInviteDto(
    string TournamentName, string TournamentSlug, string HostTeamName, string HostTeamSlug,
    string GuestTeamName, string GuestTeamSlug, bool SeatTaken, bool YourSeat = false, bool OwnLink = false);

/// <param name="SeatKey">The key from an earlier join of this device.</param>
public sealed record JoinOnlineRequest(string? SeatKey);

/// <param name="Run">Run and Step (= number of revealed steps) say what the pick was made for.</param>
public sealed record LockInRequest(Guid Run, int Step, IReadOnlyList<Guid> Players, bool HintsShown = false);

// ---------- practice pairing ----------

/// <summary>A fully rated matrix of one of my teams to practise on.</summary>
public sealed record PracticeMatrixDto(string TournamentSlug, string TournamentName, string TeamSlug, string TeamName,
    string OpponentSlug, string OpponentName);

/// <summary>Our picks so far, one per step (defender: 1, attackers: 2, choice: the opponent attacker we take).</summary>
/// <param name="Hints">Also return what the app's strategies recommend for the next step.</param>
/// <param name="Players">Random practice only: team size (3, 5 or 8).</param>
/// <param name="Level">Random practice only: easy | medium | hard (how many bad matchups).</param>
public sealed record PracticeRequest(int Seed, IReadOnlyList<IReadOnlyList<Guid>> Picks, bool Hints = false,
    int Players = 8, string Level = "medium");

/// <summary>What one strategy (safe | optimal | avoidminus) recommends at a step (0 = first decision).</summary>
public sealed record PracticeHintDto(int StepIndex, string Mode, IReadOnlyList<Guid> Players);

public sealed record PracticeStepDto(int Round, string Step, IReadOnlyList<Guid> Ours, IReadOnlyList<Guid> Theirs);

/// <param name="Best">The best move at that point (= Ours if nothing was better).</param>
/// <param name="Loss">How much the best move would have brought more (≥ 0).</param>
public sealed record PracticeDecisionDto(int Round, string Step, IReadOnlyList<Guid> Ours, IReadOnlyList<Guid> Best, double Loss);

/// <param name="Perfect">The most this pairing could have brought against this opponent.</param>
/// <param name="TheirCells">How the opponent rated the games (from our side) – only shown afterwards.</param>
public sealed record PracticeResultDto(double Score, double Perfect, IReadOnlyList<PracticeDecisionDto> Decisions,
    IReadOnlyList<CellDto> TheirCells);

public sealed record PracticeDto(
    string Title, int Seed, ParticipantDto Own, ParticipantDto Opponent, IReadOnlyList<RatingLevelDto> Scale,
    IReadOnlyList<CellDto> Cells, string Step, int Round, IReadOnlyList<Guid> RemainingOwn, IReadOnlyList<Guid> RemainingOpponent,
    Guid? OwnDefender, Guid? OpponentDefender, IReadOnlyList<Guid> OwnAttackers, IReadOnlyList<Guid> OpponentAttackers,
    IReadOnlyList<GameDto> Games, IReadOnlyList<PracticeStepDto> Steps, PracticeResultDto? Result,
    IReadOnlyList<PracticeHintDto>? Hints = null);

// ----- Captain quiz: strong captains answer fixed situations (not part of the normal workflow) -----

/// <summary>Our team and the opponent's are addressed by position (0-based) in <c>Own</c> / <c>Opponent</c>.</summary>
public sealed record QuizGameDto(int Own, int Opponent);

/// <param name="Example">Number among the situations of its round (1-based), of <c>ExamplesInRound</c>.</param>
/// <param name="Step">defenders or attackers (the decision to make).</param>
/// <param name="Levels">Our rating of every game as an index into the scale, one row per own player.</param>
public sealed record QuizSituationDto(
    int Index, int Round, int Example, int ExamplesInRound, string Step, IReadOnlyList<PlayerDto> Own,
    IReadOnlyList<PlayerDto> Opponent, IReadOnlyList<IReadOnlyList<int>> Levels, IReadOnlyList<int> RemainingOwn,
    IReadOnlyList<int> RemainingOpponent, int? OwnDefender, int? OpponentDefender, IReadOnlyList<QuizGameDto> Games);

/// <param name="Picks">Positions: the defender or the two attackers.</param>
public sealed record QuizAnswerDto(int Index, IReadOnlyList<int> Picks);

public sealed record QuizRoundDto(int Round, int Answered, int Total);

/// <param name="Next">The first situation without an answer (null: all answered).</param>
public sealed record QuizDto(string Name, IReadOnlyList<RatingLevelDto> Scale, IReadOnlyList<QuizSituationDto> Situations,
    IReadOnlyList<QuizAnswerDto> Answers, IReadOnlyList<QuizRoundDto> Rounds, int? Next);

/// <summary>Where the person is after an answer.</summary>
public sealed record QuizProgressDto(IReadOnlyList<QuizRoundDto> Rounds, int? Next);

public sealed record AnswerQuizRequest(IReadOnlyList<int> Picks);

public sealed record CreateQuizInviteRequest(string Name);

public sealed record QuizInviteDto(Guid Id, string Name, string Token, int Answered, int Total, DateTimeOffset CreatedAt);

/// <param name="Finished">Links with all situations answered.</param>
/// <param name="Started">Some, but not all answered.</param>
/// <param name="NotStarted">Nothing answered yet.</param>
public sealed record QuizInviteListDto(IReadOnlyList<QuizInviteDto> Invites, int Finished, int Started, int NotStarted);

/// <summary>An invented player, for the export.</summary>
public sealed record QuizExportPlayerDto(int Position, string Name, string Army);

/// <param name="Step">defenders / attackers / choices.</param>
/// <param name="Ours">Our picks; in a choice: the opponent attacker we took.</param>
/// <param name="Theirs">Their picks; in a choice: our attacker they took.</param>
public sealed record QuizExportMoveDto(string Step, IReadOnlyList<int> Ours, IReadOnlyList<int> Theirs);

/// <summary>What one strategy would pick (positions and names).</summary>
public sealed record QuizExportPickDto(IReadOnlyList<int> Positions, IReadOnlyList<string> Names);

/// <param name="Scores">Our rating of every game in points (rows: own players, columns: opponent players).</param>
/// <param name="Options">Everything that can be picked.</param>
/// <param name="SafeTop">All options of "Play safe" that are equally good (more than one = tied).</param>
public sealed record QuizExportSituationDto(
    int Index, int Round, string Step, IReadOnlyList<QuizExportPlayerDto> Own, IReadOnlyList<QuizExportPlayerDto> Opponent,
    IReadOnlyList<IReadOnlyList<string>> Matrix, IReadOnlyList<IReadOnlyList<double>> Scores,
    IReadOnlyList<QuizExportMoveDto> PriorMoves, IReadOnlyList<QuizGameDto> FixedGames,
    IReadOnlyList<QuizExportPickDto> Options, QuizExportPickDto PlaySafe, QuizExportPickDto BestAverage,
    QuizExportPickDto AvoidMinus, IReadOnlyList<QuizExportPickDto> SafeTop, bool Tied);

/// <param name="Agrees">Which strategies' first option the person picked (play safe, best average, avoid minus).</param>
public sealed record QuizExportAnswerDto(int Situation, QuizExportPickDto Pick, DateTimeOffset AnsweredAt,
    bool AgreesPlaySafe, bool AgreesBestAverage, bool AgreesAvoidMinus);

public sealed record QuizExportInviteDto(string Name, DateTimeOffset CreatedAt, int Answered,
    IReadOnlyList<QuizExportAnswerDto> Answers);

/// <param name="Scale">The rating levels the matrices use (label and points).</param>
public sealed record QuizExportDto(DateTimeOffset ExportedAt, string About, IReadOnlyList<RatingLevelDto> Scale,
    IReadOnlyList<QuizExportSituationDto> Situations, IReadOnlyList<QuizExportInviteDto> Invites);

// ---------- export of the practice pairings ----------

/// <summary>A player of a recorded pairing, without the name.</summary>
public sealed record PracticeExportPlayerDto(int Position, string Army);

public sealed record PracticeExportGameDto(int Own, int Opponent);

/// <summary>One decision of the person. All picks are positions, in a choice step of the team whose attacker is taken.</summary>
/// <param name="Step">defenders / attackers / choices.</param>
/// <param name="Pick">What the person picked.</param>
/// <param name="TheirPick">What the computer picked at the same time.</param>
/// <param name="SafeTop">All options of "Play safe" that are equally good (more than one = tied).</param>
/// <param name="AgreesPlaySafe">The person picked the first option of "Play safe".</param>
public sealed record PracticeExportDecisionDto(
    int Round, string Step, IReadOnlyList<int> Pick, IReadOnlyList<int> TheirPick,
    IReadOnlyList<int> PlaySafe, IReadOnlyList<int> BestAverage, IReadOnlyList<int> AvoidMinus,
    IReadOnlyList<IReadOnlyList<int>> SafeTop, bool Tied,
    bool AgreesPlaySafe, bool AgreesBestAverage, bool AgreesAvoidMinus);

/// <param name="Kind">"random" (invented teams and matrix) or "matrix" (a matrix of one of the person's teams).</param>
/// <param name="Captain">The same number is the same person.</param>
/// <param name="HintsShown">The person saw what the strategies recommend.</param>
/// <param name="Scores">The person's rating of every game in points (rows: own players, columns: opponent players).</param>
/// <param name="OpponentScores">The computer's rating of the same games from its side (same rows and columns).</param>
/// <param name="Games">Every game paired, those that paired themselves at the end included.</param>
/// <param name="Score">What these games bring on the person's matrix.</param>
public sealed record PracticeExportPairingDto(
    string Kind, int? Captain, bool? HintsShown, DateTimeOffset PlayedAt, IReadOnlyList<RatingLevelDto> Scale,
    IReadOnlyList<PracticeExportPlayerDto> Own, IReadOnlyList<PracticeExportPlayerDto> Opponent,
    IReadOnlyList<IReadOnlyList<string>> Matrix, IReadOnlyList<IReadOnlyList<double>> Scores,
    IReadOnlyList<IReadOnlyList<double>> OpponentScores, IReadOnlyList<PracticeExportDecisionDto> Decisions,
    IReadOnlyList<PracticeExportGameDto> Games, double Score);

public sealed record PracticeExportDto(DateTimeOffset ExportedAt, string About, IReadOnlyList<PracticeExportPairingDto> Pairings);

// ---------- rules of army lists ----------

public sealed record ListToReadDto(string ArmyId, string ListText);

public sealed record ListRulesRequest(IReadOnlyList<ListToReadDto> Lists);

/// <summary>What can be opened in one army list.</summary>
/// <param name="Lines">Lines with something to tap.</param>
/// <param name="Cards">Everything the terms open, and everything those cards name.</param>
public sealed record ListRulesDto(IReadOnlyList<RuleLineDto> Lines, IReadOnlyDictionary<string, RuleCardDto> Cards);

public sealed record RuleLineDto(int Index, IReadOnlyList<RuleTermDto> Terms);

public sealed record RuleTermDto(int Start, int Length, string Card);

/// <param name="Profile">Of a unit or mount: its characteristics, rules and upgrades.</param>
public sealed record RuleCardDto(string Name, IReadOnlyList<RuleSectionDto> Sections,
    IReadOnlyList<ProfileSectionDto> Profile, UnitFactsDto? Unit = null);

/// <param name="Models">As the list line writes it (1 if it names none).</param>
/// <param name="Base">Of the rank-and-file model, "25×25", or empty.</param>
public sealed record UnitFactsDto(bool Character, int Models, string Base);

public sealed record RuleSectionDto(string Title, string Kind, IReadOnlyList<RuleFieldDto> Fields);

public sealed record RuleFieldDto(string Label, IReadOnlyList<TextRunDto> Text);

/// <summary>"\n" alone is a line break.</summary>
public sealed record TextRunDto(
    string Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Bold = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Italic = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Card = null);

/// <param name="Kind">"Global", "Defensive" or "Offensive".</param>
/// <param name="Rules">Rules of the whole block; offensive ones sit at their row.</param>
public sealed record ProfileSectionDto(string Kind, IReadOnlyList<ProfileRowDto> Rows, IReadOnlyList<RuleRefDto> Rules);

public sealed record ProfileRowDto(string Name, MountRefDto? Mount, IReadOnlyList<ProfileCellDto> Cells,
    IReadOnlyList<RuleRefDto> Rules, string Tags, bool OpenWeapon = false);

/// <param name="Upgrade">The mount was chosen; otherwise the unit always has it.</param>
public sealed record MountRefDto(string Name, string? Card, bool Upgrade);

/// <param name="Now">The value with equipment, upgrades and mount, where it differs from the printed one.</param>
/// <param name="Conditional">With the bonuses that only count sometimes (charge …), where they add something.</param>
public sealed record ProfileCellDto(string Label, string Value, string? Now, string? Conditional = null);

/// <param name="Upgrade">The unit only has it because of its upgrades.</param>
public sealed record RuleRefDto(string Name, string? Card, bool Upgrade);
