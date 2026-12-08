using ProPair.Domain.Common;
using ProPair.Domain.Tournaments;

namespace ProPair.Domain.Users;

/// <summary>
/// Someone who signs in through the identity provider. We keep only the subject id and a display name.
/// Which preparations a user belongs to is decided by the preparations (they hold the members).
/// </summary>
public sealed class User : AggregateRoot<UserId>
{
    public const int MaxNameLength = 60;

    /// <summary>People are searched by at least this many letters.</summary>
    public const int MinSearchLength = 3;
    public const string NoName = "Unnamed";

    /// <summary>The stored "player" of somebody who does not play: coach, NPC.</summary>
    private const string NotPlaying = "";

    private readonly Dictionary<PreparationId, string> _playerLinks;

    /// <summary>The identity provider's stable id of this account.</summary>
    public string Subject { get; }

    /// <summary>Shown to team mates and written as the author of ratings, notes and marks. Never an e-mail address.</summary>
    public string DisplayName { get; private set; }

    /// <summary>The name the user plays under on New Recruit; null: the display name.</summary>
    public string? NewRecruitName { get; private set; }

    /// <summary>The tournament shown on top of the start page; null: the most urgent one.</summary>
    public TournamentId? PinnedTournamentId { get; private set; }

    /// <summary>"That's me": the roster player per preparation, by name – names survive a changed list, ids do not.</summary>
    public IReadOnlyDictionary<PreparationId, string> PlayerLinks => _playerLinks;

    public User(UserId id, string subject, string displayName, TournamentId? pinnedTournamentId = null,
        IDictionary<PreparationId, string>? playerLinks = null, string? newRecruitName = null) : base(id)
    {
        Subject = subject;
        DisplayName = displayName;
        PinnedTournamentId = pinnedTournamentId;
        NewRecruitName = newRecruitName;
        _playerLinks = new Dictionary<PreparationId, string>(playerLinks ?? new Dictionary<PreparationId, string>());
    }

    public static User Register(string subject, string? name)
    {
        if (string.IsNullOrWhiteSpace(subject)) throw new DomainException("A user needs a subject.");
        return new User(UserId.New(), subject, Clean(name));
    }

    /// <summary>Takes over the name the identity provider has now; true when it changed.</summary>
    public bool Rename(string? name)
    {
        var clean = Clean(name);
        if (clean == DisplayName) return false;
        DisplayName = clean;
        return true;
    }

    public void PlayAs(string? newRecruitName)
    {
        var clean = newRecruitName?.Trim() ?? "";
        if (clean.Length > MaxNameLength) throw new DomainException($"A name has at most {MaxNameLength} characters.");
        NewRecruitName = clean.Length > 0 ? clean : null;
    }

    public void PickedAs(string playerName)
    {
        if (playerName.Trim().Length <= MaxNameLength) PlayAs(playerName);
    }

    public void Disown(string playerName)
    {
        if (NewRecruitName is not null && Same(NewRecruitName, playerName)) NewRecruitName = null;
    }

    public void Pin(TournamentId? tournament) => PinnedTournamentId = tournament;

    public Player LinkPlayer(PreparationId preparation, Participant own, PlayerId player)
    {
        var linked = own.Roster.FirstOrDefault(p => p.Id == player && !p.IsDummy)
                     ?? throw new DomainException("This player is not in your team.");
        _playerLinks[preparation] = linked.Name;
        return linked;
    }

    /// <summary>"I don't play": nobody's row is mine, whatever the names say.</summary>
    public void LinkNonPlaying(PreparationId preparation) => _playerLinks[preparation] = NotPlaying;

    public bool IsNonPlaying(PreparationId preparation) =>
        _playerLinks.TryGetValue(preparation, out var name) && name == NotPlaying;

    public void UnlinkPlayer(PreparationId preparation) => _playerLinks.Remove(preparation);

    /// <summary>The linked player; without a link the one whose name matches ours, if that is unambiguous.
    /// A New Recruit name has to match completely.</summary>
    public Player? PlayerIn(PreparationId preparation, Participant own)
    {
        if (IsNonPlaying(preparation)) return null;
        var players = own.Roster.Where(p => !p.IsDummy).ToList();
        if (_playerLinks.TryGetValue(preparation, out var name) &&
            players.FirstOrDefault(p => Same(p.Name, name)) is { } linked)
            return linked;

        var exact = players.Where(p => Same(p.Name, NewRecruitName ?? DisplayName)).ToList();
        if (exact.Count == 1) return exact[0];

        // identity providers often only give a first name; "Unnamed" matches nobody
        if (NewRecruitName is not null || DisplayName == NoName) return null;
        var first = players.Where(p => Same(FirstWord(p.Name), FirstWord(DisplayName))).ToList();
        return first.Count == 1 ? first[0] : null;
    }

    private static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string FirstWord(string name) => name.Trim().Split(' ')[0];

    private static string Clean(string? name)
    {
        // an address instead of a name: keep what is before the @
        var clean = (name ?? "").Split('@')[0].Trim();
        if (clean.Length > MaxNameLength) clean = clean[..MaxNameLength].TrimEnd();
        return clean.Length > 0 ? clean : NoName;
    }
}
