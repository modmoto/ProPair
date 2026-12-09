using ProPair.Application.UseCases;
using ProPair.Contracts;
using ProPair.Domain.Accuracy;
using ProPair.Domain.Ratings;

namespace ProPair.Adapters.Rest;

internal static class AccuracyMapping
{
    public static AccuracyStatsDto ToDto(this AccuracyStats s) =>
        new(s.Games, s.Accuracy, s.Exact, s.WithinOne, s.Bias, s.Baseline, s.Tendency.ToString());

    private static RatingLevelDto ToDto(this RatingLevel l) => new(l.Key, l.Label, l.Color, l.Score);

    private static RatingLevelDto Nearest(RatingScale scale, decimal score) =>
        scale.Levels.MinBy(l => Math.Abs(l.Score - score))!.ToDto();

    private static CalibrationRowDto ToDto(this CalibrationRow r, RatingScale scale) =>
        new(r.Predicted.ToDto(), r.Games, r.MeanActualScore, Nearest(scale, r.MeanActualScore));

    public static TeamAccuracyDto ToDto(this TeamAccuracy t)
    {
        var scale = t.Preparation.RatingScale;
        return new TeamAccuracyDto(t.Tournament.Name, t.Own.Name, t.Tournament.IsSingle, t.ResultsAvailable,
            scale.ToDto(), t.Stats.ToDto(),
            t.Ranking.Select(r => new RaterAccuracyDto(r.Author, r.Stats.ToDto(), r.Provisional)).ToList(),
            t.Cloud.Select(c => new CloudCellDto(c.Predicted.ToDto(), c.Actual.ToDto(), c.Games)).ToList(),
            t.Calibration.Select(c => c.ToDto(scale)).ToList(),
            t.Games
                .OrderBy(g => g.Round ?? int.MaxValue).ThenBy(g => g.Own.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => new AccuracyGameDto(g.Round, g.Own.Name, g.Own.ArmyId, g.OpponentTeam.Name, g.Opponent.Name,
                    g.Opponent.ArmyId, g.Author, g.Rated.Predicted.ToDto(), g.Rated.Actual.ToDto(), g.OwnPoints,
                    g.OpponentPoints, g.Rated.LevelDistance))
                .ToList(),
            t.Unrated, t.Unmatched);
    }

    public static MyAccuracyDto ToDto(this MyAccuracy m)
    {
        var scale = RatingScale.Default;
        return new MyAccuracyDto(m.Global.Rating, m.Global.Confidence.ToString(), m.Global.Stats.ToDto(),
            m.Tournaments.Select(t => new TournamentAccuracyDto(t.Tournament.Name, t.Tournament.Slug,
                t.Tournament.StartDate, t.Tournament.IsSingle, t.Stats.ToDto())).ToList(),
            m.Calibration.Select(c => c.ToDto(scale)).ToList(), scale.ToDto());
    }
}
