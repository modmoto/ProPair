using Microsoft.Extensions.DependencyInjection;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;

namespace ProPair.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();

        // The recommendation algorithm per mode (Safe, Optimal, AvoidMinus). Swap the provider – or change
        // AdviceModes.Create – to plug in another IPairingAdvisor or step solver.
        services.AddSingleton<IPairingAdvisorProvider, DefaultPairingAdvisorProvider>();
        services.AddScoped<SearchSourceTournaments>();
        services.AddScoped<ImportTournament>();
        services.AddScoped<SyncTournaments>();
        services.AddScoped<TournamentSyncJob>();
        services.AddScoped<RequestTournamentSync>();
        services.AddScoped<ListTournaments>();
        services.AddScoped<GetTournament>();
        services.AddScoped<StartPreparation>();
        services.AddScoped<ListTeamClaims>();
        services.AddScoped<DeletePreparation>();
        services.AddScoped<GetInvite>();
        services.AddScoped<AcceptInvite>();
        services.AddScoped<GetPreparation>();
        services.AddScoped<GetMatrix>();
        services.AddScoped<GetOpponentMmr>();
        services.AddScoped<SyncGameResults>();
        services.AddScoped<GameResultSyncJob>();
        services.AddScoped<GetTeamAccuracy>();
        services.AddScoped<GetMyAccuracy>();
        services.AddScoped<SetRating>();
        services.AddScoped<FillDemoRatings>();
        services.AddScoped<OpenDemo>();
        services.AddScoped<OpenDemoTeam>();
        services.AddScoped<ResetDemo>();
        services.AddScoped<DemoSeed>();
        services.AddScoped<SignInUser>();
        services.AddScoped<GetProfile>();
        services.AddScoped<SetMyPlayer>();
        services.AddScoped<LeaveTeam>();
        services.AddScoped<GetAccess>();
        services.AddScoped<CreateInviteLink>();
        services.AddScoped<SetInviteExpiry>();
        services.AddScoped<SearchPeople>();
        services.AddScoped<SetMemberAccess>();
        services.AddScoped<RemoveMember>();
        services.AddScoped<GetStartPage>();
        services.AddScoped<PinTournament>();
        services.AddScoped<SetNewRecruitName>();
        services.AddScoped<RequestUpcomingSync>();
        services.AddScoped<RequestDatabaseReset>();
        services.AddScoped<ResetDatabase>();
        services.AddScoped<SetCellNote>();
        services.AddScoped<GetCellHistory>();
        services.AddScoped<SetPlayerNote>();
        services.AddScoped<SetListMark>();
        services.AddScoped<SaveCombat>();
        services.AddScoped<RemoveCombat>();
        services.AddScoped<GetPairing>();
        services.AddScoped<PlayPairingMove>();
        services.AddScoped<UndoPairingMove>();
        services.AddScoped<RestartPairing>();
        services.AddScoped<SyncPairingMoves>();
        services.AddScoped<GetRoundValues>();
        services.AddScoped<ListPracticeMatrices>();
        services.AddScoped<PairingRecorder>();
        services.AddSingleton<IOnlinePresence, InMemoryPresence>();
        services.AddScoped<OnlineResults>();
        services.AddScoped<OnlinePairings>();
        services.AddScoped<HostOnlinePairing>();
        services.AddScoped<GuestOnlinePairing>();
        services.AddScoped<PlayPractice>();
        services.AddScoped<CreateQuizInvite>();
        services.AddScoped<ListQuizInvites>();
        services.AddScoped<DeleteQuizInvite>();
        services.AddScoped<ExportQuiz>();
        services.AddScoped<ExportPracticePairings>();
        services.AddScoped<GetQuiz>();
        services.AddScoped<AnswerQuiz>();
        services.AddScoped<AnnotateLists>();
        services.AddScoped<GetMeleeSpread>();
        return services;
    }

    /// <summary>Only for the sync process, which has the sources.</summary>
    public static IServiceCollection AddRulesSync(this IServiceCollection services)
    {
        services.AddScoped<SyncRules>();
        services.AddScoped<SyncForeignNames>();
        services.AddScoped<RulesSyncJob>();
        services.AddScoped<SyncMmr>();
        services.AddScoped<MmrSyncJob>();
        return services;
    }
}
