using System.Net.Http.Json;
using ProPair.Domain.Melee;
using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>Typed client for the ProPair REST API. The UI talks to the backend only through this.</summary>
public sealed class ProPairApi(HttpClient http)
{
    public async Task<IReadOnlyList<TournamentSummaryDto>> GetTournamentsAsync() =>
        await ReadAsync<List<TournamentSummaryDto>>(await http.GetAsync("api/tournaments"));

    /// <param name="slugOrId">Slug (also an earlier one) or id.</param>
    public async Task<TournamentDto> GetTournamentAsync(string slugOrId) =>
        await ReadAsync<TournamentDto>(await http.GetAsync($"api/tournaments/{slugOrId}"));

    /// <summary>What can be opened in these army lists, in the same order.</summary>
    public async Task<ResultSpread> GetMeleeSpreadAsync(MeleeCombat combat) =>
        await ReadAsync<ResultSpread>(await http.PostAsJsonAsync("api/melee/spread", combat, MeleeCombat.Json));

    public async Task<IReadOnlyList<ListRulesDto>> GetListRulesAsync(IReadOnlyList<ListToReadDto> lists) =>
        await ReadAsync<List<ListRulesDto>>(await http.PostAsJsonAsync("api/rules/lists", new ListRulesRequest(lists)));

    public async Task<MeDto> GetMeAsync() => await ReadAsync<MeDto>(await http.GetAsync("api/me"));

    public async Task<IReadOnlyList<PracticeMatrixDto>> GetPracticeMatricesAsync() =>
        await ReadAsync<List<PracticeMatrixDto>>(await http.GetAsync("api/me/practice"));

    /// <summary>Plays a practice pairing: random matrix (at = null) or a matrix of my team. All picks so far every time.</summary>
    public async Task<PracticeDto> PracticeAsync(PrepAddress? at, string? opponent, PracticeRequest request) =>
        await ReadAsync<PracticeDto>(await http.PostAsJsonAsync(
            at is null ? "api/me/practice/random" : Url(at, $"/matrices/{opponent}/practice"), request));

    public async Task<StartDto> GetStartAsync() => await ReadAsync<StartDto>(await http.GetAsync("api/me/start"));

    public async Task SetNewRecruitNameAsync(string? name) =>
        await EnsureAsync(await http.PutAsJsonAsync("api/me/new-recruit-name", new SetNewRecruitNameRequest(name)));

    public async Task PinTournamentAsync(Guid? tournamentId) =>
        await EnsureAsync(await http.PutAsJsonAsync("api/me/pinned", new PinTournamentRequest(tournamentId)));

    public async Task DeletePreparationAsync(PrepAddress at) =>
        await EnsureAsync(await http.DeleteAsync(Url(at, "")));

    public async Task LeaveTeamAsync(Guid preparationId) =>
        await EnsureAsync(await http.DeleteAsync($"api/me/teams/{preparationId}"));

