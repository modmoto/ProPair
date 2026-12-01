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

/// <summary>Ordered: a higher value allows more.</summary>
public enum AccessLevel { None, Read, Edit }

/// <summary>A signed-in user who may open the preparation without a link.</summary>
public sealed record Member(UserId UserId, AccessLevel Level, DateTimeOffset JoinedAt);

/// <summary>A link that opens the preparation, until it is revoked. Every link has its own token.</summary>
/// <param name="CreatedBy">Null: made without signing in.</param>
public sealed record ShareLink(
    ShareLinkId Id, ShareToken Token, AccessLevel Level, string? Label, UserId? CreatedBy, DateTimeOffset CreatedAt)
{
    public const int MaxLabelLength = 40;
}

/// <summary>Who changes the access: the signed-in user (if any) and what they may do here.</summary>
public sealed record Actor(UserId? User, AccessLevel Access);

/// <summary>Our team's preparation for one tournament. The rating scale is copied from the team and fixed.</summary>
public sealed class Preparation : AggregateRoot<PreparationId>
{
    private readonly Dictionary<PlayerId, Note> _playerNotes;
    private readonly Dictionary<ListLineKey, ListMark> _listMarks;
    private readonly List<Member> _members;
    private readonly List<ShareLink> _links;

    /// <summary>Far more than any team needs; stops runaway creation.</summary>
    public const int MaxLinks = 30;

    public TeamId TeamId { get; }
    public TournamentId TournamentId { get; }
    public ParticipantId OwnParticipantId { get; }
    public RatingScale RatingScale { get; }
    public IReadOnlyList<ShareLink> Links => _links;

    /// <summary>The user who started the preparation; null when it was started without signing in.</summary>
    public UserId? CreatedBy { get; private set; }

    public IReadOnlyList<Member> Members => _members;

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Notes on players' lists (own and opponents), shared by all matrices of this tournament.</summary>
    public IReadOnlyDictionary<PlayerId, Note> PlayerNotes => _playerNotes;

    /// <summary>Coloured marks on single lines of players' lists.</summary>
    public IReadOnlyDictionary<ListLineKey, ListMark> ListMarks => _listMarks;

    public Preparation(PreparationId id, TeamId teamId, TournamentId tournamentId, ParticipantId ownParticipantId,
        RatingScale ratingScale, IEnumerable<ShareLink> links,
        IDictionary<PlayerId, Note>? playerNotes = null, IDictionary<ListLineKey, ListMark>? listMarks = null,
        IEnumerable<Member>? members = null, UserId? createdBy = null, DateTimeOffset createdAt = default) : base(id)
    {
        CreatedAt = createdAt;
        _members = members?.ToList() ?? [];
        CreatedBy = createdBy;
        _playerNotes = new Dictionary<PlayerId, Note>(playerNotes ?? new Dictionary<PlayerId, Note>());
        _listMarks = new Dictionary<ListLineKey, ListMark>(listMarks ?? new Dictionary<ListLineKey, ListMark>());
        TeamId = teamId;
        TournamentId = tournamentId;
        OwnParticipantId = ownParticipantId;
        RatingScale = ratingScale;
        _links = links.ToList();
    }

    /// <summary>
    /// A new preparation. A signed-in creator is its first member and needs no link. Started without a sign-in it
    /// comes with one edit link, the only way back in.
    /// </summary>
    public static Preparation Start(Teams.Team team, Tournaments.Tournament tournament, ParticipantId ownParticipantId,
        DateTimeOffset now, UserId? creator = null)
    {
        tournament.GetParticipant(ownParticipantId); // must exist
        var preparation = new Preparation(PreparationId.New(), team.Id, tournament.Id, ownParticipantId,
            team.DefaultRatingScale, [], createdBy: creator, createdAt: now);
        if (creator is { } user) preparation.Join(user, AccessLevel.Edit, now);
        else preparation.CreateLink(AccessLevel.Edit, null, null, now);
        return preparation;
    }

    // ---------- taking "That's us" back ----------

    /// <summary>
    /// Someone with edit rights may take the preparation back, which discards it – as long as nobody else is a member.
    /// </summary>
    public bool CanBeTakenBack(Actor by) => RefusalToTakeBack(by) is null;

    public void EnsureCanBeTakenBack(Actor by)
    {
        if (RefusalToTakeBack(by) is { } reason) throw new DomainException(reason);
    }

    private string? RefusalToTakeBack(Actor by)
    {
        if (by.Access != AccessLevel.Edit) return "Only with edit rights.";
        return _members.Any(m => m.UserId != by.User)
            ? "Others are in this team – remove them first, or leave the team."
            : null;
    }

    // ---------- links ----------

