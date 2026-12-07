namespace ProPair.Domain.Melee;

internal sealed class Dice(int seed)
{
    private readonly Random _random = new(seed);

    private int Whole(double value) => (int)value + (_random.NextDouble() < value - (int)value ? 1 : 0);

    public int Sum(double rolls, IReadOnlyList<int> faces)
    {
        var sum = 0;
        for (var i = Whole(rolls); i > 0; i--) sum += faces[_random.Next(faces.Count)];
        return sum;
    }

    public int Wounds(double attacks, double chance, IReadOnlyList<int> each)
    {
        var lost = 0;
        for (var i = Whole(attacks); i > 0; i--)
            if (_random.NextDouble() < chance)
                lost += each.Count == 1 ? each[0] : each[_random.Next(each.Count)];
        return lost;
    }
}