    public async Task SetMyPlayerAsync(PrepAddress at, Guid? playerId, bool notPlaying = false) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, "/me"), new SetMyPlayerRequest(playerId, notPlaying)));

    public async Task<AccessDto> GetAccessAsync(PrepAddress at) =>
        await ReadAsync<AccessDto>(await http.GetAsync(Url(at, "/access")));

    /// <summary>Makes the invite link, or resets it.</summary>
    public async Task<InviteLinkDto> CreateInviteAsync(PrepAddress at, int? validDays = null) =>
        await ReadAsync<InviteLinkDto>(await http.PostAsJsonAsync(Url(at, "/invite"), new InviteValidityRequest(validDays)));

    public async Task SetInviteExpiryAsync(PrepAddress at, int? validDays) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, "/invite/expiry"), new InviteValidityRequest(validDays)));

    public async Task<IReadOnlyList<PersonDto>> SearchPeopleAsync(PrepAddress at, string text) =>
        await ReadAsync<List<PersonDto>>(await http.GetAsync(Url(at, "/people", ("q", text))));

    public async Task SetMemberAsync(PrepAddress at, Guid userId, bool isAdmin) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, $"/members/{userId}"), new SetMemberRequest(isAdmin)));

    public async Task RemoveMemberAsync(PrepAddress at, Guid userId) =>
        await EnsureAsync(await http.DeleteAsync(Url(at, $"/members/{userId}")));

    // the team's invite link

    public async Task<InviteDto> GetTeamInviteAsync(string token) =>
        await ReadAsync<InviteDto>(await http.GetAsync($"api/invites/{Uri.EscapeDataString(token)}"));

    public async Task<AcceptedInviteDto> AcceptInviteAsync(string token, bool switchTeams) =>
        await ReadAsync<AcceptedInviteDto>(await http.PostAsJsonAsync(
            $"api/invites/{Uri.EscapeDataString(token)}/accept", new AcceptInviteRequest(switchTeams)));

    public async Task RequestUpcomingSyncAsync() => await EnsureAsync(await http.PostAsync("api/admin/sync", null));

    public async Task RequestDatabaseResetAsync() =>
        await EnsureAsync(await http.PostAsync("api/admin/reset-database", null));

    public Task<(byte[] Content, string FileName)> ExportPracticePairingsAsync() => DownloadAsync("api/admin/practice/export");

    public async Task OpenDashboardSessionAsync() =>
        await EnsureAsync(await http.PostAsync("api/admin/dashboard-session", null));

    // captain quiz (admin side, then the person's side – no sign-in, the token is the key)

    public async Task<QuizInviteDto> CreateQuizInviteAsync(string name) =>
        await ReadAsync<QuizInviteDto>(await http.PostAsJsonAsync("api/admin/quiz", new CreateQuizInviteRequest(name)));

    public async Task<QuizInviteListDto> GetQuizInvitesAsync() =>
        await ReadAsync<QuizInviteListDto>(await http.GetAsync("api/admin/quiz"));

    public async Task DeleteQuizInviteAsync(Guid id) => await EnsureAsync(await http.DeleteAsync($"api/admin/quiz/{id}"));

    public Task<(byte[] Content, string FileName)> ExportQuizAsync() => DownloadAsync("api/admin/quiz/export");

    public async Task<QuizDto> GetQuizAsync(string token) =>
        await ReadAsync<QuizDto>(await http.GetAsync($"api/quiz/{Uri.EscapeDataString(token)}"));

    public async Task<QuizProgressDto> AnswerQuizAsync(string token, int index, IReadOnlyList<int> picks) =>
        await ReadAsync<QuizProgressDto>(await http.PutAsJsonAsync(
            $"api/quiz/{Uri.EscapeDataString(token)}/answers/{index}", new AnswerQuizRequest(picks)));

    public async Task CloseDashboardSessionAsync() => await EnsureAsync(await http.DeleteAsync("api/dashboard-session"));

    /// <summary>A file the app saves itself, with the name the server gives it.</summary>
    public async Task<(byte[] Content, string FileName)> DownloadAsync(string url)
    {
        var response = await http.GetAsync(url);
        await EnsureAsync(response);
        var disposition = response.Content.Headers.ContentDisposition;
        var name = disposition?.FileNameStar ?? disposition?.FileName?.Trim('"') ?? "ProPair.pdf";
        return (await response.Content.ReadAsByteArrayAsync(), name);
    }

    public async Task RequestSyncAsync(Guid id) =>
        await EnsureAsync(await http.PostAsync($"api/tournaments/{id}/sync", null));

    public async Task<IReadOnlyList<TeamClaimDto>> GetTeamClaimsAsync(Guid tournamentId, Guid participantId) =>
        await ReadAsync<List<TeamClaimDto>>(await http.GetAsync(
            $"api/tournaments/{tournamentId}/teams/{participantId}/claims"));

    public async Task<PreparationCreatedDto> StartPreparationAsync(Guid tournamentId, Guid participantId) =>
        await ReadAsync<PreparationCreatedDto>(await http.PostAsJsonAsync(
            $"api/tournaments/{tournamentId}/preparations", new StartPreparationRequest(participantId)));

    /// <summary>A call on one preparation; the token travels as ?k=. Empty query values are left out.</summary>
    public static string Url(PrepAddress at, string path = "", params (string Name, string? Value)[] query)
    {
        var parts = query.Prepend(("k", at.Key))
            .Where(q => !string.IsNullOrEmpty(q.Item2))
            .Select(q => $"{q.Item1}={Uri.EscapeDataString(q.Item2!)}");
        var text = string.Join('&', parts);
        return $"api/preparations/{at.Tournament}/{at.Team}{path}{(text.Length > 0 ? "?" + text : "")}";
    }

    public async Task<TeamAccuracyDto> GetTeamAccuracyAsync(PrepAddress at, string? author = null) =>
        await ReadAsync<TeamAccuracyDto>(await http.GetAsync(Url(at, "/accuracy", ("author", author))));

    public async Task<MyAccuracyDto> GetMyAccuracyAsync() =>
        await ReadAsync<MyAccuracyDto>(await http.GetAsync("api/me/accuracy"));

    /// <param name="me">Own player who is asking: adds their progress per opponent.</param>
    public async Task<PreparationDto> GetPreparationAsync(PrepAddress at, Guid? me = null) =>
        await ReadAsync<PreparationDto>(await http.GetAsync(Url(at, "", ("me", me?.ToString()))));

    public async Task<DemoDto> OpenDemoAsync(bool single = false) =>
        await ReadAsync<DemoDto>(await http.PostAsync(single ? "api/demo/single" : "api/demo", null));

    public async Task<PreparationCreatedDto> OpenDemoTeamAsync(Guid participantId) =>
        await ReadAsync<PreparationCreatedDto>(await http.PostAsync($"api/demo/teams/{participantId}", null));

    public async Task ResetDemoAsync() => await EnsureAsync(await http.PostAsync("api/demo/reset", null));

    public async Task<MatrixDto> GetMatrixAsync(PrepAddress at, string opponent) =>
        await ReadAsync<MatrixDto>(await http.GetAsync(Url(at, $"/matrices/{opponent}")));

    public async Task SetRatingAsync(PrepAddress at, string opponent, SetRatingRequest request) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, $"/matrices/{opponent}/cells"), request));

    public async Task SetCellNoteAsync(PrepAddress at, string opponent, Guid own, Guid them, SetNoteRequest request) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, $"/matrices/{opponent}/cells/{own}/{them}/note"), request));

    public async Task<IReadOnlyList<RatingChangeDto>> GetCellHistoryAsync(PrepAddress at, string opponent, Guid own, Guid them) =>
        await ReadAsync<List<RatingChangeDto>>(await http.GetAsync(Url(at, $"/matrices/{opponent}/cells/{own}/{them}/history")));

    public async Task SetPlayerNoteAsync(PrepAddress at, Guid playerId, SetNoteRequest request) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, $"/players/{playerId}/note"), request));

    public async Task SetListMarkAsync(PrepAddress at, Guid playerId, int lineIndex, SetListMarkRequest request) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, $"/players/{playerId}/marks/{lineIndex}"), request));

    public async Task SaveCombatAsync(PrepAddress at, Guid playerId, SaveCombatRequest request) =>
        await EnsureAsync(await http.PutAsJsonAsync(Url(at, $"/players/{playerId}/combats"), request));

    public async Task RemoveCombatAsync(PrepAddress at, Guid playerId, Guid id) =>
        await EnsureAsync(await http.DeleteAsync(Url(at, $"/players/{playerId}/combats/{id}")));

    public async Task<MatrixDto> FillDemoAsync(PrepAddress at, string opponent) =>
        await ReadAsync<MatrixDto>(await http.PostAsync(Url(at, $"/matrices/{opponent}/demo-fill"), null));

    /// <summary>Recommendations are only computed when asked for: advice = optimal | avoidminus, null = none.</summary>
    private static string PairingUrl(PrepAddress at, string opponent, string path = "", string? advice = null) =>
        Url(at, $"/matrices/{opponent}/pairing{path}", ("advice", advice));

    public async Task<PairingDto> GetPairingAsync(PrepAddress at, string opponent, string? advice) =>
        await ReadAsync<PairingDto>(await http.GetAsync(PairingUrl(at, opponent, "", advice)));

    public async Task<PairingDto> SetDefendersAsync(PrepAddress at, string opponent, DefendersRequest request, string? advice) =>
        await ReadAsync<PairingDto>(await http.PostAsJsonAsync(PairingUrl(at, opponent, "/defenders", advice), request));

    public async Task<PairingDto> SetAttackersAsync(PrepAddress at, string opponent, AttackersRequest request, string? advice) =>
        await ReadAsync<PairingDto>(await http.PostAsJsonAsync(PairingUrl(at, opponent, "/attackers", advice), request));

    public async Task<PairingDto> SetChoicesAsync(PrepAddress at, string opponent, ChoicesRequest request, string? advice) =>
        await ReadAsync<PairingDto>(await http.PostAsJsonAsync(PairingUrl(at, opponent, "/choices", advice), request));

    public async Task<PairingDto> UndoPairingAsync(PrepAddress at, string opponent, string? advice) =>
        await ReadAsync<PairingDto>(await http.PostAsync(PairingUrl(at, opponent, "/undo", advice), null));

    /// <summary>Refused: the list was built on an older revision, Pairing is what the server holds.</summary>
    public async Task<(PairingDto Pairing, bool Refused)> SyncMovesAsync(PrepAddress at, string opponent,
        SyncMovesRequest request)
    {
        var response = await http.PutAsJsonAsync(PairingUrl(at, opponent, "/moves"), request);
        if (response.StatusCode == System.Net.HttpStatusCode.Conflict
            && await response.Content.ReadFromJsonAsync<PairingChangedDto>() is { Current: { } current })
            return (current, true);
        return (await ReadAsync<PairingDto>(response), false);
    }

    public async Task<RoundValuesDto> GetRoundValuesAsync(PrepAddress at, string opponent, string mode) =>
        await ReadAsync<RoundValuesDto>(await http.GetAsync(
            Url(at, $"/matrices/{opponent}/pairing/values", ("mode", mode))));

    // ---------- online pairing: the inviting team ----------

    private static string OnlineUrl(PrepAddress at, string opponent, string path = "") =>
        Url(at, $"/matrices/{opponent}/online{path}");

    /// <summary>"Create online pairing link"; asked again it returns the same pairing.</summary>
    public async Task<OnlineDto> CreateOnlineAsync(PrepAddress at, string opponent) =>
        await ReadAsync<OnlineDto>(await http.PostAsync(OnlineUrl(at, opponent), null));

    public async Task<OnlineStateDto> GetOnlineAsync(PrepAddress at, string opponent) =>
        await ReadAsync<OnlineStateDto>(await http.GetAsync(OnlineUrl(at, opponent)));

    public async Task<OnlineStateDto> LockInOnlineAsync(PrepAddress at, string opponent, LockInRequest request) =>
        await ReadAsync<OnlineStateDto>(await http.PostAsJsonAsync(OnlineUrl(at, opponent, "/lock"), request));

    public async Task<OnlineStateDto> ResetOnlineSeatAsync(PrepAddress at, string opponent) =>
        await ReadAsync<OnlineStateDto>(await http.PostAsync(OnlineUrl(at, opponent, "/reset-seat"), null));

    // ---------- online pairing: the invited team ----------

    public async Task<OnlineInviteDto> GetInviteAsync(string code) =>
        await ReadAsync<OnlineInviteDto>(await http.GetAsync($"api/online/{Uri.EscapeDataString(code)}"));

    /// <param name="preparationKey">Link token of the invited team's own preparation, if the device has one.</param>
    public async Task<OnlineDto> JoinOnlineAsync(string code, string? seatKey, string? preparationKey) =>
        await ReadAsync<OnlineDto>(await http.PostAsJsonAsync(
            $"api/online/{Uri.EscapeDataString(code)}/join" +
            (preparationKey is null ? "" : $"?k={Uri.EscapeDataString(preparationKey)}"),
            new JoinOnlineRequest(seatKey)));

    public async Task<OnlineStateDto> GetSeatAsync(string code, string seatKey) =>
        await ReadAsync<OnlineStateDto>(await http.SendAsync(
            Seated(HttpMethod.Get, $"api/online/{Uri.EscapeDataString(code)}/state", seatKey)));

    public async Task<OnlineStateDto> LockInSeatAsync(string code, string seatKey, LockInRequest request)
    {
        var message = Seated(HttpMethod.Post, $"api/online/{Uri.EscapeDataString(code)}/lock", seatKey);
        message.Content = JsonContent.Create(request);
        return await ReadAsync<OnlineStateDto>(await http.SendAsync(message));
    }

    private static HttpRequestMessage Seated(HttpMethod method, string url, string seatKey)
    {
        var message = new HttpRequestMessage(method, url);
        message.Headers.Add("X-Seat", seatKey);
        return message;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        await EnsureAsync(response);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task EnsureAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        ErrorDto? error = null;
        try { error = await response.Content.ReadFromJsonAsync<ErrorDto>().ConfigureAwait(false); }
        catch (System.Text.Json.JsonException) { /* a refused sign-in comes without a body */ }
        throw new ApiException(error?.Message ?? response.ReasonPhrase ?? "Request failed", response.StatusCode, error?.Code);
    }
}

public sealed class ApiException(string message, System.Net.HttpStatusCode? status = null, string? code = null)
    : Exception(message)
{
    /// <summary>The server answered and did nothing. Without it (no network, server error) a save may have arrived.</summary>
    public bool IsRejected => status is >= System.Net.HttpStatusCode.BadRequest and < System.Net.HttpStatusCode.InternalServerError;

    /// <summary>The server refuses: when loading a preparation, this token (or none) does not open it.</summary>
    public bool IsNotFound => status == System.Net.HttpStatusCode.NotFound;

    public bool IsNoAccess => status == System.Net.HttpStatusCode.Forbidden && !IsMembersOnly;

    /// <summary>A guest tried something that takes an account.</summary>
    public bool IsMembersOnly => code == ErrorDto.MembersOnly;

    /// <summary>The call needs a sign-in and came without a valid one.</summary>
    public bool IsSignedOut => status == System.Net.HttpStatusCode.Unauthorized;
}
