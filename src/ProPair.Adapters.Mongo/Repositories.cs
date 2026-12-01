using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using ProPair.Adapters.Mongo.Documents;
using ProPair.Application.Ports;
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

namespace ProPair.Adapters.Mongo;

internal static class VersionedSave
{
    /// <summary>Insert (version 0) or replace only if the stored version is unchanged. Returns the new version.</summary>
    public static async Task<long> SaveAsync<TDoc>(IMongoCollection<TDoc> collection, TDoc doc, CancellationToken ct)
        where TDoc : IVersionedDocument
    {
        var expected = doc.Version;
        doc.Version = expected + 1;
        if (expected == 0)
        {
            try { await collection.InsertOneAsync(doc, cancellationToken: ct); }
            catch (MongoWriteException e) when (e.WriteError.Category == ServerErrorCategory.DuplicateKey)
            { throw new ConcurrencyException(); }
            return doc.Version;
        }

        var filter = Builders<TDoc>.Filter.Eq(d => d.Id, doc.Id) & Builders<TDoc>.Filter.Eq(d => d.Version, expected);
        var result = await collection.ReplaceOneAsync(filter, doc, cancellationToken: ct);
        if (result.MatchedCount == 0) throw new ConcurrencyException();
        return doc.Version;
    }
}

internal sealed class DatabaseReset(MongoContext db) : IDatabaseReset
{
    public Task WipeAsync(CancellationToken ct = default) => db.WipeAsync(ct);
}

internal sealed class TeamRepository(MongoContext db) : ITeamRepository
{
    public async Task<Team?> GetAsync(TeamId id, CancellationToken ct = default) =>
        await db.Teams.Find(d => d.Id == id.Value).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<Team?> FindByNameAsync(string name, CancellationToken ct = default) =>
        await db.Teams.Find(d => d.Name == name).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task SaveAsync(Team team, CancellationToken ct = default) =>
        team.SetPersistedVersion(await VersionedSave.SaveAsync(db.Teams, Mapping.ToDoc(team), ct));
}

internal sealed class TournamentRepository(MongoContext db) : ITournamentRepository
{
    public async Task<Tournament?> GetAsync(TournamentId id, CancellationToken ct = default) =>
        await db.Tournaments.Find(d => d.Id == id.Value).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<Tournament?> FindByExternalIdAsync(string externalId, CancellationToken ct = default) =>
        await db.Tournaments.Find(d => d.ExternalId == externalId).FirstOrDefaultAsync(ct) is { } d
            ? Mapping.ToDomain(d) : null;

    public async Task<Tournament?> FindBySlugAsync(string slug, CancellationToken ct = default)
    {
        if (slug.Length == 0) return null;
        var doc = await db.Tournaments.Find(d => d.Slug == slug).FirstOrDefaultAsync(ct)
                  ?? await db.Tournaments.Find(Builders<TournamentDoc>.Filter.AnyEq(d => d.PreviousSlugs, slug))
                      .FirstOrDefaultAsync(ct);
        return doc is null ? null : Mapping.ToDomain(doc);
    }

    public async Task<IReadOnlyList<Tournament>> ListAsync(CancellationToken ct = default) =>
        (await db.Tournaments.Find(_ => true).SortBy(d => d.StartDate).ToListAsync(ct)).Select(Mapping.ToDomain).ToList();

    public async Task SaveAsync(Tournament tournament, CancellationToken ct = default) =>
        tournament.SetPersistedVersion(await VersionedSave.SaveAsync(db.Tournaments, Mapping.ToDoc(tournament), ct));
}

internal sealed class PreparationRepository(MongoContext db) : IPreparationRepository
{
    public async Task<Preparation?> GetAsync(PreparationId id, CancellationToken ct = default) =>
        await db.Preparations.Find(d => d.Id == id.Value).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<Preparation?> FindByInviteTokenAsync(string token, CancellationToken ct = default) =>
        await db.Preparations.Find(d => d.Invite!.Token == token).FirstOrDefaultAsync(ct) is { } d
            ? Mapping.ToDomain(d) : null;

    public async Task<IReadOnlyList<Preparation>> ListByMemberAsync(UserId user, CancellationToken ct = default) =>
        (await db.Preparations.Find(Builders<PreparationDoc>.Filter.ElemMatch(d => d.Members, m => m.UserId == user.Value))
            .ToListAsync(ct)).Select(Mapping.ToDomain).ToList();

    public async Task<IReadOnlyList<Preparation>> ListByParticipantAsync(TournamentId tournamentId,
        ParticipantId ownParticipantId, CancellationToken ct = default) =>
        (await db.Preparations
            .Find(d => d.TournamentId == tournamentId.Value && d.OwnParticipantId == ownParticipantId.Value)
            .ToListAsync(ct)).Select(Mapping.ToDomain).ToList();

    public async Task SaveAsync(Preparation preparation, CancellationToken ct = default) =>
        preparation.SetPersistedVersion(await VersionedSave.SaveAsync(db.Preparations, Mapping.ToDoc(preparation), ct));

    public async Task DeleteAsync(Preparation preparation, CancellationToken ct = default)
    {
        var result = await db.Preparations.DeleteOneAsync(
            d => d.Id == preparation.Id.Value && d.Version == preparation.Version, ct);
        if (result.DeletedCount == 0) throw new ConcurrencyException();
    }
}

