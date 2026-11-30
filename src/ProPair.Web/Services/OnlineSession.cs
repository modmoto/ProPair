using System.Text.Json;
using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>The calls one side of an online pairing makes: the inviting and the invited team use different ones.</summary>
/// <param name="Open">Creates or joins: everything about the pairing.</param>
public sealed record OnlineCalls(
    Func<Task<OnlineDto>> Open, Func<Task<OnlineStateDto>> Poll, Func<LockInRequest, Task<OnlineStateDto>> LockIn);

/// <summary>
/// This device's side of an online pairing. The server decides what may be picked and when a step is revealed; here
/// is only what is tapped but not locked in yet, and the polling.
/// </summary>
public sealed class OnlineSession(OnlineCalls calls) : IDisposable
{
    /// <summary>Key of the text for a move that could not be sent (LockInBar translates it).</summary>
    public const string NotSentKey = "No connection – not sent. Try again.";

    private const int PollMillis = 1500;

    private readonly CancellationTokenSource _stop = new();
    private List<Guid> _selection = [];
    private int _sent;   // locks sent: a poll that started before one is outdated

    public OnlineSetupDto Setup { get; private set; } = default!;
    public OnlineStateDto State { get; private set; } = default!;

    /// <summary>The seat key the server gave the invited team.</summary>
    public string? SeatKey { get; private set; }

    /// <summary>The revealed steps projected onto what the pages render (names, step, remaining players).</summary>
    public PairingDto View { get; private set; } = default!;

    /// <summary>False while this device cannot reach the server.</summary>
    public bool Reachable { get; private set; } = true;

    /// <summary>The link or seat is no longer valid.</summary>
    public bool Gone { get; private set; }

    public bool Sending { get; private set; }
    public string? Error { get; private set; }

    /// <summary>Recommendations were on screen – sent along with the picks.</summary>
    public bool HintsShown { get; set; }

    public event Action? Changed;

    public async Task OpenAsync()
    {
        var opened = await calls.Open();
        Setup = opened.Setup;
        SeatKey = opened.SeatKey;
        Apply(opened.State);
    }

    /// <summary>Asks for news until disposed.</summary>
    public async Task PollAsync()
    {
        while (!_stop.IsCancellationRequested && !Gone)
        {
            try { await Task.Delay(PollMillis, _stop.Token); }
            catch (TaskCanceledException) { return; }
            await RefreshAsync();
        }
    }

    public async Task RefreshAsync()
    {
        var sent = _sent;
        try
        {
            var state = await calls.Poll();
            if (sent != _sent || _stop.IsCancellationRequested) return;
            if (state.Run != State.Run) // started over, perhaps with new rosters
            {
                var opened = await calls.Open();
                Setup = opened.Setup;
                state = opened.State;
            }
            var back = !Reachable;
            Reachable = true;
            if (Apply(state) || back) Changed?.Invoke();
        }
        catch (ApiException e) when (e.IsNoAccess)
        {
            Gone = true;
            Error = e.Message;
            Changed?.Invoke();
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or TaskCanceledException)
        {
            if (!Reachable) return;
            Reachable = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Takes over a state from the server; true if anything differs.</summary>
    public bool Apply(OnlineStateDto state)
    {
        if (State is not null && JsonSerializer.Serialize(State) == JsonSerializer.Serialize(state)) return false;
        var moved = State is null || State.Run != state.Run || State.Moves.Count != state.Moves.Count;
        State = state;
        if (moved)
        {
            _selection = [];
            Error = null;
            View = PairingProjection.Apply(Blank(Setup), state.Moves).View;
        }
        return true;
    }

    /// <summary>The pairing without any matrix.</summary>
    public static PairingDto Blank(OnlineSetupDto s) => new(s.TournamentName, true, s.Own, s.Opponent, [], [], "defenders", 1,
        [], [], null, null, [], [], [], 0, null, 0, 0, [], TournamentSlug: s.TournamentSlug);

    // ---------- picking ----------

    /// <summary>What this side has locked in, otherwise what is tapped.</summary>
    public IReadOnlyList<Guid> Picks => State.Locked ?? _selection;

    public bool CanSelect(Guid id) => !Sending && !Gone && State.Choosable.Contains(id);
    public bool CanLockIn => !Sending && !Gone && State.ChooseCount > 0 && _selection.Count == State.ChooseCount;

    /// <summary>Taps a player: selects, deselects, or – with enough selected – replaces the oldest one.</summary>
    public void Toggle(Guid id)
    {
        if (!CanSelect(id)) return;
        if (!_selection.Remove(id)) _selection.Add(id);
        if (_selection.Count > State.ChooseCount) _selection.RemoveAt(0);
        Changed?.Invoke();
    }

    /// <summary>Selects exactly these, e.g. a recommendation.</summary>
    public void Select(IReadOnlyList<Guid> ids)
    {
        if (ids.Count != State.ChooseCount || !ids.All(CanSelect)) return;
        _selection = ids.ToList();
        Changed?.Invoke();
    }

    public async Task LockInAsync()
    {
        if (!CanLockIn) return;
        var request = new LockInRequest(State.Run, State.Moves.Count, _selection.ToList(), HintsShown);
        await SendAsync(() => calls.LockIn(request));
    }

    /// <summary>A change of the pairing; its answer is the new state.</summary>
    public async Task SendAsync(Func<Task<OnlineStateDto>> call)
    {
        Sending = true;
        Error = null;
        _sent++;
        Changed?.Invoke();
        try
        {
            var state = await call();
            _sent++;
            Reachable = true;
            Sending = false;
            if (state.Run != State.Run) await RefreshAsync();
            else Apply(state);
        }
        catch (ApiException e) { Error = e.Message; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Error = NotSentKey; // the page shows it in the language of the user
        }
        finally
        {
            Sending = false;
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
