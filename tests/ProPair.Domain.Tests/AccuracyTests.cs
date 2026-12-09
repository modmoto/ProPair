using ProPair.Domain.Accuracy;
using ProPair.Domain.Common;
using ProPair.Domain.Ratings;

namespace ProPair.Domain.Tests;

public class AccuracyTests
{
    private static readonly RatingScale Scale = RatingScale.Default;

    private static RatedGame Game(string author, string predicted, string actual) =>
        RatedGame.Create(author, Scale, predicted, actual);

    [Theory]
    [InlineData(20, "plus")]
    [InlineData(14, "plus")]
    [InlineData(13, "zero-plus")]
    [InlineData(12, "zero-plus")]
    [InlineData(11, "zero")]
    [InlineData(10, "zero")]
    [InlineData(9, "zero")]
    [InlineData(8, "zero-minus")]
    [InlineData(7, "zero-minus")]
    [InlineData(6, "minus")]
    [InlineData(0, "minus")]
    public void Points_become_a_level_of_the_default_scale(int points, string expected) =>
        Assert.Equal(expected, ResultBands.LevelFor(Scale, points).Key);

    [Fact]
    public void Another_total_is_scaled_to_twenty() =>
        // 70 of 100 = 14 of 20
        Assert.Equal("plus", ResultBands.LevelFor(Scale, 70, 100).Key);

    [Fact]
    public void Another_scale_gets_equally_wide_bands()
    {
        var three = new RatingScale([new("a", "A", "#000", 1), new("b", "B", "#000", 0), new("c", "C", "#000", -1)]);
        Assert.Equal("a", ResultBands.LevelFor(three, 20).Key);
        Assert.Equal("b", ResultBands.LevelFor(three, 10).Key);
        Assert.Equal("c", ResultBands.LevelFor(three, 0).Key);
    }

    [Fact]
    public void Points_outside_the_game_are_refused()
    {
        Assert.Throws<DomainException>(() => ResultBands.LevelFor(Scale, 21));
        Assert.Throws<DomainException>(() => ResultBands.LevelFor(Scale, -1));
    }

    [Fact]
    public void An_exact_prediction_is_fully_accurate()
    {
        var game = Game("A", "plus", "plus");
        Assert.Equal(1, game.Accuracy);
        Assert.True(game.Exact);
        Assert.True(game.WithinOne);
    }

    [Fact]
    public void The_furthest_miss_is_not_accurate_at_all()
    {
        var game = Game("A", "plus", "minus");
        Assert.Equal(0, game.Accuracy);
        Assert.Equal(1, game.Error); // too optimistic
        Assert.False(game.WithinOne);
    }

    [Fact]
    public void One_level_off_costs_a_quarter_in_the_default_scale()
    {
        var game = Game("A", "zero-plus", "zero");
        Assert.Equal(0.75m, game.Accuracy);
        Assert.True(game.WithinOne);
        Assert.False(game.Exact);
    }

    [Fact]
    public void Stats_average_the_games()
    {
        var stats = AccuracyStats.Of([Game("A", "plus", "plus"), Game("A", "zero", "zero-minus"), Game("A", "minus", "plus")]);
        Assert.Equal(3, stats.Games);
        // 1, 0.75 and 0
        Assert.Equal(58.33m, Math.Round(stats.Accuracy, 2));
        Assert.Equal(33.33m, Math.Round(stats.Exact, 2));
        Assert.Equal(66.67m, Math.Round(stats.WithinOne, 2));
    }

    [Fact]
    public void Bias_is_positive_for_an_optimist_and_negative_for_a_pessimist()
    {
        var optimist = AccuracyStats.Of([Game("A", "plus", "zero"), Game("A", "zero", "zero-minus")]);
        var pessimist = AccuracyStats.Of([Game("B", "minus", "zero"), Game("B", "zero", "zero-plus")]);
        Assert.Equal(1.5m, optimist.Bias);
        Assert.Equal(Tendency.Optimist, optimist.Tendency);
        Assert.Equal(-1.5m, pessimist.Bias);
        Assert.Equal(Tendency.Pessimist, pessimist.Tendency);
        Assert.Equal(Tendency.Balanced, AccuracyStats.Of([Game("C", "zero", "zero")]).Tendency);
    }

    [Fact]
    public void The_baseline_is_somebody_who_always_says_zero()
    {
        // actual +2 and 0: always saying 0 is off by 2 steps (0.5) and 0 steps (1) → 75
        var stats = AccuracyStats.Of([Game("A", "plus", "plus"), Game("A", "zero", "zero")]);
        Assert.Equal(75m, stats.Baseline);
        Assert.Equal(100m, stats.Accuracy);
    }

    [Fact]
    public void No_games_give_empty_stats() => Assert.Equal(AccuracyStats.None, AccuracyStats.Of([]));

    [Fact]
    public void Ranking_puts_those_with_few_games_last_however_good_they_are()
    {
        var games = Enumerable.Range(0, 5).Select(_ => Game("steady", "zero", "zero-plus"))
            .Concat(Enumerable.Range(0, 5).Select(_ => Game("better", "zero", "zero")))
            .Concat([Game("lucky", "plus", "plus")])
            .ToList();
        var ranking = AccuracyReport.Ranking(games);
        Assert.Equal(["better", "steady", "lucky"], ranking.Select(r => r.Author));
        Assert.True(ranking[2].Provisional);
        Assert.False(ranking[0].Provisional);
    }

    [Fact]
    public void The_cloud_counts_each_pair_of_prediction_and_result()
    {
        var cloud = AccuracyReport.Cloud(
            [Game("A", "plus", "plus"), Game("B", "plus", "plus"), Game("A", "plus", "zero")]);
        Assert.Equal(2, cloud.Count);
        Assert.Equal(2, cloud.Single(c => c.Predicted.Key == "plus" && c.Actual.Key == "plus").Games);
    }

    [Fact]
    public void Calibration_says_what_a_rating_really_meant()
    {
        var calibration = AccuracyReport.Calibration(
            [Game("A", "plus", "plus"), Game("A", "plus", "zero"), Game("A", "zero", "zero")]);
        var plus = calibration.Single(c => c.Predicted.Key == "plus");
        Assert.Equal(2, plus.Games);
        Assert.Equal(1m, plus.MeanActualScore); // (2 + 0) / 2
    }

    [Fact]
    public void The_global_rating_is_pulled_towards_the_average_while_games_are_few()
    {
        var one = GlobalAccuracy.Of([Game("A", "plus", "plus")]);
        // (100 + 10 * 70) / 11
        Assert.Equal(72.73m, Math.Round(one.Rating, 2));
        Assert.Equal(Confidence.Provisional, one.Confidence);

        var many = GlobalAccuracy.Of(Enumerable.Range(0, 40).Select(_ => Game("A", "plus", "plus")));
        Assert.Equal(Confidence.Established, many.Confidence);
        Assert.True(many.Rating > 90);
    }

    [Fact]
    public void Confidence_grows_with_the_games()
    {
        RatedGame[] Games(int n) => Enumerable.Range(0, n).Select(_ => Game("A", "zero", "zero")).ToArray();
        Assert.Equal(Confidence.Provisional, GlobalAccuracy.Of(Games(9)).Confidence);
        Assert.Equal(Confidence.Growing, GlobalAccuracy.Of(Games(10)).Confidence);
        Assert.Equal(Confidence.Growing, GlobalAccuracy.Of(Games(29)).Confidence);
        Assert.Equal(Confidence.Established, GlobalAccuracy.Of(Games(30)).Confidence);
    }
}
