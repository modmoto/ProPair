using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using ProPair.Application;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Contracts;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Melee;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;
using ProPair.Domain.Pairing.Practice;
using ProPair.Domain.Preparations;

namespace ProPair.Adapters.Rest;

internal static class Endpoints
{
    public static void MapProPairApi(this IEndpointRouteBuilder app, bool development)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/auth-config", (AuthOptions auth) => new AuthConfigDto(auth.Authority, auth.ClientId,
            ["openid", "profile", "email", "roles", auth.Audience, "offline_access"])); // a refresh token

        MapProfile(api.MapGroup("/me").RequireAuthorization());
        // signing out also closes the dashboard in this browser; needs no sign-in, it only takes away
        api.MapDelete("/dashboard-session", async (HttpContext context) =>
        {
            await context.SignOutAsync(Auth.Dashboard);
            return Results.NoContent();
        });
        MapAdmin(api.MapGroup("/admin").RequireAuthorization(Auth.Admin));

        MapQuiz(api.MapGroup("/quiz"));

        // demo tournaments (fake source); real ones arrive through the sync process
        api.MapGet("/source-tournaments", async (SearchSourceTournaments uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(ct)).Select(t => new SourceTournamentDto(t.ExternalId, t.Name, t.StartDate)));

        // behind the pages /demo and /demo-single: the demo tournaments, created on the first call; open to everybody
        var demo = api.MapGroup("/demo");
        demo.MapPost("", async (OpenDemo uc, CancellationToken ct) => new DemoDto((await uc.ExecuteAsync(ct)).Slug));
        demo.MapPost("/single", async (OpenDemo uc, CancellationToken ct) => new DemoDto((await uc.SinglesAsync(ct)).Slug));
        // picking a team: its shared preparation, created and rated on the first visit
        demo.MapPost("/teams/{participantId:guid}", async (Guid participantId, OpenDemoTeam uc, CancellationToken ct) =>
        {
            var opened = await uc.ExecuteAsync(new ParticipantId(participantId), ct);
            return new PreparationCreatedDto(opened.Tournament.Slug, opened.Own.Slug);
        });
        // back to the start, all preparations of the demos (also every Monday, see the sync process)
        demo.MapPost("/reset", async (ResetDemo uc, CancellationToken ct) =>
        {
            await uc.ExecuteAsync(ct);
            return Results.NoContent();
        });

        // demo tournaments for development; in production only admins
        var import = api.MapPost("/tournaments/import", async (ImportTournamentRequest req, ImportTournament uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(req.ExternalId, ct: ct) ?? throw new NotFoundException("Team tournament")).ToDto());
        if (!development) import.RequireAuthorization(Auth.Admin);

        // what can be opened in army lists; the lists travel along, so it fits every view that shows one
        api.MapPost("/rules/lists", async (ListRulesRequest req, AnnotateLists uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(Input.Each(req.Lists, "lists").Select(l => new ListRequest(l.ArmyId, l.ListText)).ToList(), ct))
            .Select(l => l.ToDto()));

        api.MapPost("/melee/spread", (MeleeCombat combat, GetMeleeSpread uc, CancellationToken ct) => uc.ExecuteAsync(combat, ct))
            .WithMetadata(new RequestSizeLimitAttribute(300_000));

        api.MapGet("/tournaments", async (ListTournaments uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(ct)).Select(t => t.ToSummaryDto()));

        api.MapGet("/tournaments/{slug}", async (string slug, GetTournament uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(slug, ct)).ToDto());

        // "update from New Recruit"
        api.MapPost("/tournaments/{id:guid}/sync", async (Guid id, RequestTournamentSync uc, CancellationToken ct) =>
        {
            await uc.ExecuteAsync(new TournamentId(id), ct);
            return Results.Accepted();
        }).RequireAuthorization(Auth.Admin);

        // who already prepares this team – asked before another copy is made
        api.MapGet("/tournaments/{id:guid}/teams/{participantId:guid}/claims",
            async (Guid id, Guid participantId, Caller caller, ListTeamClaims uc, CancellationToken ct) =>
                (await uc.ExecuteAsync(new TournamentId(id), new ParticipantId(participantId), caller.User, ct))
                .Select(c => new TeamClaimDto(c.Name, c.LastActiveAt)));

        api.MapPost("/tournaments/{id:guid}/preparations",
            async (Guid id, StartPreparationRequest req, Caller caller, StartPreparation uc, CancellationToken ct) =>
            {
                var started = await uc.ExecuteAsync(new TournamentId(id), new ParticipantId(req.ParticipantId),
                    caller.Required, ct);
                return new PreparationCreatedDto(started.Tournament.Slug, started.Own.Slug);
            }).RequireAuthorization();

        MapPreparation(api.MapGroup("/preparations/{tour}/{team}"));
        MapOnlineHost(api.MapGroup("/preparations/{tour}/{team}/matrices/{opp}/online"));
        MapOnlineGuest(api.MapGroup("/online/{code}"));
        MapSharing(api.MapGroup("/preparations/{tour}/{team}"));
        MapInvites(api.MapGroup("/invites/{token}"));
    }

    /// <summary>The invite link: what it says (open to whoever holds it), and accepting it.</summary>
    private static void MapInvites(RouteGroupBuilder invite)
    {
        invite.MapGet("", async (string token, Caller caller, GetInvite uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(token, caller.User, ct)).ToDto());

        invite.MapPost("/accept",
            async (string token, AcceptInviteRequest req, Caller caller, AcceptInvite uc, CancellationToken ct) =>
            {
                var (tournament, team) = await uc.ExecuteAsync(token, caller.Required, req.Switch, ct);
                return new AcceptedInviteDto(tournament.Slug, team.Slug);
            }).RequireAuthorization();
    }

    /// <summary>Who has access to a preparation, and changing it. For admins; a member may remove themselves.</summary>
    private static void MapSharing(RouteGroupBuilder prep)
    {
        prep.MapGet("/access", async ([AsParameters] Address at, GetAccess uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, ct)).ToDto());

        // makes the invite link, or resets it
        prep.MapPost("/invite",
            async ([AsParameters] Address at, InviteValidityRequest req, CreateInviteLink uc, CancellationToken ct) =>
                (await uc.ExecuteAsync(at.Ref, Validity(req), ct)).ToDto(isExpired: false));

        prep.MapPut("/invite/expiry",
            async ([AsParameters] Address at, InviteValidityRequest req, SetInviteExpiry uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(at.Ref, Validity(req), ct);
                return Results.NoContent();
            });

        // ?q= at least three letters of a display name; names only
        prep.MapGet("/people", async ([AsParameters] Address at, string? q, SearchPeople uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, q, ct)).Select(u => new PersonDto(u.Id.Value, u.DisplayName)))
            .RequireAuthorization();

        prep.MapPut("/members/{userId:guid}",
            async ([AsParameters] Address at, Guid userId, SetMemberRequest req, SetMemberAccess uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(at.Ref, new UserId(userId), req.IsAdmin, ct);
                return Results.NoContent();
            });

        prep.MapDelete("/members/{userId:guid}",
            async ([AsParameters] Address at, Guid userId, RemoveMember uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(at.Ref, new UserId(userId), ct);
                return Results.NoContent();
            });
    }

    private static TimeSpan? Validity(InviteValidityRequest req) => req.ValidDays switch
    {
        null => null,
        > 0 and <= 365 => TimeSpan.FromDays(req.ValidDays.Value),
        _ => throw new DomainException("A link is valid for 1 to 365 days, or without end."),
    };

    /// <summary>The signed-in user's own things.</summary>
    private static void MapProfile(RouteGroupBuilder me)
    {
        me.MapGet("", async (Caller caller, GetProfile uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(caller.Required, ct)).ToDto(caller.Required));

        // how well I predicted my games, over all tournaments
        me.MapGet("/accuracy", async (Caller caller, GetMyAccuracy uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(caller.Required, ct)).ToDto());

        // featured tournament and to-dos across all my teams
        me.MapGet("/start", async (Caller caller, GetStartPage uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(caller.Required, ct)).ToDto());

        // fully rated matrices of my teams to practise pairing on
        me.MapGet("/practice", async (Caller caller, ListPracticeMatrices uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(caller.Required, ct)).Select(e => e.ToDto()).ToList());

        // practice on a random matrix: the client keeps the picks and sends them all every time
        me.MapPost("/practice/random", async (PracticeRequest req, Caller caller, PlayPractice uc, CancellationToken ct) =>
            (await uc.RandomAsync(req.Seed, Picks(req), req.Hints, caller.Required.Id, req.Players, Level(req), ct)).ToDto());

        me.MapPut("/new-recruit-name",
            async (SetNewRecruitNameRequest req, Caller caller, SetNewRecruitName uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(caller.Required, req.Name, ct);
                return Results.NoContent();
            });

        me.MapPut("/pinned", async (PinTournamentRequest req, Caller caller, PinTournament uc, CancellationToken ct) =>
        {
            await uc.ExecuteAsync(caller.Required, req.TournamentId is { } id ? new TournamentId(id) : null, ct);
            return Results.NoContent();
        });

        me.MapDelete("/teams/{preparationId:guid}",
            async (Guid preparationId, Caller caller, LeaveTeam uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(caller.Required, new PreparationId(preparationId), ct);
                return Results.NoContent();
            });
    }

    private static void MapAdmin(RouteGroupBuilder admin)
    {
        admin.MapPost("/sync", (RequestUpcomingSync uc) =>
        {
            uc.Execute();
            return Results.Accepted();
        });

        // everything stored is thrown away, then synced again
        admin.MapPost("/reset-database", (RequestDatabaseReset uc) =>
        {
            uc.Execute();
            return Results.Accepted();
        });

        // captain quiz links: one per person, with progress; export of all answers as JSON
        admin.MapPost("/quiz", async (CreateQuizInviteRequest req, CreateQuizInvite uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(req.Name, ct)).ToDto());

        admin.MapGet("/quiz", async (ListQuizInvites uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(ct)).ToDto());

        admin.MapDelete("/quiz/{id:guid}", async (Guid id, DeleteQuizInvite uc, CancellationToken ct) =>
        {
            await uc.ExecuteAsync(new Domain.Pairing.Quiz.QuizInviteId(id), ct);
            return Results.NoContent();
        });

        admin.MapGet("/quiz/export", async (ExportQuiz uc, IClock clock, CancellationToken ct) =>
        {
            var json = JsonSerializer.SerializeToUtf8Bytes((await uc.ExecuteAsync(ct)).ToExportDto(clock.Now), ExportJson);
            return Results.File(json, "application/json", $"captain-quiz-{clock.Now:yyyy-MM-dd}.json");
        });

        // every finished practice pairing as JSON, without names
        admin.MapGet("/practice/export", async (ExportPracticePairings uc, IClock clock, CancellationToken ct) =>
        {
            var json = JsonSerializer.SerializeToUtf8Bytes((await uc.ExecuteAsync(ct)).ToExportDto(clock.Now), ExportJson);
            return Results.File(json, "application/json", $"practice-pairings-{clock.Now:yyyy-MM-dd}.json");
        });

        // lets this browser open /hangfire for a while
        admin.MapPost("/dashboard-session", async (HttpContext context) =>
        {
            await context.SignInAsync(Auth.Dashboard, Auth.ForDashboard(context.User));
            return Results.NoContent();
        });
    }

    /// <summary>The captain quiz of one link: the token is the key, no sign-in.</summary>
    private static void MapQuiz(RouteGroupBuilder quiz)
    {
        quiz.MapGet("/{token}", async (string token, GetQuiz uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(token, ct)).ToQuizDto());

        // answering a situation again replaces the answer
        quiz.MapPut("/{token}/answers/{index:int}", async (string token, int index, AnswerQuizRequest req, AnswerQuiz uc, CancellationToken ct) =>
        {
            var invite = await uc.ExecuteAsync(token, index, req.Picks ?? throw new DomainException("Pick something."), ct);
            return invite.ToProgressDto();
        });
    }

    private static readonly JsonSerializerOptions ExportJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>One preparation. ?k={link token} or a signed-in member is what lets the caller in.</summary>
    private static void MapPreparation(RouteGroupBuilder prep)
    {
        // ?me={own player id} adds that player's progress and sorts their unfinished opponents first
        prep.MapGet("", async ([AsParameters] Address at, Guid? me, GetPreparation uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, me is { } id ? new PlayerId(id) : null, ct)).ToDto());

        // how well the team predicted its games, once the results are in
        // ?author= shows only what one person rated (the ranking stays complete)
        prep.MapGet("/accuracy", async ([AsParameters] Address at, string? author, GetTeamAccuracy uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, author, ct)).ToDto());

        prep.MapGet("/matrices/{opp}",
            async ([AsParameters] Address at, string opp, GetMatrix uc, GetOpponentMmr mmr, CancellationToken ct) =>
            {
                var view = await uc.ExecuteAsync(at.Ref, opp, ct);
                return view.ToDto(await mmr.ExecuteAsync(view, ct));
            });

        // practice pairing on this matrix (stateless: all picks so far in every call)
        prep.MapPost("/matrices/{opp}/practice",
            async ([AsParameters] Address at, string opp, PracticeRequest req, PlayPractice uc, CancellationToken ct) =>
                (await uc.FromMatrixAsync(at.Ref, opp, req.Seed, Picks(req), req.Hints, ct)).ToDto());

        // an admin deletes the preparation
        prep.MapDelete("", async ([AsParameters] Address at, DeletePreparation uc, CancellationToken ct) =>
        {
            await uc.ExecuteAsync(at.Ref, ct);
            return Results.NoContent();
        });

        // "that's me" of a signed-in user
        prep.MapPut("/me", async ([AsParameters] Address at, SetMyPlayerRequest req, SetMyPlayer uc, CancellationToken ct) =>
        {
            await uc.ExecuteAsync(at.Ref, req.PlayerId is { } id ? new PlayerId(id) : null, req.NotPlaying, ct);
            return Results.NoContent();
        }).RequireAuthorization();

        prep.MapPut("/matrices/{opp}/cells",
            async ([AsParameters] Address at, string opp, SetRatingRequest req, SetRating uc, CancellationToken ct) =>
            {
                var cell = new CellKey(new PlayerId(req.OwnPlayerId), new PlayerId(req.OpponentPlayerId));
                await uc.ExecuteAsync(at.Ref, opp, cell, req.LevelKey, req.Author, ct);
                return Results.NoContent();
            });

        prep.MapPut("/matrices/{opp}/cells/{own:guid}/{them:guid}/note",
            async ([AsParameters] Address at, string opp, Guid own, Guid them, SetNoteRequest req, SetCellNote uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(at.Ref, opp, new CellKey(new PlayerId(own), new PlayerId(them)),
                    req.Text, req.Author, ct);
                return Results.NoContent();
            });

        prep.MapGet("/matrices/{opp}/cells/{own:guid}/{them:guid}/history",
            async ([AsParameters] Address at, string opp, Guid own, Guid them, GetCellHistory uc, CancellationToken ct) =>
                (await uc.ExecuteAsync(at.Ref, opp, new CellKey(new PlayerId(own), new PlayerId(them)), ct))
                .Select(h => new RatingChangeDto(h.OldLevelKey, h.NewLevelKey, h.Author, h.OccurredAt)));

        prep.MapPut("/players/{playerId:guid}/note",
            async ([AsParameters] Address at, Guid playerId, SetNoteRequest req, SetPlayerNote uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(at.Ref, new PlayerId(playerId), req.Text, req.Author, ct);
                return Results.NoContent();
            });

        prep.MapPut("/players/{playerId:guid}/marks/{lineIndex:int}",
            async ([AsParameters] Address at, Guid playerId, int lineIndex, SetListMarkRequest req, SetListMark uc, CancellationToken ct) =>
            {
                MarkColor? color = req.Color is null ? null
                    : Enum.TryParse<MarkColor>(req.Color, ignoreCase: true, out var c) ? c
                    : throw new DomainException($"Unknown color '{req.Color}'.");
                await uc.ExecuteAsync(at.Ref, new PlayerId(playerId), lineIndex, req.LineText, color, req.Note, req.Author, ct);
                return Results.NoContent();
            });

        prep.MapPut("/players/{playerId:guid}/combats",
            async ([AsParameters] Address at, Guid playerId, SaveCombatRequest req, SaveCombat uc, CancellationToken ct) =>
            {
                if (!Enum.TryParse<CombatCase>(req.Case, ignoreCase: true, out var fight) || !Enum.IsDefined(fight))
                    throw new DomainException($"Unknown case '{req.Case}'.");
                await uc.ExecuteAsync(at.Ref, new PlayerId(playerId), new PlayerId(req.OwnPlayerId), fight,
                    Units(req.Ours), Units(req.Theirs), Summary(req.Result), req.Author, ct);
                return Results.NoContent();
            });

        prep.MapDelete("/players/{playerId:guid}/combats/{id:guid}",
            async ([AsParameters] Address at, Guid playerId, Guid id, RemoveCombat uc, CancellationToken ct) =>
            {
                await uc.ExecuteAsync(at.Ref, new PlayerId(playerId), id, ct);
                return Results.NoContent();
            });

        prep.MapPost("/matrices/{opp}/demo-fill",
            async ([AsParameters] Address at, string opp, FillDemoRatings fill, GetMatrix get, GetOpponentMmr mmr,
                CancellationToken ct) =>
            {
                await fill.ExecuteAsync(at.Ref, opp, ct);
                var view = await get.ExecuteAsync(at.Ref, opp, ct);
                return view.ToDto(await mmr.ExecuteAsync(view, ct));
            });

        // offline PDF; ?opponent=…&opponent=… limits it to these teams, ?summary=true to their overview pages
        prep.MapGet("/export.pdf",
            async ([AsParameters] Address at, Guid[]? opponent, bool? summary, ExportPreparationPdf uc,
                CancellationToken ct) =>
            {
                var selected = (opponent ?? []).Select(id => new ParticipantId(id)).ToList();
                var file = await uc.ExecuteAsync(at.Ref, selected, summary ?? false, ct);
                return Results.File(file.Content, "application/pdf", file.FileName);
            });

        var pairing = prep.MapGroup("/matrices/{opp}/pairing");

        // ?advice=optimal|avoidminus adds recommendations (only when the UI shows them)
        pairing.MapGet("", async ([AsParameters] Address at, string opp, string? advice, GetPairing uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, opp, Mode(advice), ct)).ToDto());

        pairing.MapPost("/defenders", ([AsParameters] Address at, string opp, string? advice, DefendersRequest req, PlayPairingMove uc, CancellationToken ct) =>
            Play(uc, at.Ref, opp, new DefendersMove(new PlayerId(req.Own), new PlayerId(req.Opponent)), Mode(advice), ct));

        pairing.MapPost("/attackers", ([AsParameters] Address at, string opp, string? advice, AttackersRequest req, PlayPairingMove uc, CancellationToken ct) =>
        {
            if (req.Own?.Count != 2 || req.Opponent?.Count != 2) throw new DomainException("Two attackers per team are required.");
            return Play(uc, at.Ref, opp, new AttackersMove(new PlayerId(req.Own[0]), new PlayerId(req.Own[1]),
                new PlayerId(req.Opponent[0]), new PlayerId(req.Opponent[1])), Mode(advice), ct);
        });

        pairing.MapPost("/choices", ([AsParameters] Address at, string opp, string? advice, ChoicesRequest req, PlayPairingMove uc, CancellationToken ct) =>
            Play(uc, at.Ref, opp, new ChoicesMove(new PlayerId(req.OwnAccepts), new PlayerId(req.OpponentAccepts)), Mode(advice), ct));

        pairing.MapPost("/undo", async ([AsParameters] Address at, string opp, string? advice, UndoPairingMove uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, opp, Mode(advice), ct)).ToDto());

        // local-first clients: send the whole move list whenever the network is there
        // 409 with the stored pairing: the list was built on an older revision
        pairing.MapPut("/moves", async ([AsParameters] Address at, string opp, SyncMovesRequest req, SyncPairingMoves uc, CancellationToken ct) =>
        {
            var saved = await uc.ExecuteAsync(at.Ref, opp, Input.Each(req.Moves, "moves").Select(m => m.ToDomain()).ToList(),
                req.BasedOn, req.HintsShown, ct);
            return saved.Refused
                ? Results.Json(new PairingChangedDto("The pairing was changed meanwhile.", saved.View.ToDto()),
                    statusCode: StatusCodes.Status409Conflict)
                : Results.Ok(saved.View.ToDto());
        });

        // precomputed round values so the device can recommend offline (?mode=safe|optimal|avoidminus)
        pairing.MapGet("/values", async ([AsParameters] Address at, string opp, string? mode, GetRoundValues uc, CancellationToken ct) =>
        {
            var adviceMode = Mode(mode ?? "optimal") ?? AdviceMode.Optimal;
            var (values, own, theirs) = await uc.ExecuteAsync(at.Ref, opp, adviceMode, ct);
            var ordered = values.Values.OrderBy(kv => kv.Key).ToList();
            return new RoundValuesDto(adviceMode.ToString().ToLowerInvariant(), own.Select(p => p.Value).ToList(),
                theirs.Select(p => p.Value).ToList(), ordered.Select(kv => kv.Key).ToList(), ordered.Select(kv => kv.Value).ToList());
        });

        pairing.MapPost("/restart", async ([AsParameters] Address at, string opp, RestartPairing uc, CancellationToken ct) =>
            (await uc.ExecuteAsync(at.Ref, opp, ct)).ToDto());
    }

    /// <summary>Online pairing, the inviting team's side: needs edit rights on its preparation.</summary>
    private static void MapOnlineHost(RouteGroupBuilder online)
    {
        // "create online pairing link" – asked again it returns the same pairing
        online.MapPost("", async ([AsParameters] Address at, string opp, HostOnlinePairing uc, CancellationToken ct) =>
            (await uc.CreateAsync(at.Ref, opp, ct)).ToDto());

        // polled every second or two
        online.MapGet("", async ([AsParameters] Address at, string opp, HostOnlinePairing uc, CancellationToken ct) =>
            (await uc.GetAsync(at.Ref, opp, ct)).ToStateDto());

        online.MapPost("/lock",
            async ([AsParameters] Address at, string opp, LockInRequest req, HostOnlinePairing uc, CancellationToken ct) =>
                (await uc.LockInAsync(at.Ref, opp, req.Run, req.Step, Players(req), req.HintsShown, ct)).ToStateDto());

        online.MapPost("/reset-seat", async ([AsParameters] Address at, string opp, HostOnlinePairing uc, CancellationToken ct) =>
            (await uc.ResetSeatAsync(at.Ref, opp, ct)).ToStateDto());
    }

    /// <summary>Online pairing, the invited team's side: the invite code, then the key of its seat (header X-Seat).</summary>
    private static void MapOnlineGuest(RouteGroupBuilder online)
    {
        online.MapGet("", async (string code, Caller caller, GuestOnlinePairing uc, CancellationToken ct) =>
            (await uc.InviteAsync(code, caller.User, ct)).ToDto());

        // ?k={token of the invited team's own preparation}, if the device has one
        online.MapPost("/join",
            async (string code, string? k, JoinOnlineRequest req, Caller caller, GuestOnlinePairing uc, CancellationToken ct) =>
            {
                var joined = await uc.JoinAsync(code, req.SeatKey, k, caller.User, ct);
                return joined.View.ToDto(joined.SeatKey);
            });

        online.MapGet("/state",
            async (string code, [FromHeader(Name = SeatHeader)] string? seat, GuestOnlinePairing uc, CancellationToken ct) =>
                (await uc.GetAsync(code, seat, ct)).ToStateDto());

        online.MapPost("/lock",
            async (string code, [FromHeader(Name = SeatHeader)] string? seat, LockInRequest req, GuestOnlinePairing uc,
                    CancellationToken ct) =>
                (await uc.LockInAsync(code, seat, req.Run, req.Step, Players(req), req.HintsShown, ct)).ToStateDto());
    }

    private const string SeatHeader = "X-Seat";

    private static List<CombatUnit> Units(IReadOnlyList<CombatUnitDto>? units) => Input.Each(units, "units")
        .Take(SavedCombat.MaxUnits + 1)
        .Select(u => u is { LineText.Length: <= 500, Name.Length: <= 100, Weapons.Count: <= 24 }
                     && u.Weapons.All(w => w is { Weapon.Length: <= 100 })
            ? new CombatUnit(u.Line, u.LineText, u.Name, u.Models, u.Character, u.Width, u.X, u.File, u.Crush,
                u.Weapons.Select(w => new WeaponPick(w.Row, w.Weapon, w.Later)).ToList())
            : throw new DomainException("A unit of the comparison is not valid."))
        .ToList();

    private static CombatSummary Summary(CombatSummaryDto? result) =>
        Input.Required(result, "result") is { Holds: null or "Steady" or "Steadfast" } r
        && (r.Rules is null || r.Rules is { Count: <= 20 } && r.Rules.All(name => name is { Length: <= 60 }))
        && (r.Breaks is null || r.Breaks is { Count: <= 12 } && r.Breaks.All(b => b.Name is { Length: <= 60 } && b.Chance is >= 0 and <= 1))
            ? new CombatSummary(r.OurScore, r.TheirScore, r.WoundsOnUs, r.WoundsOnThem, r.BreakChance, r.Holds, r.Wiped,
                r.OurBreakChance, r.Unstable, r.Rules, r.FirstWoundsOnUs, r.FirstWoundsOnThem,
                r.Breaks?.Select(b => new UnitBreak(b.Name, b.Chance)).ToList())
            : throw new DomainException("The result of the comparison is not valid.");

    private static List<PlayerId> Players(LockInRequest req) =>
        Input.Required(req.Players, "players").Select(p => new PlayerId(p)).ToList();

    /// <summary>Route and query of every preparation call.</summary>
    private sealed record Address(string Tour, string Team, string? K, Caller Caller)
    {
        public PreparationRef Ref => new(Tour, Team, K, Caller.User);
    }

    private static async Task<PairingDto> Play(PlayPairingMove uc, PreparationRef at, string opponent, PairingMove move,
        AdviceMode? mode, CancellationToken ct) =>
        (await uc.ExecuteAsync(at, opponent, move, mode, ct)).ToDto();

    private static PracticeLevel Level(PracticeRequest req) =>
        Enum.TryParse<PracticeLevel>(req.Level, ignoreCase: true, out var level) ? level
            : throw new DomainException("Level is easy, medium or hard.");

    private static IReadOnlyList<IReadOnlyList<PlayerId>> Picks(PracticeRequest req) =>
        Input.Each(req.Picks, "picks").Select(p => (IReadOnlyList<PlayerId>)p.Select(id => new PlayerId(id)).ToList())
            .ToList();

    /// <summary>?advice=safe|optimal|avoidminus (true = optimal); missing = no recommendations.</summary>
    private static AdviceMode? Mode(string? advice) => advice?.ToLowerInvariant() switch
    {
        null or "" or "false" => null,
        "true" => AdviceMode.Optimal,
        _ => AdviceModes.Parse(advice) ?? throw new DomainException($"Unknown advice mode '{advice}'."),
    };
}