internal sealed class UserRepository(MongoContext db) : IUserRepository
{
    public async Task<User?> GetAsync(UserId id, CancellationToken ct = default) =>
        await db.Users.Find(d => d.Id == id.Value).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<UserId> ids, CancellationToken ct = default)
    {
        var wanted = ids.Select(i => i.Value).ToList();
        return (await db.Users.Find(Builders<UserDoc>.Filter.In(d => d.Id, wanted)).ToListAsync(ct))
            .Select(Mapping.ToDomain).ToList();
    }

    public async Task<IReadOnlyList<User>> SearchByNameAsync(string text, int limit, CancellationToken ct = default)
    {
        var pattern = new BsonRegularExpression(Regex.Escape(text), "i"); // the text is never read as a pattern
        return (await db.Users.Find(Builders<UserDoc>.Filter.Regex(d => d.DisplayName, pattern))
            .SortBy(d => d.DisplayName).Limit(limit).ToListAsync(ct)).Select(Mapping.ToDomain).ToList();
    }

    public async Task<User?> FindBySubjectAsync(string subject, CancellationToken ct = default) =>
        await db.Users.Find(d => d.Subject == subject).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task SaveAsync(User user, CancellationToken ct = default) =>
        user.SetPersistedVersion(await VersionedSave.SaveAsync(db.Users, Mapping.ToDoc(user), ct));
}

internal sealed class MatrixRepository(MongoContext db) : IMatrixRepository
{
    public async Task<Matrix?> FindAsync(PreparationId preparationId, ParticipantId opponentId, CancellationToken ct = default) =>
        await db.Matrices.Find(d => d.PreparationId == preparationId.Value && d.OpponentParticipantId == opponentId.Value)
            .FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<IReadOnlyList<Matrix>> ListAsync(PreparationId preparationId, CancellationToken ct = default) =>
        (await db.Matrices.Find(d => d.PreparationId == preparationId.Value).ToListAsync(ct))
        .Select(Mapping.ToDomain).ToList();

    public async Task SaveAsync(Matrix matrix, CancellationToken ct = default)
    {
        matrix.SetPersistedVersion(await VersionedSave.SaveAsync(db.Matrices, Mapping.ToDoc(matrix), ct));
        matrix.ClearDomainEvents();
    }

    public Task DeleteMatricesAsync(PreparationId preparationId, CancellationToken ct = default) =>
        db.Matrices.DeleteManyAsync(d => d.PreparationId == preparationId.Value, ct);
}

internal sealed class OnlinePairingRepository(MongoContext db) : IOnlinePairingRepository
{
    public async Task<OnlinePairing?> FindAsync(PreparationId host, ParticipantId guest, CancellationToken ct = default) =>
        await db.OnlinePairings.Find(d => d.HostPreparationId == host.Value && d.GuestParticipantId == guest.Value)
            .FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<OnlinePairing?> FindByCodeAsync(string code, CancellationToken ct = default) =>
        await db.OnlinePairings.Find(d => d.Code == code).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task SaveAsync(OnlinePairing pairing, CancellationToken ct = default) =>
        pairing.SetPersistedVersion(await VersionedSave.SaveAsync(db.OnlinePairings, Mapping.ToDoc(pairing), ct));

    public Task DeleteOnlinePairingsAsync(PreparationId host, CancellationToken ct = default) =>
        db.OnlinePairings.DeleteManyAsync(d => d.HostPreparationId == host.Value, ct);
}

internal sealed class QuizInviteRepository(MongoContext db) : IQuizInviteRepository
{
    public async Task<QuizInvite?> GetAsync(QuizInviteId id, CancellationToken ct = default) =>
        await db.QuizInvites.Find(d => d.Id == id.Value).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<QuizInvite?> FindByTokenAsync(string token, CancellationToken ct = default) =>
        await db.QuizInvites.Find(d => d.Token == token).FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task<IReadOnlyList<QuizInvite>> ListInvitesAsync(CancellationToken ct = default) =>
        (await db.QuizInvites.Find(_ => true).SortBy(d => d.CreatedAt).ToListAsync(ct)).Select(Mapping.ToDomain).ToList();

    public async Task SaveAsync(QuizInvite invite, CancellationToken ct = default) =>
        invite.SetPersistedVersion(await VersionedSave.SaveAsync(db.QuizInvites, Mapping.ToDoc(invite), ct));

    public Task DeleteAsync(QuizInviteId id, CancellationToken ct = default) =>
        db.QuizInvites.DeleteOneAsync(d => d.Id == id.Value, ct);
}

internal sealed class PairingRecordRepository(MongoContext db) : IPairingRecordRepository
{
    public Task SaveAsync(PairingRecord record, CancellationToken ct = default) =>
        db.PairingRecords.ReplaceOneAsync(d => d.Id == record.Id, Mapping.ToDoc(record),
            new ReplaceOptions { IsUpsert = true }, ct);

    public async Task<IReadOnlyList<PairingRecord>> ListPracticeAsync(CancellationToken ct = default) =>
        (await db.PairingRecords.Find(d => d.IsPractice).SortBy(d => d.RecordedAt).ToListAsync(ct))
        .Select(Mapping.ToDomain).ToList();
}

internal sealed class PairingSessionRepository(MongoContext db) : IPairingSessionRepository
{
    public async Task<PairingSession?> FindAsync(PreparationId preparationId, ParticipantId opponentId, CancellationToken ct = default) =>
        await db.PairingSessions.Find(d => d.PreparationId == preparationId.Value && d.OpponentParticipantId == opponentId.Value)
            .FirstOrDefaultAsync(ct) is { } d ? Mapping.ToDomain(d) : null;

    public async Task SaveAsync(PairingSession session, CancellationToken ct = default) =>
        session.SetPersistedVersion(await VersionedSave.SaveAsync(db.PairingSessions, Mapping.ToDoc(session), ct));

    public Task DeleteSessionsAsync(PreparationId preparationId, CancellationToken ct = default) =>
        db.PairingSessions.DeleteManyAsync(d => d.PreparationId == preparationId.Value, ct);
}
