namespace ProPair.Contracts;

/// <param name="Accuracy">0–100.</param>
/// <param name="Exact">Percent predicted exactly.</param>
/// <param name="WithinOne">Percent off by at most one level.</param>
/// <param name="Bias">Predicted minus result in levels of the default scale: positive = optimist.</param>
/// <param name="Baseline">The accuracy of somebody who says the neutral level everywhere.</param>
/// <param name="Tendency">"Balanced", "Optimist" or "Pessimist".</param>
public sealed record AccuracyStatsDto(int Games, decimal Accuracy, decimal Exact, decimal WithinOne, decimal Bias,
    decimal Baseline, string Tendency);

/// <param name="Provisional">Too few games to rank them.</param>
public sealed record RaterAccuracyDto(string Author, AccuracyStatsDto Stats, bool Provisional);

/// <summary>How many games had this prediction and this result.</summary>
public sealed record CloudCellDto(RatingLevelDto Predicted, RatingLevelDto Actual, int Games);

/// <summary>What a prediction meant: the average result of the games rated with it.</summary>
public sealed record CalibrationRowDto(RatingLevelDto Predicted, int Games, decimal MeanActualScore, RatingLevelDto MeanActual);

public sealed record AccuracyGameDto(
    int? Round, string OwnName, string OwnArmyId, string OpponentTeam, string OpponentName, string OpponentArmyId,
    string Author, RatingLevelDto Predicted, RatingLevelDto Actual, decimal OwnPoints, decimal OpponentPoints,
    int LevelDistance);

/// <param name="ResultsAvailable">False until the results of the tournament were fetched.</param>
/// <param name="Unrated">Played games nobody rated: they do not count.</param>
/// <param name="Unmatched">Reported games that could not be put into a cell.</param>
public sealed record TeamAccuracyDto(
    string TournamentName, string TeamName, bool IsSingle, bool ResultsAvailable, IReadOnlyList<RatingLevelDto> Scale,
    AccuracyStatsDto Stats, IReadOnlyList<RaterAccuracyDto> Ranking, IReadOnlyList<CloudCellDto> Cloud,
    IReadOnlyList<CalibrationRowDto> Calibration, IReadOnlyList<AccuracyGameDto> Games, int Unrated, int Unmatched);

public sealed record TournamentAccuracyDto(string TournamentName, string Slug, DateOnly? Date, bool IsSingle, AccuracyStatsDto Stats);

/// <param name="Rating">0–100, pulled towards the average while there are few games.</param>
/// <param name="Confidence">"Provisional", "Growing" or "Established".</param>
public sealed record MyAccuracyDto(
    decimal Rating, string Confidence, AccuracyStatsDto Stats, IReadOnlyList<TournamentAccuracyDto> Tournaments,
    IReadOnlyList<CalibrationRowDto> Calibration, IReadOnlyList<RatingLevelDto> Scale);
