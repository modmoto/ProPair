using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>
/// One matrix of a preparation: loading and changing it. A change keeps the source it was made with, so it never
/// moves to the next opponent while queued.
/// </summary>
public sealed class MatrixSource(ProPairApi api, PrepAddress at, string opponent)
{
    public Task<MatrixDto> LoadAsync() => api.GetMatrixAsync(at, opponent);
    public Task SetRatingAsync(SetRatingRequest request) => api.SetRatingAsync(at, opponent, request);
    public Task SetCellNoteAsync(Guid own, Guid them, SetNoteRequest request) =>
        api.SetCellNoteAsync(at, opponent, own, them, request);
    public Task SetPlayerNoteAsync(Guid playerId, SetNoteRequest request) => api.SetPlayerNoteAsync(at, playerId, request);
    public Task SetListMarkAsync(Guid playerId, int lineIndex, SetListMarkRequest request) =>
        api.SetListMarkAsync(at, playerId, lineIndex, request);
    public Task SaveCombatAsync(Guid playerId, SaveCombatRequest request) => api.SaveCombatAsync(at, playerId, request);
    public Task RemoveCombatAsync(Guid playerId, Guid id) => api.RemoveCombatAsync(at, playerId, id);
    public Task<IReadOnlyList<RatingChangeDto>> GetHistoryAsync(Guid own, Guid them) =>
        api.GetCellHistoryAsync(at, opponent, own, them);
}
