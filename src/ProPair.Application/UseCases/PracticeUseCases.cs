using ProPair.Domain.Common;
using ProPair.Domain.Matrices;
using ProPair.Domain.Pairing;
using ProPair.Domain.Pairing.Practice;
using ProPair.Domain.Ratings;
using ProPair.Domain.Tournaments;
using ProPair.Domain.Users;
using ProPair.Application.Ports;

namespace ProPair.Application.UseCases;

/// <summary>A fully rated matrix of one of the user's teams – something to practise on.</summary>
public sealed record PracticeMatrixEntry(Tournament Tournament, Participant Own, Participant Opponent);

/// <summary>Fully rated matrices across the user's teams, soonest tournament first.</summary>
public sealed class ListPracticeMatrices(
    IPreparationRepository preparations, ITournamentRepository tournaments, IMatrixRepository matrices)
{
    public async Task<IReadOnlyList<PracticeMatrixEntry>> ExecuteAsync(User user, CancellationToken ct = default)
    {
        var entries = new List<PracticeMatrixEntry>();
        foreach (var preparation in await preparations.ListByMemberAsync(user.Id, ct))
        {
            var tournament = await tournaments.GetAsync(preparation.TournamentId, ct);
            var own = tournament?.Participants.FirstOrDefault(p => p.Id == preparation.OwnParticipantId);
            if (own is null) continue;
            var byOpponent = (await matrices.ListAsync(preparation.Id, ct)).ToDictionary(m => m.OpponentParticipantId);
            foreach (var opponent in tournament!.Participants)
                if (opponent.Id != own.Id && byOpponent.TryGetValue(opponent.Id, out var matrix) && IsComplete(matrix, own, opponent))
                    entries.Add(new PracticeMatrixEntry(tournament, own, opponent));
        }
        return entries.OrderBy(e => e.Tournament.StartDate ?? DateOnly.MaxValue)
            .ThenBy(e => e.Tournament.Name).ThenBy(e => e.Own.Name).ToList();
    }

    private static bool IsComplete(Matrix matrix, Participant own, Participant opponent) =>
        own.Roster.Count == opponent.Roster.Count && own.Roster.Count >= 3 &&
        own.Roster.All(o => opponent.Roster.All(p => matrix.RatingAt(new CellKey(o.Id, p.Id)) is not null));
}

/// <summary>A practice pairing as far as it is played, and its result once finished.</summary>
/// <param name="Ours">Our matrix as level indices (0 = best level of <paramref name="Scale"/>).</param>
/// <param name="Theirs">The opponent's view of the same games, as level indices from our side.</param>
public sealed record PracticeView(string Title, int Seed, Participant Own, Participant Opponent, RatingScale Scale,
    int[,] Ours, int[,] Theirs, PairingState State, IReadOnlyList<PracticeStep> Steps, PracticeResult? Result);

/// <summary>
/// Plays a practice pairing: our picks so far are replayed against the computer opponent (stateless – the client
/// keeps the picks). The seed decides how the opponent misjudges the matrix (and, for random practice, the matrix).
/// </summary>
public sealed class PlayPractice(GetMatrix getMatrix)
{
    public PracticeView Random(int seed, IReadOnlyList<IReadOnlyList<PlayerId>> picks)
    {
        var (own, opponent) = PracticeTeams.Create(seed);
        var scale = PracticeTeams.Scale;
        var rnd = new Random(seed);
        var ours = PracticeMatrix.Random(own.Roster.Count, scale.Levels.Count, rnd);
        return Play("Random practice", seed, own, opponent, scale, ours, rnd, picks);
    }

    public async Task<PracticeView> FromMatrixAsync(PreparationRef at, string opponentSlug, int seed,
        IReadOnlyList<IReadOnlyList<PlayerId>> picks, CancellationToken ct = default)
    {
        var view = await getMatrix.ExecuteAsync(at, opponentSlug, ct);
        if (view.Own.Roster.Count != view.Opponent.Roster.Count || view.Own.Roster.Count < 3)
            throw new DomainException("Both teams need the same number of players (at least 3).");
        var scale = view.Preparation.RatingScale;
        var neutral = scale.Levels.Select((l, i) => (l, i)).MinBy(x => Math.Abs(x.l.Score)).i; // unrated counts as 0
        var ours = new int[view.Own.Roster.Count, view.Opponent.Roster.Count];
        for (var i = 0; i < view.Own.Roster.Count; i++)
        for (var j = 0; j < view.Opponent.Roster.Count; j++)
        {
            var key = view.Matrix.RatingAt(new CellKey(view.Own.Roster[i].Id, view.Opponent.Roster[j].Id));
            var index = key is null ? -1 : scale.Levels.ToList().FindIndex(l => l.Key == key);
            ours[i, j] = index < 0 ? neutral : index;
        }
        return Play($"Practice vs {view.Opponent.Name}", seed, view.Own, view.Opponent, scale, ours, new Random(seed), picks);
    }

    private static PracticeView Play(string title, int seed, Participant own, Participant opponent, RatingScale scale,
        int[,] ours, Random rnd, IReadOnlyList<IReadOnlyList<PlayerId>> picks)
    {
        var theirs = PracticeMatrix.AsSeenByOpponent(ours, scale.Levels.Count, PracticeMatrix.DefaultNoise, rnd);
        var ownIds = own.Roster.Select(p => p.Id).ToList();
        var oppIds = opponent.Roster.Select(p => p.Id).ToList();
        double Score(int level) => (double)scale.Levels[level].Score;
        var game = new PracticeGame(ownIds, oppIds,
            (o, p) => Score(ours[ownIds.IndexOf(o), oppIds.IndexOf(p)]),
            (p, o) => -Score(theirs[ownIds.IndexOf(o), oppIds.IndexOf(p)]));

        var (state, steps) = game.Replay(picks);
        var result = state.Step == PairingStep.Done ? game.Evaluate(picks) : null;
        return new PracticeView(title, seed, own, opponent, scale, ours, theirs, state, steps, result);
    }
}
