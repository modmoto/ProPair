using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Online;
using ProPair.Domain.Pairing.Quiz;
using ProPair.Domain.Pairing.Records;
using ProPair.Domain.Preparations;
using ProPair.Domain.Teams;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.Tests;

internal sealed class InMemoryStore : ITournamentRepository, ITeamRepository, IPreparationRepository, IMatrixRepository, IPairingSessionRepository, IUserRepository, IPairingRecordRepository, IOnlinePairingRepository, IQuizInviteRepository
{
    private readonly List<PairingSession> _sessions = [];
    private readonly List<Tournament> _tournaments = [];
    private readonly List<Team> _teams = [];
    private readonly List<Preparation> _preparations = [];
    private readonly List<Matrix> _matrices = [];
    private readonly List<User> _users = [];

    public Task<User?> GetAsync(UserId id, CancellationToken ct = default) =>
        Task.FromResult(_users.FirstOrDefault(u => u.Id == id));
    public Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<User>>(_users.Where(u => ids.Contains(u.Id)).ToList());
    public Task<IReadOnlyList<User>> SearchByNameAsync(string text, int limit, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<User>>(_users
            .Where(u => u.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.DisplayName).Take(limit).ToList());
    public Task<User?> FindBySubjectAsync(string subject, CancellationToken ct = default) =>
        Task.FromResult(_users.FirstOrDefault(u => u.Subject == subject));
    public Task SaveAsync(User user, CancellationToken ct = default) => Upsert(_users, user);

    public Task<Preparation?> FindByInviteTokenAsync(string token, CancellationToken ct = default) =>
        Task.FromResult(_preparations.FirstOrDefault(p => p.Invite?.Token.Value == token));
    public Task<Preparation?> GetAsync(PreparationId id, CancellationToken ct = default) =>
        Task.FromResult(_preparations.FirstOrDefault(p => p.Id == id));
    public Task<IReadOnlyList<Preparation>> ListByMemberAsync(UserId user, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Preparation>>(
            _preparations.Where(p => p.AccessOf(user) != AccessLevel.None).ToList());

    public Task<Tournament?> GetAsync(TournamentId id, CancellationToken ct = default) =>
        Task.FromResult(_tournaments.FirstOrDefault(t => t.Id == id));
    public Task<Tournament?> FindByExternalIdAsync(string externalId, CancellationToken ct = default) =>
        Task.FromResult(_tournaments.FirstOrDefault(t => t.ExternalId == externalId));
    public Task<Tournament?> FindBySlugAsync(string slug, CancellationToken ct = default) =>
        Task.FromResult(_tournaments.FirstOrDefault(t => t.Slug == slug)
                        ?? _tournaments.FirstOrDefault(t => t.PreviousSlugs.Contains(slug)));
    public Task<IReadOnlyList<Tournament>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Tournament>>(_tournaments.ToList());

    public Task SaveAsync(Tournament tournament, CancellationToken ct = default) => Upsert(_tournaments, tournament);

    public Task<Team?> GetAsync(TeamId id, CancellationToken ct = default) =>
        Task.FromResult(_teams.FirstOrDefault(t => t.Id == id));
    public Task<Team?> FindByNameAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(_teams.FirstOrDefault(t => t.Name == name));
    public Task SaveAsync(Team team, CancellationToken ct = default) => Upsert(_teams, team);

    public Task<IReadOnlyList<Preparation>> ListByParticipantAsync(TournamentId tournamentId,
        ParticipantId ownParticipantId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Preparation>>(_preparations
            .Where(p => p.TournamentId == tournamentId && p.OwnParticipantId == ownParticipantId).ToList());
    public Task SaveAsync(Preparation preparation, CancellationToken ct = default) => Upsert(_preparations, preparation);
    public Task DeleteAsync(Preparation preparation, CancellationToken ct = default) =>
        Task.FromResult(_preparations.Remove(preparation));

    public Task<Matrix?> FindAsync(PreparationId preparationId, ParticipantId opponentId, CancellationToken ct = default) =>
        Task.FromResult(_matrices.FirstOrDefault(m => m.PreparationId == preparationId && m.OpponentParticipantId == opponentId));
    public Task<IReadOnlyList<Matrix>> ListAsync(PreparationId preparationId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Matrix>>(_matrices.Where(m => m.PreparationId == preparationId).ToList());
    public Task SaveAsync(Matrix matrix, CancellationToken ct = default) => Upsert(_matrices, matrix);
    public Task DeleteMatricesAsync(PreparationId preparationId, CancellationToken ct = default) =>
        Task.FromResult(_matrices.RemoveAll(m => m.PreparationId == preparationId));

    Task<PairingSession?> IPairingSessionRepository.FindAsync(PreparationId preparationId, ParticipantId opponentId, CancellationToken ct) =>
        Task.FromResult(_sessions.FirstOrDefault(m => m.PreparationId == preparationId && m.OpponentParticipantId == opponentId));
    public Task SaveAsync(PairingSession session, CancellationToken ct = default) => Upsert(_sessions, session);
    public Task DeleteSessionsAsync(PreparationId preparationId, CancellationToken ct = default) =>
        Task.FromResult(_sessions.RemoveAll(s => s.PreparationId == preparationId));

    /// <summary>Every recorded pairing, as the database would hold them.</summary>
    public List<PairingRecord> Records { get; } = [];

    public Task SaveAsync(PairingRecord record, CancellationToken ct = default)
    {
        Records.RemoveAll(r => r.Id == record.Id);
        Records.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PairingRecord>> ListPracticeAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PairingRecord>>(Records.Where(r => r.IsPractice).OrderBy(r => r.RecordedAt).ToList());

    public PairingRecorder Recorder => new(this, new FixedClock());

    private readonly List<OnlinePairing> _online = [];

    Task<OnlinePairing?> IOnlinePairingRepository.FindAsync(PreparationId host, ParticipantId guest, CancellationToken ct) =>
        Task.FromResult(_online.FirstOrDefault(p => p.HostPreparationId == host && p.GuestParticipantId == guest));
    public Task<OnlinePairing?> FindByCodeAsync(string code, CancellationToken ct = default) =>
        Task.FromResult(_online.FirstOrDefault(p => p.InviteCode.Value == code));
    public Task SaveAsync(OnlinePairing pairing, CancellationToken ct = default) => Upsert(_online, pairing);
    public Task DeleteOnlinePairingsAsync(PreparationId host, CancellationToken ct = default) =>
        Task.FromResult(_online.RemoveAll(p => p.HostPreparationId == host));

    private readonly List<QuizInvite> _quiz = [];

    public Task<QuizInvite?> GetAsync(QuizInviteId id, CancellationToken ct = default) =>
        Task.FromResult(_quiz.FirstOrDefault(q => q.Id == id));
    public Task<QuizInvite?> FindByTokenAsync(string token, CancellationToken ct = default) =>
        Task.FromResult(_quiz.FirstOrDefault(q => q.Token.Value == token));
    public Task<IReadOnlyList<QuizInvite>> ListInvitesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<QuizInvite>>(_quiz.OrderBy(q => q.CreatedAt).ToList());
    public Task SaveAsync(QuizInvite invite, CancellationToken ct = default) => Upsert(_quiz, invite);
    public Task DeleteAsync(QuizInviteId id, CancellationToken ct = default) =>
        Task.FromResult(_quiz.RemoveAll(q => q.Id == id));

    private static Task Upsert<T>(List<T> list, T item) where T : class
    {
        if (!list.Contains(item)) list.Add(item);
        return Task.CompletedTask;
    }
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
}
