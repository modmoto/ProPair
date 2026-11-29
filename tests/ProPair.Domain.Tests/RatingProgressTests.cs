using ProPair.Domain.Common;
using ProPair.Domain.Matrices;

namespace ProPair.Domain.Tests;

public class RatingProgressTests
{
    private static readonly PlayerId Me = PlayerId.New(), Mate = PlayerId.New(), A = PlayerId.New(), B = PlayerId.New();

    [Fact]
    public void Counts_the_row_of_one_player_and_the_whole_team()
    {
        CellKey[] rated = [new(Me, A), new(Me, B), new(Mate, A)];

        Assert.Equal(new RatingProgress(3, 4), RatingProgress.Of(rated, [Me, Mate], [A, B]));
        Assert.True(RatingProgress.Of(rated, [Me], [A, B]).IsComplete);
        Assert.False(RatingProgress.Of(rated, [Mate], [A, B]).IsComplete);
    }

    [Fact]
    public void Ignores_cells_of_players_who_left()
    {
        CellKey[] rated = [new(Me, PlayerId.New()), new(Me, A)];

        Assert.Equal(new RatingProgress(1, 2), RatingProgress.Of(rated, [Me], [A, B]));
    }

    [Fact]
    public void Without_lists_nothing_is_complete() => Assert.False(RatingProgress.Of([], [Me], []).IsComplete);
}
