using System.Security.Cryptography;
using ProPair.Domain.Common;
using ProPair.Domain.Ratings;

namespace ProPair.Domain.Preparations;

/// <summary>Secret token for link-based access without login.</summary>
public readonly record struct ShareToken(string Value)
{
    /// <summary>Crockford base32 in lower case: no i, l, o, u – easy to read out and type.</summary>
    public const string Alphabet = "0123456789abcdefghjkmnpqrstvwxyz";

    /// <summary>10 characters = 50 bits. Older, longer tokens stay valid.</summary>
    public const int Length = 10;

    public static ShareToken New() => new(RandomNumberGenerator.GetString(Alphabet, Length));
    public override string ToString() => Value;
}

/// <summary>
/// What somebody may do, ordered: a higher value allows more. A guest came with the invite link and rates, writes
/// notes and exports; a member signed in and also pairs; an admin also manages people, the link and the preparation.
/// </summary>
public enum AccessLevel { None, Guest, Member, Admin }

/// <summary>A signed-in user who belongs to the preparation and needs no link.</summary>
public sealed record Member(UserId UserId, bool IsAdmin, DateTimeOffset JoinedAt);

/// <summary>The one link into a preparation. It exists once an admin makes it and until it is reset or expires.</summary>
/// <param name="CreatedBy">Who invites; null for the demo.</param>
/// <param name="ExpiresAt">Null: until it is reset.</param>
public sealed record InviteLink(ShareToken Token, UserId? CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt = null)
{
    public bool IsValidAt(DateTimeOffset now) => ExpiresAt is not { } end || now < end;
}

/// <summary>Who changes the access: the signed-in user (if any) and what they may do here.</summary>
public sealed record Actor(UserId? User, AccessLevel Access);

/// <summary>Our team's preparation for one tournament. The rating scale is copied from the team and fixed.</summary>
public sealed class Preparation : AggregateRoot<PreparationId>
{
    private readonly Dictionary<PlayerId, Note> _playerNotes;
    private readonly Dictionary<ListLineKey, ListMark> _listMarks;
    private readonly List<SavedCombat> _combats;
    private readonly List<Member> _members;

    public TeamId TeamId { get; }
    public TournamentId TournamentId { get; }
    public ParticipantId OwnParticipantId { get; }
    public RatingScale RatingScale { get; }
    /// <summary>Null: nobody was invited by link yet.</summary>
    public InviteLink? Invite { get; private set; }

    /// <summary>The user who started the preparation; null only for the demo.</summary>
    public UserId? CreatedBy { get; private set; }

    public IReadOnlyList<Member> Members => _members;

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Notes on players' lists (own and opponents), shared by all matrices of this tournament.</summary>
    public IReadOnlyDictionary<PlayerId, Note> PlayerNotes => _playerNotes;

    /// <summary>Coloured marks on single lines of players' lists.</summary>
    public IReadOnlyDictionary<ListLineKey, ListMark> ListMarks => _listMarks;

    public IReadOnlyList<SavedCombat> Combats => _combats;

    public Preparation(PreparationId id, TeamId teamId, TournamentId tournamentId, ParticipantId ownParticipantId,
        RatingScale ratingScale, InviteLink? invite = null,
        IDictionary<PlayerId, Note>? playerNotes = null, IDictionary<ListLineKey, ListMark>? listMarks = null,
        IEnumerable<Member>? members = null, UserId? createdBy = null, DateTimeOffset createdAt = default,
        IEnumerable<SavedCombat>? combats = null) : base(id)
    {
        CreatedAt = createdAt;
        _combats = combats?.ToList() ?? [];
        _members = members?.ToList() ?? [];
        CreatedBy = createdBy;
        _playerNotes = new Dictionary<PlayerId, Note>(playerNotes ?? new Dictionary<PlayerId, Note>());
        _listMarks = new Dictionary<ListLineKey, ListMark>(listMarks ?? new Dictionary<ListLineKey, ListMark>());
        TeamId = teamId;
        TournamentId = tournamentId;
        OwnParticipantId = ownParticipantId;
        RatingScale = ratingScale;
        Invite = invite;
    }

