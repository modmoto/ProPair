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
/// <item>the state and an outbox of moves live in the browser; they are sent whenever the network is there,</item>
/// <item>recommendations run on the device with the shared domain advisor, fed by round values the backend
///   precomputed (the expensive part) – loaded once in the background and cached.</item>
/// </list>
/// One captain enters the pairing, so the device's move list simply replaces the stored one. That only holds if the
/// lists arrive in order: never more than one save of a matchup is under way.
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
    private static readonly Dictionary<string, Outbox> Outboxes = [];
    private Timer? _retry;
    private bool _hintsShown;   // recommendations were on screen during this pairing – saved with the moves

    public PairingDto View { get; private set; } = default!;
    public SyncStatus Status { get; private set; } = SyncStatus.Saved;
    public event Action? Changed;

    /// <summary>Why the server no longer takes our moves (access lost); null as long as it does.</summary>
    public ApiException? Refusal { get; private set; }

    /// <summary>What of one matchup has not reached the server yet. Shared by every visit of its page, so a save still
    /// under way from the visit before is waited for as well.</summary>
    private sealed class Outbox
    {
        public readonly SemaphoreSlim Sending = new(1, 1);
        public SyncMovesRequest? Unsent; // a new object with every change
    }

    private Outbox Box => Outboxes.TryGetValue(Key("outbox"), out var box) ? box : Outboxes[Key("outbox")] = new();

    /// <summary>By page, not by token: another link to the same preparation finds the same copy.</summary>
    private string Key(string what) => Key(at, opponent, what);

    private static string Key(PrepAddress at, string opponent, string what) =>
        $"pairing.{at.Tournament}.{at.Team}.{opponent}.{what}";

    /// <summary>Drops the device's copy of one matchup, unsent moves included.</summary>
    public static async Task ForgetAsync(Preferences store, PrepAddress at, string opponent)
    {
        if (Outboxes.TryGetValue(Key(at, opponent, "outbox"), out var box)) box.Unsent = null;
        foreach (var what in new[] { "base", "outbox", "hints" })
            await store.RemoveAsync(Key(at, opponent, what));
    }

    // ---------- loading ----------

    /// <summary>Server first; without network the last cached copy plus the local outbox.</summary>
    public async Task<bool> LoadAsync()
    {
        var outbox = Box.Unsent?.Moves ?? await ReadAsync<List<PairingMoveDto>>(Key("outbox"));
        _hintsShown = await store.GetStringAsync(Key("hints")) is not null;
        try
        {
            var cached = await ReadAsync<PairingDto>(Key("base"));
            _base = await api.GetPairingAsync(at, opponent, null);
            // another copy of the team behind the same page: its unsent moves are not ours to send
            if (cached is not null && cached.PreparationId != _base.PreparationId)
            {
                await ForgetAsync(store, at, opponent);
                (outbox, _hintsShown) = (null, false);
            }

            await WriteAsync(Key("base"), _base);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ApiException { IsNoAccess: false })
        {
            _base = await ReadAsync<PairingDto>(Key("base"))
                    ?? throw new ApiException("No connection and no data on this device yet.");
            Status = SyncStatus.Offline;
        }

        _moves = outbox?.ToList() ?? _base.Moves.ToList();
        Rebuild();
        if (outbox is not null) // unsent moves from last time
        {
            Status = SyncStatus.Pending;
            Box.Unsent ??= new(_moves.ToList(), _hintsShown);
            _ = SyncAsync();
        }

        return true;
    }

    /// <summary>Read-only viewers: pick up what the captain entered (call now and then).</summary>
    public async Task RefreshAsync()
    {
        if (Status == SyncStatus.Pending) return;
        try
        {
            _base = await api.GetPairingAsync(at, opponent, null);
            await WriteAsync(Key("base"), _base);
            _moves = _base.Moves.ToList();
            Rebuild();
            Status = SyncStatus.Saved;
            Changed?.Invoke();
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            Status = SyncStatus.Offline;
        }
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
        if (Box.Unsent is { Moves.Count: > 0 } unsent) Box.Unsent = unsent with { HintsShown = true };
        await store.SetStringAsync(Key("hints"), "1");
    }

    private async Task QueueAsync()
    {
        if (_moves.Count == 0) // everything taken back: the next pairing starts fresh
        {
            _hintsShown = false;
            await store.RemoveAsync(Key("hints"));
        }
        Status = SyncStatus.Pending;
        Box.Unsent = new(_moves.ToList(), _hintsShown);
        await WriteAsync(Key("outbox"), _moves);
        _ = SyncAsync();
    }

    /// <summary>
    /// Sends the move list if there is network; otherwise retries later, until the server refuses us. Never blocks the
    /// pairing. A call during a save waits for it; the save takes the newer list along.
    /// </summary>
    private async Task SyncAsync()
    {
        if (View.IsGuest || Refusal is not null) return;
        var box = Box;
        await box.Sending.WaitAsync();
        try
        {
            while (box.Unsent is { } unsent)
            {
                var saved = await api.SyncMovesAsync(at, opponent, unsent.Moves, unsent.HintsShown);
                _base = saved with { Moves = unsent.Moves };
                await WriteAsync(Key("base"), _base);
                if (!ReferenceEquals(box.Unsent, unsent)) continue; // changed meanwhile: send the newer list
                box.Unsent = null;
                await store.RemoveAsync(Key("outbox"));
            }

            Status = SyncStatus.Saved;
            StopRetrying();
        }
        catch (ApiException e) when (e.IsNoAccess || e.IsMembersOnly)
        {
            Refusal = e; // asking again would not change the answer
            StopRetrying();
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            Status = SyncStatus.Pending;
            _retry ??= new Timer(_ => { StopRetrying(); _ = SyncAsync(); }, null, RetryMillis, Timeout.Infinite);
        }
        finally { box.Sending.Release(); }
        Changed?.Invoke();
    }

    private void StopRetrying()
    {
        _retry?.Dispose();
        _retry = null;
    }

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

public enum SyncStatus { Saved, Pending, Offline }
