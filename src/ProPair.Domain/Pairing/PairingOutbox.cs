namespace ProPair.Domain.Pairing;

/// <summary>A device's whole move list that the server has not confirmed yet.</summary>
/// <param name="HintsShown">Recommendations were on screen while the moves were entered.</param>
/// <param name="Number">Counts the changes on the device: entries with the same number are the same one.</param>
public sealed record OutboxEntry<TMove>(IReadOnlyList<TMove> Moves, bool HintsShown, int Number);

/// <summary>What an outbox keeps across restarts of the app.</summary>
/// <param name="Revision">The revision of the stored pairing the device's moves build on.</param>
/// <param name="Newest">Entered last and not confirmed; null: everything is saved.</param>
/// <param name="Sent">Sent, the answer is still missing.</param>
public sealed record OutboxState<TMove>(int Revision = 0, OutboxEntry<TMove>? Newest = null, OutboxEntry<TMove>? Sent = null);

/// <summary>One save: the whole list and the revision it builds on.</summary>
public sealed record PendingSave<TMove>(IReadOnlyList<TMove> Moves, int BasedOn, bool HintsShown);

/// <summary>
/// What one device has entered in a live pairing and still has to save, one save at a time. The other end of
/// <see cref="PairingSession.TryReplaceMoves"/>:
/// <list type="bullet">
/// <item>the device's own saves build on each other – each one on the revision the one before led to,</item>
/// <item>a save without an answer is sent again as it was before anything newer: if it did arrive, the server holds
/// exactly this list and confirms it, so a lost answer never looks like somebody else's change,</item>
/// <item>after a refusal nothing is sent until the user chose: their pairing (<see cref="Drop"/>) or ours
/// (<see cref="Overwrite"/>).</item>
/// </list>
/// </summary>
public sealed class PairingOutbox<TMove>(OutboxState<TMove>? kept = null)
{
    public OutboxState<TMove> State { get; private set; } = kept ?? new();

    /// <summary>Somebody else changed the pairing: waiting for the user's choice. Not kept – sending again tells.</summary>
    public bool IsRefused { get; private set; }

    public int Revision => State.Revision;
    public bool HasUnsent => State.Newest is not null;

    /// <summary>The device's list as entered last, as long as the server has not confirmed it.</summary>
    public IReadOnlyList<TMove>? Unsent => State.Newest?.Moves;

    /// <summary>The device loaded the pairing: with nothing left to save, the next change builds on what it shows.</summary>
    public void Seen(int revision)
    {
        if (!HasUnsent) State = new(revision);
    }

    public void Enter(IReadOnlyList<TMove> moves, bool hintsShown) =>
        State = State with { Newest = new(moves, hintsShown, (State.Newest?.Number ?? 0) + 1) };

    /// <summary>Recommendations came on screen while a list was still waiting: it takes that along.</summary>
    public void NoteHintsShown()
    {
        if (State.Newest is { Moves.Count: > 0, HintsShown: false } newest) Enter(newest.Moves, true);
    }

    /// <summary>What to send now; null: nothing, or the user has to choose first.</summary>
    public PendingSave<TMove>? Next()
    {
        if (IsRefused || State.Newest is null) return null;
        var sent = State.Sent ?? State.Newest;
        State = State with { Sent = sent };
        return new(sent.Moves, State.Revision, sent.HintsShown);
    }

    /// <summary>The server holds what was sent, as <paramref name="revision"/>.</summary>
    public void Confirmed(int revision) =>
        State = new(revision, State.Newest?.Number == State.Sent?.Number ? null : State.Newest);

    /// <summary>The server answered and did not take it: the newest list goes next.</summary>
    public void NotTaken() => State = State with { Sent = null };

    /// <summary>The pairing was changed meanwhile.</summary>
    public void Refused()
    {
        IsRefused = true;
        NotTaken();
    }

    /// <summary>The user keeps their own list: it is sent on top of the revision they have seen.</summary>
    public void Overwrite(int revision)
    {
        IsRefused = false;
        State = State with { Revision = revision, Sent = null };
    }

    /// <summary>The user takes the stored pairing: our unsent moves are gone.</summary>
    public void Drop(int revision)
    {
        IsRefused = false;
        State = new(revision);
    }
}