    /// <summary>A new preparation: whoever starts it is its first admin. No link exists yet.</summary>
    public static Preparation Start(Teams.Team team, Tournaments.Tournament tournament, ParticipantId ownParticipantId,
        DateTimeOffset now, UserId creator)
    {
        var preparation = New(team, tournament, ownParticipantId, now, creator);
        preparation._members.Add(new Member(creator, true, now));
        return preparation;
    }

    /// <summary>The preparation behind /demo: it belongs to nobody and is open through its link.</summary>
    public static Preparation StartShowcase(Teams.Team team, Tournaments.Tournament tournament,
        ParticipantId ownParticipantId, DateTimeOffset now)
    {
        var preparation = New(team, tournament, ownParticipantId, now, null);
        preparation.Invite = new InviteLink(ShareToken.New(), null, now);
        return preparation;
    }

    private static Preparation New(Teams.Team team, Tournaments.Tournament tournament, ParticipantId ownParticipantId,
        DateTimeOffset now, UserId? creator)
    {
        if (tournament.GetParticipant(ownParticipantId).Roster.Count == 0)
            throw new DomainException(tournament.IsSingle ? PlayerWithoutList : TeamWithoutPlayers);
        return new Preparation(PreparationId.New(), team.Id, tournament.Id, ownParticipantId,
            team.DefaultRatingScale, createdBy: creator, createdAt: now);
    }

    // ---------- deleting ----------

    /// <summary>Admins may delete the preparation, whoever else is in it.</summary>
    public bool CanBeDeleted(Actor by) => by.Access == AccessLevel.Admin;

    public void EnsureCanBeDeleted(Actor by) => EnsureAdmin(by);

    // ---------- the invite link ----------

    /// <summary>Makes the link, or replaces it: the old one stops working at once. Members stay.</summary>
    /// <param name="validFor">Null: no end.</param>
    public InviteLink CreateInvite(Actor by, DateTimeOffset now, TimeSpan? validFor = null)
    {
        EnsureAdmin(by);
        return Invite = new InviteLink(ShareToken.New(), by.User, now, EndOf(validFor, now));
    }

    /// <summary>Changes when the link stops working; the link itself stays the same.</summary>
    public void SetInviteExpiry(Actor by, TimeSpan? validFor, DateTimeOffset now)
    {
        EnsureAdmin(by);
        if (Invite is null) throw new DomainException("There is no invite link yet.");
        Invite = Invite with { ExpiresAt = EndOf(validFor, now) };
    }

    private static DateTimeOffset? EndOf(TimeSpan? validFor, DateTimeOffset now)
    {
        if (validFor is not { } span) return null;
        if (span <= TimeSpan.Zero) throw new DomainException("The link has to be valid for some time.");
        return now + span;
    }

    /// <summary>What a link token allows: being a guest, or nothing.</summary>
    public AccessLevel AccessFor(string? token, DateTimeOffset now) =>
        Invite is { } invite && invite.Token.Value == token && invite.IsValidAt(now) ? AccessLevel.Guest : AccessLevel.None;

    // ---------- members ----------

    public AccessLevel AccessOf(UserId user) => _members.FirstOrDefault(m => m.UserId == user) switch
    {
        null => AccessLevel.None,
        { IsAdmin: true } => AccessLevel.Admin,
        _ => AccessLevel.Member,
    };

    /// <summary>Somebody accepts the invite. True when something changed.</summary>
    public bool Join(UserId user, DateTimeOffset now)
    {
        if (AccessOf(user) != AccessLevel.None) return false;
        _members.Add(new Member(user, false, now));
        return true;
    }

