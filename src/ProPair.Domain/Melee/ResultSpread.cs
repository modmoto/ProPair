namespace ProPair.Domain.Melee;

public sealed record SpreadBar(int Difference, double Chance, double Beyond, bool Better);

public sealed record ResultSpread(IReadOnlyList<SpreadBar> Bars, int Peak, double Win, double Draw, double Loss);

public sealed class SpreadSampler
{
    private const int Reach = 5;

    private readonly Func<Dice, int> _roll;
    private readonly Dice _dice = new(1);
    private readonly SortedDictionary<int, int> _counts = [];

    internal SpreadSampler(Func<Dice, int> roll) => _roll = roll;

    public int Samples { get; private set; }

    public void Add(int samples)
    {
        for (var i = 0; i < samples; i++)
        {
            var difference = _roll(_dice);
            _counts[difference] = _counts.GetValueOrDefault(difference) + 1;
        }

        Samples += samples;
    }

    public ResultSpread Result()
    {
        double Share(Func<int, bool> match) => (double)_counts.Where(c => match(c.Key)).Sum(c => c.Value) / Math.Max(1, Samples);
        var peak = _counts.Count == 0 ? 0 : _counts.MaxBy(c => c.Value).Key;
        var bars = Enumerable.Range(peak - Reach, 2 * Reach + 1)
            .Select(x => new SpreadBar(x, Share(d => d == x), x < peak ? Share(d => d <= x) : Share(d => d >= x), x >= peak))
            .ToList();
        return new ResultSpread(bars, peak, Share(d => d > 0), Share(d => d == 0), Share(d => d < 0));
    }
}
