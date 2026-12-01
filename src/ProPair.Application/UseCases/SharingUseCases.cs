using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

public sealed record AccessMember(UserId UserId, string Name, bool IsAdmin, bool IsYou, bool CanRemove);

/// <param name="Invite">Null: no link yet.</param>
/// <param name="IsExpired">The link is there but opens nothing any more.</param>
public sealed record AccessList(IReadOnlyList<AccessMember> Members, InviteLink? Invite, bool IsExpired);

/// <summary>Everyone in a preparation and its invite link; for admins.</summary>
public sealed class GetAccess(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    public async Task<AccessList> ExecuteAsync(PreparationRef at, CancellationToken ct = default)
    {
        var (preparation, actor) = await Sharing.OpenAsync(preparations, tournaments, at, clock, ct);
        var names = (await users.GetManyAsync(preparation.Members.Select(m => m.UserId).ToList(), ct))
            .ToDictionary(u => u.Id, u => u.DisplayName);

        var members = preparation.Members
            .Select(m => new AccessMember(m.UserId, names.GetValueOrDefault(m.UserId) ?? User.NoName, m.IsAdmin,
                m.UserId == actor.User, preparation.CanRemove(m.UserId, actor)))
            .OrderByDescending(m => m.IsAdmin).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new AccessList(members, preparation.Invite,
            preparation.Invite is { } invite && !invite.IsValidAt(clock.Now));
    }
}

/// <summary>Makes the invite link, or resets it.</summary>
public sealed class CreateInviteLink(
    IPreparationRepository preparations, ITournamentRepository tournaments, IClock clock)
{
    /// <param name="validFor">Null: no end.</param>
    public async Task<InviteLink> ExecuteAsync(PreparationRef at, TimeSpan? validFor = null, CancellationToken ct = default)
    {
        InviteLink? link = null;
        await Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => link = preparation.CreateInvite(actor, clock.Now, validFor), ct);
        return link!;
    }
}

public sealed class SetInviteExpiry(
    IPreparationRepository preparations, ITournamentRepository tournaments, IClock clock)
{
    public Task ExecuteAsync(PreparationRef at, TimeSpan? validFor, CancellationToken ct = default) =>
        Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => preparation.SetInviteExpiry(actor, validFor, clock.Now), ct);
}

/// <summary>Finds registered users by name, to add them. Those already in are left out.</summary>
public sealed class SearchPeople(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    private const int MaxHits = 10;

    public async Task<IReadOnlyList<User>> ExecuteAsync(PreparationRef at, string? text, CancellationToken ct = default)
    {
        var (preparation, _) = await Sharing.OpenAsync(preparations, tournaments, at, clock, ct);
        var wanted = text?.Trim() ?? "";
        if (wanted.Length < User.MinSearchLength) return [];
        // ask for enough to fill the list although members are dropped
        var found = await users.SearchByNameAsync(wanted, MaxHits + preparation.Members.Count, ct);
        return found.Where(u => preparation.AccessOf(u.Id) == AccessLevel.None).Take(MaxHits).ToList();
    }
}

/// <summary>
/// Adds a registered user, or makes a member admin or no admin any more. Somebody who prepares another team in the
/// tournament is not added: one prepares one team per tournament, and they sort out among themselves which.
/// </summary>
public sealed class SetMemberAccess(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    public static string PreparesAnotherTeam(string name) =>
        $"{name} already prepares another team in this tournament.";

    public async Task ExecuteAsync(PreparationRef at, UserId user, bool isAdmin, CancellationToken ct = default)
    {
        var added = await users.GetAsync(user, ct) ?? throw new NotFoundException("User");
        await MembershipGate.RunAsync(user, async () =>
        {
            // admins first: nobody else gets to know what somebody prepares
            var (preparation, _) = await Sharing.OpenAsync(preparations, tournaments, at, clock, ct);
            if (preparation.AccessOf(user) == AccessLevel.None) await EnsureFreeAsync(preparation, added, ct);
            await Sharing.ChangeAsync(preparations, tournaments, at, clock,
                (current, actor) => current.SetMember(user, isAdmin, actor, clock.Now), ct);
            return true;
        }, ct);
    }

    private async Task EnsureFreeAsync(Preparation target, User user, CancellationToken ct)
    {
        var tournament = await tournaments.GetAsync(target.TournamentId, ct) ?? throw new NotFoundException("Tournament");
        if (tournament.IsShowcase) return; // the demo teams belong to everybody
        var elsewhere = (await preparations.ListByMemberAsync(user.Id, ct)).Any(other =>
            other.TournamentId == target.TournamentId && other.OwnParticipantId != target.OwnParticipantId
            && tournament.Participants.Any(p => p.Id == other.OwnParticipantId)); // a team that left does not count
        if (elsewhere) throw new ConflictException(PreparesAnotherTeam(user.DisplayName));
    }
}

/// <summary>An admin removes somebody; every member may remove themselves.</summary>
public sealed class RemoveMember(
    IPreparationRepository preparations, ITournamentRepository tournaments, IClock clock)
{
    public Task ExecuteAsync(PreparationRef at, UserId user, CancellationToken ct = default) =>
        Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => preparation.Remove(user, actor), ct,
            needed: user == at.Caller?.Id ? AccessLevel.Member : AccessLevel.Admin);
}

/// <summary>Managing access takes admin rights; changes are saved with optimistic concurrency.</summary>
internal static class Sharing
{
    private const int MaxAttempts = 5;

    public static async Task<(Preparation, Actor)> OpenAsync(IPreparationRepository preparations,
        ITournamentRepository tournaments, PreparationRef at, IClock clock, CancellationToken ct,
        AccessLevel needed = AccessLevel.Admin)
    {
        var (preparation, level, _) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
        if (level < needed) throw ForbiddenException.AdminsOnly();
        return (preparation, new Actor(at.Caller?.Id, level));
    }

    public static async Task ChangeAsync(IPreparationRepository preparations, ITournamentRepository tournaments,
        PreparationRef at, IClock clock, Action<Preparation, Actor> change, CancellationToken ct,
        AccessLevel needed = AccessLevel.Admin)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (preparation, actor) = await OpenAsync(preparations, tournaments, at, clock, ct, needed);
            change(preparation, actor);
            try
            {
                await preparations.SaveAsync(preparation, ct);
                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                await Task.Delay(Random.Shared.Next(10, 50) * attempt, ct);
            }
        }
    }
}
