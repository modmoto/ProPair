using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Preparations;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;

namespace ProPair.Application.UseCases;

/// <summary>The copy somebody already has in a tournament while accepting an invite to another one.</summary>
/// <param name="Deletes">Giving it up deletes it: nobody else is a member.</param>
/// <param name="CanRelease">False for the last admin of a copy others are in.</param>
/// <param name="HasWork">Something is rated or written in it.</param>
public sealed record OtherCopy(Participant Own, bool Deletes, bool CanRelease, bool HasWork)
{
    /// <summary>Nothing would be lost, so nothing needs to be asked.</summary>
    public bool GoesSilently => Deletes && !HasWork;
}

/// <summary>Where an invite link leads, as far as whoever holds it may know.</summary>
/// <param name="IsMember">Nothing to accept: the caller is in already (or it is the demo).</param>
/// <param name="Other">Only for a signed-in caller who is a member of another copy in this tournament.</param>
public sealed record InviteView(
    Tournament Tournament, Participant Team, string? InvitedBy, bool IsMember, OtherCopy? Other);

/// <summary>What an invite link says before anybody accepts it. A reset or expired link says nothing.</summary>
public sealed class GetInvite(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IUserRepository users, IClock clock)
{
    public async Task<InviteView> ExecuteAsync(string token, User? caller = null, CancellationToken ct = default)
    {
        var (preparation, tournament, team) = await Invites.FindAsync(preparations, tournaments, token, clock, ct);
        var inviter = preparation.Invite!.CreatedBy is { } id ? await users.GetAsync(id, ct) : null;
        var member = tournament.IsShowcase || (caller is not null && preparation.AccessOf(caller.Id) != AccessLevel.None);

        OtherCopy? other = null;
        if (caller is not null && !member)
        {
            var others = await Invites.OthersAsync(preparations, tournaments, matrices, caller, preparation, ct);
            // the one that needs the most care speaks for all
            other = others.Select(o => o.Copy).OrderBy(c => c.CanRelease).ThenBy(c => c.GoesSilently).FirstOrDefault();
        }

        return new InviteView(tournament, team, inviter?.DisplayName, member, other);
    }
}

/// <summary>"Accept invite": the only way the link makes somebody a member.</summary>
public sealed class AcceptInvite(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
    IUserRepository users, DeletePreparation delete, IClock clock)
{
    private const int MaxAttempts = 5;
    public const string AskFirst = "You already prepare another team in this tournament.";

    public const string StuckAsLastAdmin =
        "You are the only admin of your other team – make somebody else admin there first.";

    /// <param name="switchTeams">The caller agreed to give up the copy they have in this tournament.</param>
    public async Task<(Tournament Tournament, Participant Team)> ExecuteAsync(string token, User caller,
        bool switchTeams = false, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (preparation, tournament, team) = await Invites.FindAsync(preparations, tournaments, token, clock, ct);
            if (tournament.IsShowcase || preparation.AccessOf(caller.Id) != AccessLevel.None) return (tournament, team);

            var others = await Invites.OthersAsync(preparations, tournaments, matrices, caller, preparation, ct);
            if (others.Any(o => !o.Copy.CanRelease)) throw new ConflictException(StuckAsLastAdmin);
            if (!switchTeams && others.Any(o => !o.Copy.GoesSilently)) throw new ConflictException(AskFirst);

            preparation.Join(caller.Id, clock.Now);
            try
            {
                await preparations.SaveAsync(preparation, ct); // first: nothing is given up for an invite that fails
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { continue; } // changed meanwhile: look again

            foreach (var other in others) await ReleaseAsync(other.Preparation.Id, other.Copy.Deletes, caller, ct);
            return (tournament, team);
        }
    }

    /// <summary>Deletes one's own copy, or leaves one others are in.</summary>
    private async Task ReleaseAsync(PreparationId id, bool deletes, User caller, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var preparation = await preparations.GetAsync(id, ct);
            if (preparation is null || preparation.AccessOf(caller.Id) == AccessLevel.None) return;
            try
            {
                // somebody may have joined since we looked: then it is not ours alone to delete
                if (deletes && preparation.Members.Count == 1) await delete.RemoveAsync(preparation, caller, ct);
                else
                {
                    preparation.Remove(caller.Id, new Actor(caller.Id, preparation.AccessOf(caller.Id)));
                    await preparations.SaveAsync(preparation, ct);
                    caller.UnlinkPlayer(id);
                    await users.SaveAsync(caller, ct);
                }

                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts) { }
        }
    }
}

internal static class Invites
{
    public static async Task<(Preparation Preparation, Tournament Tournament, Participant Team)> FindAsync(
        IPreparationRepository preparations, ITournamentRepository tournaments, string token, IClock clock,
        CancellationToken ct)
    {
        var wanted = token.ToLowerInvariant();
        var preparation = await preparations.FindByInviteTokenAsync(wanted, ct);
        if (preparation is null || preparation.AccessFor(wanted, clock.Now) == AccessLevel.None)
            throw new NotFoundException("Invite");
        var tournament = await tournaments.GetAsync(preparation.TournamentId, ct) ?? throw new NotFoundException("Invite");
        return (preparation, tournament, tournament.GetParticipant(preparation.OwnParticipantId));
    }

    /// <summary>The copies the caller is a member of in the same tournament.</summary>
    public static async Task<IReadOnlyList<(Preparation Preparation, OtherCopy Copy)>> OthersAsync(
        IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices,
        User caller, Preparation target, CancellationToken ct)
    {
        var tournament = await tournaments.GetAsync(target.TournamentId, ct) ?? throw new NotFoundException("Invite");
        var result = new List<(Preparation, OtherCopy)>();
        foreach (var other in await preparations.ListByMemberAsync(caller.Id, ct))
        {
            if (other.Id == target.Id || other.TournamentId != target.TournamentId) continue;
            var own = tournament.Participants.FirstOrDefault(p => p.Id == other.OwnParticipantId);
            if (own is null) continue; // the team is gone from the tournament
            var deletes = other.Members.Count == 1;
            var me = new Actor(caller.Id, other.AccessOf(caller.Id));
            var work = other.PlayerNotes.Count > 0 || other.ListMarks.Count > 0
                       || (await matrices.ListAsync(other.Id, ct)).Any(m => m.Cells.Count > 0 || m.Notes.Count > 0);
            result.Add((other, new OtherCopy(own, deletes, deletes || other.CanRemove(caller.Id, me), work)));
        }

        return result;
    }
}
