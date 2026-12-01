using System.Text.Json;
using ProPair.Contracts;
using ProPair.Domain.Common;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Advice;

namespace ProPair.Web.Services;

/// <summary>
/// Local-first pairing for one matchup. The device works without network:
/// <list type="bullet">
/// <item>moves are applied with the shared domain rules (<see cref="PairingState"/>) – no logic in the UI,</item>
/// <item>the state and an outbox of moves (<see cref="PairingOutbox{TMove}"/>) live in the browser; they are sent
///   whenever the network is there,</item>
/// <item>recommendations run on the device with the shared domain advisor, fed by round values the backend
///   precomputed (the expensive part) – loaded once in the background and cached.</item>
/// </list>
/// The device sends its whole move list with the revision it built on, never more than one save of a matchup at a time.
/// Whoever saves first wins: a refused save waits as a <see cref="Conflict"/> until the user chose.
/// </summary>
public sealed class LocalPairing(ProPairApi api, Preferences store, PrepAddress at, string opponent)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int RetryMillis = 10_000;

    private PairingDto _base = default!;       // last known server data (rosters, cells, scale, …)
    private List<PairingMoveDto> _moves = [];
    private PairingState _state = default!;
    private readonly Dictionary<string, (string Key, IPairingAdviceSession Session)> _sessions = [];   // per mode
    private readonly Dictionary<string, PairingAdviceDto?> _adviceCache = [];                         // per mode + state
    private static readonly Dictionary<string, Matchup> Matchups = [];
    private bool _hintsShown;   // recommendations were on screen during this pairing – saved with the moves
    private bool _offline;      // showing the device's copy, the server has not answered since

    public PairingDto View { get; private set; } = default!;
    public event Action? Changed;

    public SyncStatus Status =>
        Shared.Theirs is not null ? SyncStatus.Conflict
        : Shared.Outbox.HasUnsent ? SyncStatus.Pending
        : _offline ? SyncStatus.Offline
        : SyncStatus.Saved;

    /// <summary>Why the server no longer takes our moves (access lost); null as long as it does.</summary>
    public ApiException? Refusal { get; private set; }

    /// <summary>Our save was refused because the pairing was changed meanwhile: the user has to choose.</summary>
    public PairingConflict? Conflict =>
        Shared.Theirs is { } theirs ? new(theirs, Replayed(theirs, Shared.Outbox.Unsent ?? [])) : null;

    /// <summary>What the visits of one matchup's page share: a save under way from the visit before is waited for,
    /// and what it brings reaches the page that is open now.</summary>
    private sealed class Matchup
    {
        public readonly SemaphoreSlim Sending = new(1, 1);
        public PairingOutbox<PairingMoveDto> Outbox = new();
        public bool Restored;            // the outbox was read from the browser
        public PairingDto? Theirs;       // the stored pairing our save was refused for
        public required LocalPairing Latest; // the page open now
        public Timer? Retry;
        public bool Forgotten;

        public void StopRetrying()
        {
            Retry?.Dispose();
            Retry = null;
        }
    }

    private Matchup Shared =>
        Matchups.TryGetValue(Key("outbox"), out var m) ? m : Matchups[Key("outbox")] = new() { Latest = this };

    /// <summary>By page, not by token: another link to the same preparation finds the same copy.</summary>
    private string Key(string what) => Key(at, opponent, what);

    private static string Key(PrepAddress at, string opponent, string what) =>
        $"pairing.{at.Tournament}.{at.Team}.{opponent}.{what}";

    /// <summary>Drops the device's copy of one matchup, unsent moves included.</summary>
    public static async Task ForgetAsync(Preferences store, PrepAddress at, string opponent)
    {
        if (Matchups.Remove(Key(at, opponent, "outbox"), out var forgotten))
        {
            forgotten.Forgotten = true;
            forgotten.StopRetrying();
        }

        foreach (var what in new[] { "base", "outbox", "hints" })
            await store.RemoveAsync(Key(at, opponent, what));
    }

    // ---------- loading ----------

    /// <summary>Server first; without network the last cached copy plus the local outbox.</summary>
    public async Task<bool> LoadAsync()
    {
        var kept = await ReadAsync<OutboxState<PairingMoveDto>>(Key("outbox"));
        var shared = Join(kept);
        _hintsShown = await store.GetStringAsync(Key("hints")) is not null;
        try
        {
            var cached = await ReadAsync<PairingDto>(Key("base"));
            var stored = await api.GetPairingAsync(at, opponent, null);
            // another copy of the team behind the same page: its unsent moves are not ours to send
            if (cached is not null && cached.PreparationId != stored.PreparationId)
            {
                await ForgetAsync(store, at, opponent);
                (shared, _hintsShown) = (Join(null), false);
            }
            // a save of this device came through while the answer was under way, which is therefore already old
            else if (!shared.Outbox.HasUnsent && shared.Outbox.Revision > stored.Revision)
                stored = await api.GetPairingAsync(at, opponent, null);

            _base = stored;
            await WriteAsync(Key("base"), _base);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ApiException { IsNoAccess: false })
        {
            _base = await ReadAsync<PairingDto>(Key("base"))
                    ?? throw new ApiException("No connection and no data on this device yet.");
            _offline = true;
        }

        shared.Outbox.Seen(_base.Revision);
        if (shared.Theirs is not null && !_offline) shared.Theirs = _base; // still to decide: about what is stored now
        // unsent moves from last time; if new lists make them unreadable, show what is stored and let the server decide
        var unsent = shared.Outbox.Unsent;
        _moves = unsent is not null && Replayed(_base, unsent) is not null ? unsent.ToList() : _base.Moves.ToList();
        Rebuild();
        shared.Latest = this; // loaded: this page is the one to tell from now on
        if (shared.Outbox.HasUnsent) _ = SyncAsync();
        return true;
    }

    /// <summary>What this page shares with the visits before; the first one brings the outbox kept in the browser.</summary>
    private Matchup Join(OutboxState<PairingMoveDto>? kept)
    {
        var shared = Shared;
        if (!shared.Restored) (shared.Outbox, shared.Restored) = (new(kept), true);
        return shared;
    }

    // ---------- following a pairing decided elsewhere ----------

    /// <summary>
    /// For an online pairing: the moves come from the server, this device only shows them and recommends – nothing is
    /// stored or sent from here.
    /// </summary>
    /// <param name="data">Rosters, ratings, notes and the moves so far.</param>
    public void Follow(PairingDto data)
    {
        _base = data;
        _moves = data.Moves.ToList();
        Rebuild();
    }

    public void Show(IReadOnlyList<PairingMoveDto> moves)
    {
        _moves = moves.ToList();
        Rebuild();
    }

    // ---------- moves (instant, offline) ----------

    /// <summary>Applies a move with the domain rules; throws <see cref="DomainException"/> if it is not allowed.</summary>
    public async Task ApplyAsync(PairingMoveDto move)
    {
        _state.Apply(ToDomain(move)); // validate first
        _moves.Add(move);
        Rebuild();
        await QueueAsync();
    }

    public async Task UndoAsync()
    {
        if (_moves.Count == 0) return;
        _moves.RemoveAt(_moves.Count - 1);
        Rebuild();
        await QueueAsync();
    }

    public async Task NoteHintsShownAsync()
    {
        if (_hintsShown) return;
        _hintsShown = true;
        Shared.Outbox.NoteHintsShown();
        await store.SetStringAsync(Key("hints"), "1");
        await StoreOutboxAsync(Shared);
    }

    private async Task QueueAsync()
    {
        if (_moves.Count == 0) // everything taken back: the next pairing starts fresh
        {
            _hintsShown = false;
            await store.RemoveAsync(Key("hints"));
        }

        var shared = Shared;
        shared.Outbox.Enter(_moves.ToList(), _hintsShown);
        await StoreOutboxAsync(shared);
        _ = SyncAsync();
    }

    /// <summary>
    /// Sends the move list if there is network; otherwise retries later, until the server refuses us. Never blocks the
    /// pairing. A call during a save waits for it; the save takes the newer list along.
    /// </summary>
    private async Task SyncAsync()
    {
        if (View.IsGuest || Refusal is not null) return;
        var shared = Shared;
        await shared.Sending.WaitAsync();
        try
        {
            while (!shared.Forgotten && shared.Outbox.Next() is { } save)
            {
                await StoreOutboxAsync(shared); // also what is under way: the app may be closed before the answer
                var (stored, refused) = await api.SyncMovesAsync(at, opponent,
                    new SyncMovesRequest(save.Moves, save.BasedOn, save.HintsShown));
                if (shared.Forgotten) break;
                if (refused)
                {
                    shared.Theirs = stored;
                    shared.Outbox.Refused();
                }
                else
                {
                    shared.Outbox.Confirmed(stored.Revision);
                    var page = shared.Latest;
                    page._offline = false;
                    if (!shared.Outbox.HasUnsent) await page.SavedAsync(stored);
                }

                await StoreOutboxAsync(shared);
            }

            shared.StopRetrying();
        }
        catch (ApiException e) when (e.IsNoAccess || e.IsMembersOnly)
        {
            Refusal = e; // asking again would not change the answer
            shared.Outbox.NotTaken();
            shared.StopRetrying();
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            if (e is ApiException { IsRejected: true }) shared.Outbox.NotTaken();
            if (!shared.Forgotten)
                shared.Retry ??= new Timer(_ =>
                {
                    shared.StopRetrying();
                    _ = shared.Latest.SyncAsync();
                }, null, RetryMillis, Timeout.Infinite);
        }
        finally { shared.Sending.Release(); }
        shared.Latest.Changed?.Invoke();
    }

    /// <summary>Everything is saved: the server's answer is the new copy of the device.</summary>
    private async Task SavedAsync(PairingDto stored)
    {
        var same = Same(stored.Moves, _moves);
        _base = stored;
        // the server moved our players on to their new lists
        if (!same)
        {
            _moves = stored.Moves.ToList();
            Rebuild();
        }

        await WriteAsync(Key("base"), _base);
    }

    // ---------- after a refused save ----------

    /// <summary>The user takes the stored pairing; what was not saved here is gone.</summary>
    public async Task TakeNewStateAsync()
    {
        var shared = Shared;
        if (shared.Theirs is not { } theirs) return;
        shared.Theirs = null;
        shared.Outbox.Drop(theirs.Revision);
        _base = theirs;
        _moves = theirs.Moves.ToList();
        Rebuild();
        await WriteAsync(Key("base"), _base);
        await StoreOutboxAsync(shared);
    }

    /// <summary>The user keeps their own moves: sent again on top of the stored pairing they were shown.</summary>
    public async Task OverwriteAsync()
    {
        var shared = Shared;
        if (Conflict is not { Mine: { } mine } conflict) return;
        shared.Theirs = null;
        shared.Outbox.Overwrite(conflict.Theirs.Revision);
        _base = conflict.Theirs;
        _moves = mine.Moves.ToList();
        Rebuild();
        await WriteAsync(Key("base"), _base);
        await StoreOutboxAsync(shared);
        _ = SyncAsync();
    }

    private async Task StoreOutboxAsync(Matchup shared)
    {
        if (shared.Forgotten) return;
        if (shared.Outbox.HasUnsent) await WriteAsync(Key("outbox"), shared.Outbox.State);
        else await store.RemoveAsync(Key("outbox"));
    }

    /// <summary>The moves on this pairing's rosters; null if the domain rules do not allow them there.</summary>
    private static PairingDto? Replayed(PairingDto data, IReadOnlyList<PairingMoveDto> moves)
    {
        try { return PairingProjection.Apply(data, moves).View; }
        catch (DomainException) { return null; }
    }

    private static bool Same(IReadOnlyList<PairingMoveDto> a, IReadOnlyList<PairingMoveDto> b) =>
        a.Count == b.Count && a.Zip(b).All(x => PairingProjection.Same(x.First, x.Second));

    // ---------- recommendations (on the device) ----------

    /// <summary>All modes the device can recommend in.</summary>
    public static readonly string[] Modes = ["safe", "optimal", "avoidminus"];

    /// <summary>Already computed recommendations for the current state, if any (instant, no calculation).</summary>
    public bool TryCached(string mode, out PairingAdviceDto? advice) => _adviceCache.TryGetValue(CacheKey(mode), out advice);

    /// <summary>
    /// Recommendations for the current state. Needs the precomputed round values once (loaded from the backend
    /// and cached); afterwards everything runs offline. Results are remembered per mode and state,
    /// so switching modes or going back to a state is instant.
    /// </summary>
    public async Task<PairingAdviceDto?> AdviseAsync(string mode)
    {
        if (_state.Step == PairingStep.Done) return null;
        var key = CacheKey(mode);
        if (_adviceCache.TryGetValue(key, out var cached)) return cached;

        var session = await AdviceSessionAsync(mode);
        if (session is null) return null;
        await Task.Yield(); // let the UI render the tap before the calculation
        if (_adviceCache.TryGetValue(key, out cached)) return cached; // computed meanwhile
        var advice = AdviceMapping.ToDto(session.Advise(_state), mode, View.Scale);
        _adviceCache[key] = advice;
        return advice;
    }

    /// <summary>Loads the round values of every mode (one network call each, then cached on the device).</summary>
    public async Task PreloadAsync()
    {
        foreach (var mode in Modes) await AdviceSessionAsync(mode);
    }

    private string CacheKey(string mode) =>
        $"{mode}|{CellsHash()}|{string.Join(";", _moves.Select(m => $"{m.Step}:{string.Join(",", m.Own)}:{string.Join(",", m.Opponent)}"))}";

    private async Task<IPairingAdviceSession?> AdviceSessionAsync(string mode)
    {
        var key = $"values.{mode}.{CellsHash()}";
        if (_sessions.TryGetValue(mode, out var known) && known.Key == key) return known.Session;

        var values = await ReadAsync<RoundValuesDto>(Key(key));
        if (values is null)
        {
            try
            {
                values = await api.GetRoundValuesAsync(at, opponent, mode);
                await WriteAsync(Key(key), values);
            }
            catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
            {
                return null; // offline and never loaded: pairing works, recommendations come with the network
            }
        }

        var own = View.Own.Players.Select(p => new PlayerId(p.Id)).ToList();
        var opp = View.Opponent.Players.Select(p => new PlayerId(p.Id)).ToList();
        if (!values.OwnOrder.SequenceEqual(own.Select(p => p.Value)) || !values.OpponentOrder.SequenceEqual(opp.Select(p => p.Value)))
            return null; // rosters changed – values don't fit

        var table = new RoundValues(values.Keys.Zip(values.Values).ToDictionary(kv => kv.First, kv => kv.Second));
        var session = AdviceModes.Create(AdviceModes.Parse(mode) ?? AdviceMode.Safe).Start(own, opp, Score, table);
        _sessions[mode] = (key, session);
        return session;
    }

    private double Score(PlayerId own, PlayerId opp) => AdviceMapping.Score(View, own.Value, opp.Value);

    /// <summary>Stable hash of the ratings, so cached values are dropped when the matrix changed.</summary>
    private string CellsHash()
    {
        var hash = 2166136261u;
        foreach (var c in View.Cells.OrderBy(c => c.OwnPlayerId).ThenBy(c => c.OpponentPlayerId))
        foreach (var ch in $"{c.OwnPlayerId}{c.OpponentPlayerId}{c.LevelKey};")
            hash = (hash ^ ch) * 16777619u;
        return hash.ToString("x8");
    }

    // ---------- view ----------

    private void Rebuild() => (View, _state) = PairingProjection.Apply(_base, _moves);

    private static PairingMove ToDomain(PairingMoveDto m) => PairingProjection.ToDomain(m);

    // ---------- browser storage ----------

    private async Task<T?> ReadAsync<T>(string key) where T : class
    {
        var json = await store.GetStringAsync(key);
        if (json is null) return null;
        try { return JsonSerializer.Deserialize<T>(json, Json); }
        catch (JsonException) { return null; }
    }

    private Task WriteAsync<T>(string key, T value) => store.SetStringAsync(key, JsonSerializer.Serialize(value, Json));
}

public enum SyncStatus { Saved, Pending, Offline, Conflict }

/// <summary>A save that was refused because the pairing was changed meanwhile.</summary>
/// <param name="Theirs">The stored pairing.</param>
/// <param name="Mine">Our unsaved moves on it; null if they do not fit its lists any more and cannot be saved.</param>
public sealed record PairingConflict(PairingDto Theirs, PairingDto? Mine);