    public ShareLink CreateLink(AccessLevel level, string? label, UserId? by, DateTimeOffset now)
    {
        EnsureGrantable(level);
        var name = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        if (name?.Length > ShareLink.MaxLabelLength)
            throw new DomainException($"The label is longer than {ShareLink.MaxLabelLength} characters.");
        if (_links.Count >= MaxLinks) throw new DomainException($"At most {MaxLinks} links – revoke one first.");
        var link = new ShareLink(ShareLinkId.New(), ShareToken.New(), level, name, by, now);
        _links.Add(link);
        return link;
    }

    /// <summary>From now on the link's token opens nothing. Members who came in through it stay.</summary>
    /// <param name="usedToken">The token the caller is here with.</param>
    public void RevokeLink(ShareLinkId id, Actor by, string? usedToken)
    {
        if (RefusalToRevoke(id, by, usedToken) is { } reason) throw new DomainException(reason);
        _links.RemoveAll(l => l.Id == id);
    }

    public bool CanRevokeLink(ShareLinkId id, Actor by, string? usedToken) => RefusalToRevoke(id, by, usedToken) is null;

    private string? RefusalToRevoke(ShareLinkId id, Actor by, string? usedToken)
    {
        if (by.Access != AccessLevel.Edit) return "Only with edit rights.";
        var link = _links.FirstOrDefault(l => l.Id == id);
        if (link is null) return "This link does not exist any more.";
        if (link.Token.Value == usedToken && (by.User is not { } user || AccessOf(user) != AccessLevel.Edit))
            return "You are using this link – revoking it would lock you out.";
        if (link.Level == AccessLevel.Edit && _links.Count(l => l.Level == AccessLevel.Edit) == 1
            && _members.All(m => m.Level != AccessLevel.Edit))
            return "This is the last way to edit – create another edit link first.";
        return null;
    }

    // ---------- members ----------

    public AccessLevel AccessOf(UserId user) => _members.FirstOrDefault(m => m.UserId == user)?.Level ?? AccessLevel.None;

    /// <summary>Adds a member or raises their rights; never takes rights away. True when something changed.</summary>
    public bool Join(UserId user, AccessLevel level, DateTimeOffset now)
    {
        if (level <= AccessOf(user)) return false;
        var index = _members.FindIndex(m => m.UserId == user);
        if (index < 0) _members.Add(new Member(user, level, now));
        else _members[index] = _members[index] with { Level = level };
        return true;
    }

    /// <summary>Someone with edit rights gives a user access, or changes it.</summary>
    public void SetMember(UserId user, AccessLevel level, Actor by, DateTimeOffset now)
    {
        EnsureGrantable(level);
        if (by.Access != AccessLevel.Edit) throw new DomainException("Only with edit rights.");
        var current = AccessOf(user);
        if (level < current)
        {
            if (user == CreatedBy && user != by.User)
                throw new DomainException("The creator's rights cannot be taken away.");
            if (IsLastEditor(user)) throw new DomainException("The last member with edit rights stays.");
        }
        var index = _members.FindIndex(m => m.UserId == user);
        if (index < 0) _members.Add(new Member(user, level, now));
        else _members[index] = _members[index] with { Level = level };
    }

    /// <summary>
    /// Whether <paramref name="by"/> may take <paramref name="user"/> out. With edit rights one manages the others,
    /// every member may leave. Nobody else removes the creator. The last member with edit rights is not removed
    /// while nothing else leads in; they may leave when an edit link remains.
    /// </summary>
    public bool CanRemove(UserId user, Actor by) => RefusalToRemove(user, by) is null;

    public void Remove(UserId user, Actor by)
    {
        if (RefusalToRemove(user, by) is { } reason) throw new DomainException(reason);
        _members.RemoveAll(m => m.UserId == user);
    }

    private string? RefusalToRemove(UserId user, Actor by)
    {
        var leaving = user == by.User;
        if (AccessOf(user) == AccessLevel.None) return "Not a member of this preparation.";
        if (!leaving && by.Access != AccessLevel.Edit) return "Only with edit rights.";
        if (!leaving && user == CreatedBy) return "The creator cannot be removed.";
        if (!IsLastEditor(user) || (leaving && _links.Any(l => l.Level == AccessLevel.Edit))) return null;
        return "The last member with edit rights stays.";
    }

    private bool IsLastEditor(UserId user) =>
        AccessOf(user) == AccessLevel.Edit && _members.Count(m => m.Level == AccessLevel.Edit) == 1;

    private static void EnsureGrantable(AccessLevel level)
    {
        if (level is not (AccessLevel.Read or AccessLevel.Edit))
            throw new DomainException("Access is either edit or read.");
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

    /// <summary>What a link token allows; no token allows nothing.</summary>
    public AccessLevel AccessFor(string? token) =>
        _links.FirstOrDefault(l => l.Token.Value == token)?.Level ?? AccessLevel.None;
}
