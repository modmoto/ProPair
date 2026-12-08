using System.Text.RegularExpressions;
using ProPair.Domain.Common;
using ProPair.Domain.GameSystems;

namespace ProPair.Domain.Tournaments;

/// <param name="ListChangedAt">Set when a sync brought a different list for this player: for teams playing against
/// them, ratings and notes start over.</param>
/// <param name="IsDummy">Placeholder for a missing player or list.</param>
/// <param name="FormerIds">The ids this player had with earlier lists. The player's own team follows them, so nothing of
/// theirs is lost.</param>
public sealed record Player(PlayerId Id, string Name, string ArmyId, string ListText, DateTimeOffset? ListChangedAt = null,
    bool IsDummy = false, IReadOnlyList<PlayerId>? FormerIds = null)
{
    public static Player Dummy(int number) =>
        new(PlayerId.New(), number == 1 ? "Dummy" : $"Dummy {number}", ArmyDetector.Unknown, "", IsDummy: true);
}

/// <summary>A team taking part in a tournament, with its roster.</summary>
public sealed class Participant(ParticipantId id, string name, IReadOnlyList<Player> roster,
    IReadOnlyList<string>? leftOut = null, string slug = "")
{
    public ParticipantId Id { get; } = id;
    public string Name { get; } = name;

    /// <summary>URL part, unique within the tournament; given by the tournament when the team joins.</summary>
    public string Slug { get; internal set; } = slug;

    public IReadOnlyList<Player> Roster { get; private set; } = roster;

    /// <summary>Players with a list who did not fit into the roster.</summary>
    public IReadOnlyList<string> LeftOut { get; private set; } = leftOut ?? [];

    /// <summary>The source did not deliver exactly one list per place – the matrix may be wrong.</summary>
    public bool IsIncomplete => LeftOut.Count > 0 || Roster.Any(p => p.IsDummy);

    /// <summary>Earlier player ids and the id each of them has now.</summary>
    public IReadOnlyDictionary<PlayerId, PlayerId> ReplacedIds =>
        Roster.SelectMany(p => (p.FormerIds ?? []).Select(former => (former, p.Id)))
            .ToDictionary(x => x.former, x => x.Id);

    internal void ReplaceRoster(IReadOnlyList<Player> roster, IReadOnlyList<string>? leftOut)
    {
        Roster = roster;
        LeftOut = leftOut ?? [];
    }
}

/// <summary>
/// A team or single tournament, usually synced from New Recruit. In a single tournament every participant is one
/// player with a roster of one. Rosters may be empty while the organiser keeps the lists hidden.
/// </summary>
public sealed class Tournament : AggregateRoot<TournamentId>
{
    private readonly List<Participant> _participants;
    private readonly List<string> _previousSlugs;

    /// <summary>External ids of demo tournaments start like this; they are never synced.</summary>
    public const string DemoPrefix = "demo-";

    public string ExternalId { get; }

    /// <summary>For trying the app: ratings in it mean nothing.</summary>
    public bool IsDemo => ExternalId.StartsWith(DemoPrefix);

    /// <summary>The demo tournament behind /demo.</summary>
    public const string ShowcaseExternalId = DemoPrefix + "showcase-etc-2026-nicknames";

    /// <summary>The demo tournament behind /demo-single.</summary>
    public const string SingleShowcaseExternalId = DemoPrefix + "showcase-esc-2026-names";

    /// <summary>
    /// A demo tournament: open to everybody, one shared preparation per team, reset every week. Opening a team joins
    /// nobody's teams and no device lists it.
    /// </summary>
    public bool IsShowcase => ExternalId is ShowcaseExternalId or SingleShowcaseExternalId;

    public string Name { get; private set; }
    public string GameSystemId { get; }

    public bool IsSingle { get; }

    /// <summary>Players per team; null while no roster is known and for single tournaments.</summary>
    public TeamSize? TeamSize { get; private set; }

