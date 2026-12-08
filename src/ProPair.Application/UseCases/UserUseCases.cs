using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

/// <summary>Our record of whoever the identity provider vouches for: created on the first request, name kept current.</summary>
public sealed class SignInUser(IUserRepository users)
{
    private const int MaxAttempts = 5;

    public async Task<User> ExecuteAsync(string subject, string? name, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var user = await users.FindBySubjectAsync(subject, ct);
            if (user is not null && !user.Rename(name)) return user;
            user ??= User.Register(subject, name);
            try
            {
                await users.SaveAsync(user, ct);
                return user;
            }
            // the first page load sends several requests at once
            catch (ConcurrencyException) when (attempt < MaxAttempts) { }
        }
    }
}

/// <param name="CanLeave">False for the last admin.</param>
public sealed record MyTeam(
    Preparation Preparation, Tournament Tournament, Participant Own, AccessLevel Access, Player? Player, bool CanLeave,
    bool IsPinned, bool NonPlaying = false);

/// <summary>The teams of a user: every preparation they are a member of, soonest tournament first.</summary>
public sealed class GetProfile(IPreparationRepository preparations, ITournamentRepository tournaments)
{
    public async Task<IReadOnlyList<MyTeam>> ExecuteAsync(User user, CancellationToken ct = default)
    {
        var teams = new List<MyTeam>();
        foreach (var preparation in await preparations.ListByMemberAsync(user.Id, ct))
        {
            var tournament = await tournaments.GetAsync(preparation.TournamentId, ct);
            var own = tournament?.Participants.FirstOrDefault(p => p.Id == preparation.OwnParticipantId);
            if (own is null) continue; // the team is gone from the tournament
            teams.Add(new MyTeam(preparation, tournament!, own, preparation.AccessOf(user.Id),
                tournament.IsSingle ? own.Roster.FirstOrDefault() : user.PlayerIn(preparation.Id, own),
                preparation.CanRemove(user.Id, new Actor(user.Id, preparation.AccessOf(user.Id))),
                user.PinnedTournamentId == preparation.TournamentId, user.IsNonPlaying(preparation.Id)));
        }
        return teams.OrderBy(t => t.Tournament.StartDate ?? DateOnly.MaxValue).ThenBy(t => t.Tournament.Name).ToList();
    }
}

/// <summary>"That's me" within one preparation: a player, nobody who plays, or not said.</summary>
public sealed class SetMyPlayer(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users, IClock clock)
{
    public async Task ExecuteAsync(PreparationRef at, PlayerId? player, bool nonPlaying = false,
        CancellationToken ct = default)
    {
        var user = at.Caller ?? throw new ForbiddenException("Sign in first.");
        var (preparation, _, tournament) = await Access.OpenAsync(preparations, tournaments, at, clock, ct);
        if (nonPlaying) user.LinkNonPlaying(preparation.Id);
        else if (player is { } id)
        {
            var picked = user.LinkPlayer(preparation.Id, tournament.GetParticipant(preparation.OwnParticipantId), id);
            if (!tournament.IsShowcase) user.PickedAs(picked.Name);
        }
        else user.UnlinkPlayer(preparation.Id);
        await users.SaveAsync(user, ct);
    }
}

public sealed class SetNewRecruitName(IUserRepository users)
{
    public async Task ExecuteAsync(User user, string? name, CancellationToken ct = default)
    {
        user.PlayAs(name);
        await users.SaveAsync(user, ct);
    }
}

internal static class SoloName
{
    public static void Disown(User user, Tournament? tournament, Preparation preparation)
    {
        var own = tournament?.Participants.FirstOrDefault(p => p.Id == preparation.OwnParticipantId);
        if (own is not null && tournament!.SoloPlayer(own) is not null) user.Disown(own.Roster[0].Name);
    }
}

/// <summary>Takes a team out of the user's profile.</summary>
public sealed class LeaveTeam(
    IPreparationRepository preparations, ITournamentRepository tournaments, IUserRepository users)
{
    private const int MaxAttempts = 5;

    public async Task ExecuteAsync(User user, PreparationId id, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var preparation = await preparations.GetAsync(id, ct);
            if (preparation is null || preparation.AccessOf(user.Id) == AccessLevel.None)
                throw new NotFoundException("Team");
            preparation.Remove(user.Id, new Actor(user.Id, preparation.AccessOf(user.Id)));
            try
            {
                await preparations.SaveAsync(preparation, ct);
                break;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { }
        }
        user.UnlinkPlayer(id);
        var left = (await preparations.GetAsync(id, ct))!;
        SoloName.Disown(user, await tournaments.GetAsync(left.TournamentId, ct), left);
        await users.SaveAsync(user, ct);
    }
}