    /// <summary>An admin adds a user, or makes a member admin or no admin any more. All admins are equal.</summary>
    public void SetMember(UserId user, bool isAdmin, Actor by, DateTimeOffset now)
    {
        EnsureAdmin(by);
        if (!isAdmin && IsLastAdmin(user)) throw new DomainException(LastAdminStays);
        var index = _members.FindIndex(m => m.UserId == user);
        if (index < 0) _members.Add(new Member(user, isAdmin, now));
        else _members[index] = _members[index] with { IsAdmin = isAdmin };
    }

    /// <summary>
    /// Whether <paramref name="by"/> may take <paramref name="user"/> out: admins remove anybody, every member may
    /// leave. The last admin stays.
    /// </summary>
    public bool CanRemove(UserId user, Actor by) => RefusalToRemove(user, by) is null;

    public void Remove(UserId user, Actor by)
    {
        if (RefusalToRemove(user, by) is { } reason) throw new DomainException(reason);
        _members.RemoveAll(m => m.UserId == user);
    }

    public const string LastAdminStays = "The last admin stays – make somebody else admin first.";
    public const string AdminsOnly = "Only admins may do this.";
    public const string TeamWithoutPlayers = "This team has no players yet.";
    public const string PlayerWithoutList = "This player has no list yet.";

    private string? RefusalToRemove(UserId user, Actor by)
    {
        if (AccessOf(user) == AccessLevel.None) return "Not a member of this preparation.";
        if (user != by.User && by.Access != AccessLevel.Admin) return AdminsOnly;
        return IsLastAdmin(user) ? LastAdminStays : null;
    }

    private bool IsLastAdmin(UserId user) =>
        AccessOf(user) == AccessLevel.Admin && _members.Count(m => m.IsAdmin) == 1;

    private static void EnsureAdmin(Actor by)
    {
        if (by.Access != AccessLevel.Admin) throw new DomainException(AdminsOnly);
    }

    /// <summary>Notes and marks on our own players' lists stay when such a list changes: they move to the new id.</summary>
    public void FollowOwnLists(Tournaments.Participant own)
    {
        foreach (var (former, now) in own.ReplacedIds)
        {
            if (_playerNotes.Remove(former, out var note)) _playerNotes.TryAdd(now, note);
            foreach (var key in _listMarks.Keys.Where(k => k.PlayerId == former).ToList())
            {
                _listMarks.Remove(key, out var mark);
                _listMarks.TryAdd(key with { PlayerId = now }, mark!);
            }

            for (var i = 0; i < _combats.Count; i++)
            {
                if (_combats[i].PlayerId == former) _combats[i] = _combats[i] with { PlayerId = now };
                if (_combats[i].OwnPlayerId == former) _combats[i] = _combats[i] with { OwnPlayerId = now };
            }
        }
    }

    /// <summary>Sets the note on a player's list; empty text removes it. The caller checks the player is in the tournament.</summary>
    public void SetPlayerNote(PlayerId playerId, string? text, string author, DateTimeOffset now)
    {
        var note = Note.Create(text, author, now);
        if (note is null) _playerNotes.Remove(playerId);
        else if (_playerNotes.GetValueOrDefault(playerId)?.Text != note.Text) _playerNotes[playerId] = note;
    }

    /// <summary>
    /// Marks a line of a player's list (colour + optional short note), or removes the mark with color null.
    /// <paramref name="listText"/> is the player's current list; the line must exist and match <paramref name="lineText"/>.
    /// </summary>
    public void MarkListLine(PlayerId playerId, string listText, int lineIndex, string lineText, MarkColor? color,
        string? note, string author, DateTimeOffset now)
    {
        var lines = listText.Split('\n');
        if (lineIndex < 0 || lineIndex >= lines.Length || lines[lineIndex].Trim() != lineText.Trim())
            throw new DomainException("List line not found – the list may have changed.");
        if (string.IsNullOrWhiteSpace(author)) throw new DomainException("Author is required.");

        var key = new ListLineKey(playerId, lineIndex);
        if (color is null)
        {
            _listMarks.Remove(key);
            return;
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote?.Length > ListMark.MaxNoteLength)
            throw new DomainException($"Mark note is longer than {ListMark.MaxNoteLength} characters.");
        _listMarks[key] = new ListMark(lineIndex, lineText.Trim(), color.Value, trimmedNote, author.Trim(), now);
    }