    public DateOnly? StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }

    /// <summary>False while the organiser hides the lists; the last seen rosters are kept.</summary>
    public bool ListsVisible { get; private set; }

    public DateTimeOffset? LastSyncedAt { get; private set; }
    public IReadOnlyList<Participant> Participants => _participants;

    /// <summary>URL part, unique over all tournaments; empty until assigned.</summary>
    public string Slug { get; private set; }

    /// <summary>Slugs of earlier names: old links still lead here.</summary>
    public IReadOnlyList<string> PreviousSlugs => _previousSlugs;

    /// <summary>The slug this tournament should have: name plus year, e.g. "etc-2027".</summary>
    public string WantedSlug
    {
        get
        {
            var name = Common.Slug.From(Name, "tournament");
            var year = StartDate?.Year.ToString();
            return year is null || name.Split('-').Contains(year) ? name : $"{name}-{year}";
        }
    }

    public Tournament(TournamentId id, string externalId, string name, string gameSystemId, TeamSize? teamSize,
        DateOnly? startDate, IEnumerable<Participant> participants, DateOnly? endDate = null, bool listsVisible = true,
        DateTimeOffset? lastSyncedAt = null, string slug = "", IEnumerable<string>? previousSlugs = null,
        bool isSingle = false) : base(id)
    {
        IsSingle = isSingle;
        Slug = slug;
        _previousSlugs = previousSlugs?.ToList() ?? [];
        ExternalId = externalId;
        Name = name;
        GameSystemId = gameSystemId;
        TeamSize = teamSize;
        StartDate = startDate;
        EndDate = endDate;
        ListsVisible = listsVisible;
        LastSyncedAt = lastSyncedAt;
        _participants = participants.ToList();
        foreach (var p in _participants) EnsureRosterSize(p.Roster);
        foreach (var p in _participants.Where(p => p.Slug.Length == 0)) GiveSlug(p);
        TeamSize ??= NominalSize();
    }

    /// <summary>Sets a new slug and remembers the old one. Whoever assigns it makes sure no other tournament has it.</summary>
    public void AssignSlug(string slug)
    {
        if (slug.Length == 0 || slug != Common.Slug.From(slug, ""))
            throw new DomainException($"'{slug}' is not a valid slug.");
        if (slug == Slug) return;
        if (Slug.Length > 0) _previousSlugs.Add(Slug);
        _previousSlugs.Remove(slug); // renamed back
        Slug = slug;
    }

    public Participant? FindParticipant(string slug) => _participants.FirstOrDefault(p => p.Slug == slug);

    private void GiveSlug(Participant participant) =>
        participant.Slug = Common.Slug.Unique(Common.Slug.From(participant.Name, "team"),
            taken => _participants.Any(p => p.Slug == taken));

    public Participant GetParticipant(ParticipantId id) =>
        _participants.FirstOrDefault(p => p.Id == id) ?? throw new DomainException("Unknown participant.");

    /// <summary>The player a preparation of a single tournament is about; null for teams.</summary>
    public PlayerId? SoloPlayer(Participant own) => IsSingle && own.Roster.Count == 1 ? own.Roster[0].Id : null;

    /// <summary>
    /// Sync from the source. Teams are matched by name, players by name within their team.
    /// <list type="bullet">
    /// <item>Lists hidden: rosters stay as last seen (lists can be closed and reopened), new teams are added empty.</item>
    /// <item>Same list as before: the player keeps its id – ratings and notes stay.</item>
    /// <item>Different list: the player gets a new id, so for opposing teams ratings and notes of the old list no
    ///   longer apply, and <see cref="Player.ListChangedAt"/> tells them to rate again. The player's own team keeps
    ///   everything: it follows <see cref="Player.FormerIds"/>.</item>
    /// <item>Lists visible: empty teams that are no longer delivered are removed.</item>
    /// </list>
    /// </summary>
    public void Update(string name, DateOnly? startDate, DateOnly? endDate, bool listsVisible,
        IReadOnlyList<Lineup> lineups, DateTimeOffset now)
    {
        Name = name;
        StartDate = startDate;
        EndDate = endDate;
        ListsVisible = listsVisible;
        LastSyncedAt = now;

        if (listsVisible)
            _participants.RemoveAll(p => p.Roster.Count == 0 && lineups.All(l => l.Name != p.Name));

        foreach (var (participantName, roster, leftOut) in lineups)
        {
            EnsureRosterSize(roster);
            var existing = _participants.FirstOrDefault(p => p.Name == participantName);
            if (existing is null)
            {
                var joined = listsVisible
                    ? new Participant(ParticipantId.New(), participantName, roster, leftOut)
                    : new Participant(ParticipantId.New(), participantName, []);
                GiveSlug(joined);
                _participants.Add(joined);
                continue;
            }
            if (!listsVisible) continue; // keep the last seen lists

            var merged = roster.Select(p => existing.Roster.FirstOrDefault(o => o.Name == p.Name && o.IsDummy == p.IsDummy) switch
            {
                null => p,
                var old when ArmyList.Same(old.ListText, p.ListText) =>
                    p with { Id = old.Id, ListChangedAt = old.ListChangedAt, FormerIds = old.FormerIds },
                var old => p with { Id = PlayerId.New(), ListChangedAt = now, FormerIds = [.. old.FormerIds ?? [], old.Id] },
            }).ToList();
            existing.ReplaceRoster(merged, leftOut);
        }
        TeamSize = NominalSize() ?? TeamSize;
    }

    /// <summary>Old signature for re-imports without visibility info (demo source).</summary>
    public void Update(string name, DateOnly? startDate, IReadOnlyList<Lineup> lineups) =>
        Update(name, startDate, EndDate, true, lineups, DateTimeOffset.UtcNow);

    private TeamSize? NominalSize()
    {
        var largest = _participants.Select(p => p.Roster.Count).DefaultIfEmpty(0).Max();
        return !IsSingle && largest >= Tournaments.TeamSize.Min ? new TeamSize(largest) : null;
    }

    private void EnsureRosterSize(IReadOnlyList<Player> roster)
    {
        var max = IsSingle ? 1 : Tournaments.TeamSize.Max;
        if (roster.Count > max)
            throw new DomainException($"A roster can have at most {max} players, has {roster.Count}.");
    }
}

/// <summary>Army list text helpers.</summary>
public static partial class ArmyList
{
    /// <summary>
    /// Same units: whitespace, everything before the first line starting with points, totals and the
    /// "Created with newrecruit.eu vX" footer do not count.
    /// </summary>
    public static bool Same(string a, string b) => Normalize(a) == Normalize(b);

    public static string Normalize(string text)
    {
        var lines = text.Replace("\r", "").Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !TotalLine().IsMatch(l) &&
                        !l.StartsWith("Created with", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var firstUnit = lines.FindIndex(l => UnitLine().IsMatch(l));
        return string.Join('\n', lines.Skip(Math.Max(firstUnit, 0)));
    }

    [GeneratedRegex(@"^(\d{2,4}\s*[-–—]\s*\S|\d{3,4}\s+\p{L})")]
    private static partial Regex UnitLine();

    [GeneratedRegex(@"^(total\s*:?\s*)?\d[\d .,]*(pts?|points|p)?\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex TotalLine();
}
