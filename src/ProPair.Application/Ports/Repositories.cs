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

namespace ProPair.Application.Ports;

public interface ITournamentRepository
{
    Task<Tournament?> GetAsync(TournamentId id, CancellationToken ct = default);
    Task<Tournament?> FindByExternalIdAsync(string externalId, CancellationToken ct = default);

    /// <summary>By current slug, otherwise by an earlier one.</summary>
    Task<Tournament?> FindBySlugAsync(string slug, CancellationToken ct = default);
    Task<IReadOnlyList<Tournament>> ListAsync(CancellationToken ct = default);
    Task SaveAsync(Tournament tournament, CancellationToken ct = default);
}

public interface ITeamRepository
{
    Task<Team?> GetAsync(TeamId id, CancellationToken ct = default);
    Task<Team?> FindByNameAsync(string name, CancellationToken ct = default);
    Task SaveAsync(Team team, CancellationToken ct = default);
}

public interface IPreparationRepository
{
    Task<Preparation?> GetAsync(PreparationId id, CancellationToken ct = default);
    Task<IReadOnlyList<Preparation>> ListByMemberAsync(UserId user, CancellationToken ct = default);

    /// <summary>The preparation whose invite link has this token, valid or expired.</summary>
    Task<Preparation?> FindByInviteTokenAsync(string token, CancellationToken ct = default);

    /// <summary>Every copy of one team: anybody may start their own.</summary>
    Task<IReadOnlyList<Preparation>> ListByParticipantAsync(TournamentId tournamentId, ParticipantId ownParticipantId,
        CancellationToken ct = default);
    Task SaveAsync(Preparation preparation, CancellationToken ct = default);

    /// <summary>Only if unchanged since it was loaded, like saving.</summary>
    Task DeleteAsync(Preparation preparation, CancellationToken ct = default);
}

public interface IUserRepository
{
    Task<User?> GetAsync(UserId id, CancellationToken ct = default);
    Task<User?> FindBySubjectAsync(string subject, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct = default);

    /// <summary>Display name contains the text (case ignored), ordered by name.</summary>
    Task<IReadOnlyList<User>> SearchByNameAsync(string text, int limit, CancellationToken ct = default);
    Task SaveAsync(User user, CancellationToken ct = default);
}

public interface IMatrixRepository
{
    Task<Matrix?> FindAsync(PreparationId preparationId, ParticipantId opponentId, CancellationToken ct = default);
    Task<IReadOnlyList<Matrix>> ListAsync(PreparationId preparationId, CancellationToken ct = default);
    Task SaveAsync(Matrix matrix, CancellationToken ct = default);
    Task DeleteMatricesAsync(PreparationId preparationId, CancellationToken ct = default);
}

public interface IPairingSessionRepository
{
    Task<PairingSession?> FindAsync(PreparationId preparationId, ParticipantId opponentId, CancellationToken ct = default);
    Task SaveAsync(PairingSession session, CancellationToken ct = default);
    Task DeleteSessionsAsync(PreparationId preparationId, CancellationToken ct = default);
}

public interface IOnlinePairingRepository
{
    Task<OnlinePairing?> FindAsync(PreparationId host, ParticipantId guest, CancellationToken ct = default);

    /// <param name="code">The invite code, in lower case.</param>
    Task<OnlinePairing?> FindByCodeAsync(string code, CancellationToken ct = default);
    Task SaveAsync(OnlinePairing pairing, CancellationToken ct = default);

    /// <summary>All pairings this preparation invited to.</summary>
    Task DeleteOnlinePairingsAsync(PreparationId host, CancellationToken ct = default);
}

/// <summary>Finished pairings, kept for good (they outlive the preparation they came from).</summary>
public interface IPairingRecordRepository
{
    /// <summary>Adds the record, or replaces the one with the same id.</summary>
    Task SaveAsync(PairingRecord record, CancellationToken ct = default);

    /// <summary>The practice pairings, oldest first.</summary>
    Task<IReadOnlyList<PairingRecord>> ListPracticeAsync(CancellationToken ct = default);
}

/// <summary>Links of the captain quiz with the answers given through them.</summary>
public interface IQuizInviteRepository
{
    Task<QuizInvite?> GetAsync(QuizInviteId id, CancellationToken ct = default);
    Task<QuizInvite?> FindByTokenAsync(string token, CancellationToken ct = default);

    /// <summary>Oldest first.</summary>
    Task<IReadOnlyList<QuizInvite>> ListInvitesAsync(CancellationToken ct = default);
    Task SaveAsync(QuizInvite invite, CancellationToken ct = default);
    Task DeleteAsync(QuizInviteId id, CancellationToken ct = default);
}

/// <summary>Thrown by repositories when the aggregate was changed by someone else since it was loaded.</summary>
public sealed class ConcurrencyException() : Exception("The aggregate was modified concurrently.");