    /// <summary>Marks for a player's current list. Lines that moved after a re-import are found again by text.</summary>
    public IReadOnlyList<ListMark> MarksFor(PlayerId playerId, string listText)
    {
        var lines = listText.Split('\n').Select(l => l.Trim()).ToArray();
        var result = new List<ListMark>();
        var taken = new HashSet<int>();
        foreach (var mark in _listMarks.Where(m => m.Key.PlayerId == playerId).Select(m => m.Value).OrderBy(m => m.LineIndex))
        {
            var index = mark.LineIndex < lines.Length && lines[mark.LineIndex] == mark.LineText && !taken.Contains(mark.LineIndex)
                ? mark.LineIndex
                : Enumerable.Range(0, lines.Length).FirstOrDefault(i => lines[i] == mark.LineText && !taken.Contains(i), -1);
            if (index < 0) continue; // line no longer in the list
            taken.Add(index);
            result.Add(mark with { LineIndex = index });
        }
        return result;
    }

    public void SaveCombat(SavedCombat combat, string listText, string ownListText)
    {
        if (string.IsNullOrWhiteSpace(combat.Author)) throw new DomainException("Author is required.");
        if (combat.Ours.Count is 0 or > SavedCombat.MaxUnits || combat.Theirs.Count is 0 or > SavedCombat.MaxUnits)
            throw new DomainException("A saved comparison needs units on both sides.");
        if (!InList(combat.Theirs, listText) || !InList(combat.Ours, ownListText))
            throw new DomainException("List line not found – the list may have changed.");

        _combats.RemoveAll(combat.SameFight);
        if (_combats.Count(c => c.PlayerId == combat.PlayerId) >= SavedCombat.MaxPerPlayer)
            throw new DomainException("Too many saved comparisons for this list.");
        _combats.Add(combat);
    }

    public void RemoveCombat(PlayerId playerId, Guid id) => _combats.RemoveAll(c => c.PlayerId == playerId && c.Id == id);

    public IReadOnlyList<SavedCombat> CombatsFor(Tournaments.Player player, IReadOnlyList<Tournaments.Player> ownRoster)
    {
        var result = new List<SavedCombat>();
        foreach (var combat in _combats.Where(c => c.PlayerId == player.Id).OrderBy(c => c.Case).ThenBy(c => c.UpdatedAt))
        {
            if (ownRoster.FirstOrDefault(p => p.Id == combat.OwnPlayerId) is not { } own) continue;
            if (Find(combat.Theirs, player.ListText) is not { } theirs || Find(combat.Ours, own.ListText) is not { } ours)
                continue;
            result.Add(combat with { Theirs = theirs, Ours = ours });
        }

        return result;
    }

    private static bool InList(IReadOnlyList<CombatUnit> units, string listText)
    {
        var lines = listText.Split('\n');
        return units.All(u => u.Line >= 0 && u.Line < lines.Length && lines[u.Line].Trim() == u.LineText.Trim());
    }

    private static List<CombatUnit>? Find(IReadOnlyList<CombatUnit> units, string listText)
    {
        var lines = listText.Split('\n').Select(l => l.Trim()).ToArray();
        var found = new List<CombatUnit>();
        var taken = new HashSet<int>();
        foreach (var unit in units)
        {
            var text = unit.LineText.Trim();
            var index = unit.Line < lines.Length && lines[unit.Line] == text && !taken.Contains(unit.Line)
                ? unit.Line
                : Enumerable.Range(0, lines.Length).FirstOrDefault(i => lines[i] == text && !taken.Contains(i), -1);
            if (index < 0) return null;
            taken.Add(index);
            found.Add(unit with { Line = index });
        }

        return found;
    }
}
