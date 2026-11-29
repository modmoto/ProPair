using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>Where a matrix comes from and where changes to it go.</summary>
public interface IMatrixSource
{
    Task<MatrixDto> LoadAsync();
    Task SetRatingAsync(SetRatingRequest request);
    Task SetCellNoteAsync(Guid own, Guid opponent, SetNoteRequest request);
    Task SetPlayerNoteAsync(Guid playerId, SetNoteRequest request);
    Task SetListMarkAsync(Guid playerId, int lineIndex, SetListMarkRequest request);
    Task<IReadOnlyList<RatingChangeDto>> GetHistoryAsync(Guid own, Guid opponent);
}

/// <summary>A matrix of a preparation, stored by the backend.</summary>
public sealed class ApiMatrixSource(ProPairApi api, PrepAddress at, string opponent) : IMatrixSource
{
    public Task<MatrixDto> LoadAsync() => api.GetMatrixAsync(at, opponent);
    public Task SetRatingAsync(SetRatingRequest request) => api.SetRatingAsync(at, opponent, request);
    public Task SetCellNoteAsync(Guid own, Guid them, SetNoteRequest request) =>
        api.SetCellNoteAsync(at, opponent, own, them, request);
    public Task SetPlayerNoteAsync(Guid playerId, SetNoteRequest request) => api.SetPlayerNoteAsync(at, playerId, request);
    public Task SetListMarkAsync(Guid playerId, int lineIndex, SetListMarkRequest request) =>
        api.SetListMarkAsync(at, playerId, lineIndex, request);
    public Task<IReadOnlyList<RatingChangeDto>> GetHistoryAsync(Guid own, Guid them) =>
        api.GetCellHistoryAsync(at, opponent, own, them);
}

/// <summary>The demo: loaded once, then everything stays in memory until the page is left.</summary>
public sealed class DemoMatrixSource(ProPairApi api) : IMatrixSource
{
    private MatrixDto? _matrix;
    private readonly Dictionary<(Guid, Guid), List<RatingChangeDto>> _history = [];

    public async Task<MatrixDto> LoadAsync() => _matrix ??= await api.GetDemoMatrixAsync();

    public Task SetRatingAsync(SetRatingRequest r)
    {
        var old = _matrix!.Cells.FirstOrDefault(c => c.OwnPlayerId == r.OwnPlayerId && c.OpponentPlayerId == r.OpponentPlayerId);
        var cells = _matrix.Cells.Where(c => c != old).ToList();
        if (r.LevelKey is not null) cells.Add(new CellDto(r.OwnPlayerId, r.OpponentPlayerId, r.LevelKey));
        _matrix = _matrix with { Cells = cells };

        var key = (r.OwnPlayerId, r.OpponentPlayerId);
        if (!_history.TryGetValue(key, out var changes)) _history[key] = changes = [];
        changes.Add(new RatingChangeDto(old?.LevelKey, r.LevelKey, r.Author, DateTimeOffset.Now));
        return Task.CompletedTask;
    }

    public Task SetCellNoteAsync(Guid own, Guid opponent, SetNoteRequest r)
    {
        var notes = _matrix!.CellNotes.Where(n => n.OwnPlayerId != own || n.OpponentPlayerId != opponent).ToList();
        if (Note(r) is { } note) notes.Add(new CellNoteDto(own, opponent, note));
        _matrix = _matrix with { CellNotes = notes };
        return Task.CompletedTask;
    }

    public Task SetPlayerNoteAsync(Guid playerId, SetNoteRequest r)
    {
        var notes = _matrix!.PlayerNotes.Where(n => n.PlayerId != playerId).ToList();
        if (Note(r) is { } note) notes.Add(new PlayerNoteDto(playerId, note));
        _matrix = _matrix with { PlayerNotes = notes };
        return Task.CompletedTask;
    }

    public Task SetListMarkAsync(Guid playerId, int lineIndex, SetListMarkRequest r)
    {
        var marks = _matrix!.ListMarks.Where(m => m.PlayerId != playerId || m.LineIndex != lineIndex).ToList();
        if (r.Color is not null)
            marks.Add(new ListMarkDto(playerId, lineIndex, r.Color, r.Note, r.Author, DateTimeOffset.Now));
        _matrix = _matrix with { ListMarks = marks };
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RatingChangeDto>> GetHistoryAsync(Guid own, Guid opponent) =>
        Task.FromResult<IReadOnlyList<RatingChangeDto>>(_history.GetValueOrDefault((own, opponent))?.ToList() ?? []);

    private static NoteDto? Note(SetNoteRequest r) =>
        string.IsNullOrWhiteSpace(r.Text) ? null : new NoteDto(r.Text.Trim(), r.Author, DateTimeOffset.Now);
}
