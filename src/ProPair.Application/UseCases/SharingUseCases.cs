using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

public sealed record AccessMember(UserId UserId, string Name, AccessLevel Level, bool IsCreator, bool IsYou, bool CanRemove);

/// <param name="CreatedBy">Name of the creator; null when made without signing in.</param>
/// <param name="IsCurrent">The link the caller is here with.</param>
public sealed record AccessLink(ShareLink Link, string? CreatedBy, bool IsCurrent, bool CanRevoke);

/// <param name="CanAddPeople">Only signed-in users may look others up.</param>
public sealed record AccessList(IReadOnlyList<AccessMember> Members, IReadOnlyList<AccessLink> Links, bool CanAddPeople);

/// <summary>Everyone and every link that gets into a preparation; for those with edit rights.</summary>
public sealed class GetAccess(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    public async Task<AccessList> ExecuteAsync(PreparationRef at, CancellationToken ct = default)
    {
        var (preparation, actor) = await Sharing.OpenAsync(preparations, tournaments, at, clock, ct);
        var ids = preparation.Members.Select(m => m.UserId)
            .Concat(preparation.Links.Select(l => l.CreatedBy).OfType<UserId>()).Distinct().ToList();
        var names = (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        string Name(UserId id) => names.GetValueOrDefault(id) ?? User.NoName;

        var members = preparation.Members
            .Select(m => new AccessMember(m.UserId, Name(m.UserId), m.Level, m.UserId == preparation.CreatedBy,
                m.UserId == actor.User, preparation.CanRemove(m.UserId, actor)))
            .OrderByDescending(m => m.IsCreator).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var links = preparation.Links
            .Select(l => new AccessLink(l, l.CreatedBy is { } by ? Name(by) : null, l.Token.Value == at.Key,
                preparation.CanRevokeLink(l.Id, actor, at.Key)))
            .ToList();
        return new AccessList(members, links, at.Caller is not null);
    }
}

public sealed class CreateShareLink(
    IPreparationRepository preparations, ITournamentRepository tournaments, IClock clock)
{
    public async Task<ShareLink> ExecuteAsync(PreparationRef at, AccessLevel level, string? label,
        CancellationToken ct = default)
    {
        ShareLink? link = null;
        await Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => link = preparation.CreateLink(level, label, actor.User, clock.Now), ct);
        return link!;
    }
}

public sealed class RevokeShareLink(
    IPreparationRepository preparations, ITournamentRepository tournaments, IClock clock)
{
    public Task ExecuteAsync(PreparationRef at, ShareLinkId id, CancellationToken ct = default) =>
        Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => preparation.RevokeLink(id, actor, at.Key), ct);
}

/// <summary>Finds registered users by name, to add them. Those already in are left out.</summary>
public sealed class SearchPeople(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    private const int MaxHits = 10;

    public async Task<IReadOnlyList<User>> ExecuteAsync(PreparationRef at, string? text, CancellationToken ct = default)
    {
        if (at.Caller is null) throw new ForbiddenException("Sign in to look for people.");
        var (preparation, _) = await Sharing.OpenAsync(preparations, tournaments, at, clock, ct);
        var wanted = text?.Trim() ?? "";
        if (wanted.Length < User.MinSearchLength) return [];
        // ask for enough to fill the list although members are dropped
        var found = await users.SearchByNameAsync(wanted, MaxHits + preparation.Members.Count, ct);
        return found.Where(u => preparation.AccessOf(u.Id) == AccessLevel.None).Take(MaxHits).ToList();
    }
}

/// <summary>Adds a registered user, or changes what a member may do.</summary>
public sealed class SetMemberAccess(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    public async Task ExecuteAsync(PreparationRef at, UserId user, AccessLevel level, CancellationToken ct = default)
    {
        if (at.Caller is null) throw new ForbiddenException("Sign in to add people.");
        _ = await users.GetAsync(user, ct) ?? throw new NotFoundException("User");
        await Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => preparation.SetMember(user, level, actor, clock.Now), ct);
    }
}

public sealed class RemoveMember(
    IPreparationRepository preparations, ITournamentRepository tournaments, IClock clock)
{
    public Task ExecuteAsync(PreparationRef at, UserId user, CancellationToken ct = default) =>
        Sharing.ChangeAsync(preparations, tournaments, at, clock,
            (preparation, actor) => preparation.Remove(user, actor), ct);
}

/// <summary>Managing access takes edit rights; changes are saved with optimistic concurrency.</summary>
internal static class Sharing
{
    private const int MaxAttempts = 5;

    public static async Task<(Preparation, Actor)> OpenAsync(IPreparationRepository preparations,
        ITournamentRepository tournaments, PreparationRef at, IClock clock, CancellationToken ct)
    {
        var (preparation, level, _) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
        if (level != AccessLevel.Edit) throw ForbiddenException.ReadOnly();
        return (preparation, new Actor(at.Caller?.Id, level));
    }

    public static async Task ChangeAsync(IPreparationRepository preparations, ITournamentRepository tournaments,
        PreparationRef at, IClock clock, Action<Preparation, Actor> change, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (preparation, actor) = await OpenAsync(preparations, tournaments, at, clock, ct);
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
