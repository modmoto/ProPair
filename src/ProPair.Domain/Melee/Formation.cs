namespace ProPair.Domain.Melee;

/// <summary>
/// The ranks of a unit with the characters that joined it (rules text "Matching Bases", "Mismatching Bases", "Model
/// Height"): a character on a matching base stands in the formation and displaces rank-and-file models to the rear; one
/// on a mismatching base stands beside the unit and counts for no rank.
/// </summary>
public sealed record Formation(int Width, IReadOnlyList<double> RankAndFilePerRank, int ProperRanks, int FrontFiles)
{
    /// <param name="rankAndFile">Rank-and-file models alive; a fraction of a model fights as that fraction, ranks count it rounded.</param>
    /// <param name="matching">Characters on a matching base: files they cover, ranks they cover.</param>
    /// <param name="mismatching">Characters beside the unit (at most one per side counts).</param>
    public static Formation Of(int width, int height, ModelBase rankAndFileBase, double rankAndFile,
        IReadOnlyList<(int Files, int Ranks)> matching, int mismatching, bool noProperRanks, int? filesForRank = null)
    {
        width = Math.Max(1, width);
        var cells = rankAndFile + matching.Sum(c => c.Files * c.Ranks);
        var sizes = new List<double>();
        for (var left = cells; left > 1e-9; left -= width) sizes.Add(Math.Min(width, left));

        var perRank = sizes.Select((size, rank) => Math.Max(0,
            size - matching.Where(c => c.Ranks > rank).Sum(c => c.Files))).ToList();
        // the displaced models can never be more than there are
        var excess = perRank.Sum() - rankAndFile;
        for (var i = perRank.Count - 1; i >= 0 && excess > 0; i--)
        {
            var cut = Math.Min(excess, perRank[i]);
            perRank[i] -= cut;
            excess -= cut;
        }

        var needed = filesForRank ?? Tables.FullRankWidth(height);
        var whole = (int)Math.Round(rankAndFile);
        var wholeCells = whole + matching.Sum(c => c.Files * c.Ranks);
        var proper = noProperRanks || whole == 0 ? 0 : wholeCells / width * (width >= needed ? 1 : 0)
            + (wholeCells % width >= needed ? 1 : 0);
        var front = (sizes.Count > 0 ? (int)Math.Ceiling(sizes[0] - 1e-9) : 0) + Math.Min(2, mismatching);
        return new Formation(width, perRank, proper, front);
    }

    /// <summary>Files a character on this base covers, and the ranks.</summary>
    public static (int Files, int Ranks) Cover(ModelBase character, ModelBase rankAndFile) =>
        !character.Known || !rankAndFile.Known
            ? (1, 1)
            : (Math.Max(1, character.Width / rankAndFile.Width), Math.Max(1, character.Length / rankAndFile.Length));
}
