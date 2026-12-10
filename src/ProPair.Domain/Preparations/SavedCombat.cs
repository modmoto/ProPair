using ProPair.Domain.Common;
using ProPair.Domain.Melee;

namespace ProPair.Domain.Preparations;

public enum CombatCase { WeCharge, TheyCharge, AfterWeCharged, AfterTheyCharged }

public enum CombatOutcome { Win, Draw, Loss }

public enum CombatVerdict { Good, Close, Bad }

public sealed record UnitBreak(string Name, double Chance);

public sealed record CombatSummary(double OurScore, double TheirScore, double WoundsOnUs, double WoundsOnThem,
    double BreakChance, string? Holds, bool Wiped, double? OurBreakChance = null, bool Unstable = false, IReadOnlyList<string>? Rules = null,
    double? FirstWoundsOnUs = null, double? FirstWoundsOnThem = null, IReadOnlyList<UnitBreak>? Breaks = null)
{
    public const double GoodBreakChance = .75;
    public const double BadBreakChance = .25;

    public CombatOutcome Outcome => Math.Abs(OurScore - TheirScore) < .5 ? CombatOutcome.Draw
        : OurScore > TheirScore ? CombatOutcome.Win : CombatOutcome.Loss;

    public CombatVerdict Verdict =>
        Wiped ? CombatVerdict.Good
        : Outcome == CombatOutcome.Loss ? CombatVerdict.Bad
        : Outcome == CombatOutcome.Draw || Holds is not null ? CombatVerdict.Close
        : BreakChance > GoodBreakChance ? CombatVerdict.Good
        : BreakChance < BadBreakChance ? CombatVerdict.Bad
        : CombatVerdict.Close;

    public static CombatSummary Of(MeleeResult result)
    {
        var tests = result.B.Units.Select(u => u.Test).Where(t => t is { HealthPointLosses: null }).ToList();
        var holds = new[] { "Steadfast", "Steady" }
            .FirstOrDefault(name => tests.Any(t => t!.Rules.Any(r => r.Name == name)));
        var wiped = result.B.Units.All(u => u.Wiped);
        var unstable = result.B.Units.Any(u => u.Test?.HealthPointLosses is not null);
        var losers = result.Winner switch
        {
            "A" => result.B.Units,
            "B" => result.A.Units,
            _ => [],
        };
        var rules = losers.SelectMany(u => u.Test?.Rules ?? []).Select(r => r.Name).Distinct().ToList();
        return new CombatSummary(Math.Round(result.A.Score, 1), Math.Round(result.B.Score, 1),
            Math.Round(result.A.Units.Sum(u => u.HpLost), 1), Math.Round(result.B.Units.Sum(u => u.HpLost), 1),
            unstable ? 1 : result.B.BreakChance, holds, wiped, result.A.BreakChance, unstable, rules,
            result.FirstRound is { } a ? Math.Round(a.OnA, 1) : null,
            result.FirstRound is { } b ? Math.Round(b.OnB, 1) : null,
            losers.Where(u => u.Test is { HealthPointLosses: null })
                .Select(u => new UnitBreak(u.Name, Math.Round(u.BreakChance, 4))).ToList());
    }
}

public sealed record CombatUnit(int Line, string LineText, string Name, int Models, bool Character,
    int? Width, int? X, int? File, bool Crush, IReadOnlyList<WeaponPick> Weapons);

public sealed record SavedCombat(Guid Id, PlayerId PlayerId, PlayerId OwnPlayerId, CombatCase Case,
    IReadOnlyList<CombatUnit> Ours, IReadOnlyList<CombatUnit> Theirs, CombatSummary Summary, string Author,
    DateTimeOffset UpdatedAt)
{
    public const int MaxUnits = 12;
    public const int MaxPerPlayer = 60;

    public CombatUnit Anchor => Theirs.FirstOrDefault(u => !u.Character) ?? Theirs[0];

    public bool SameFight(SavedCombat other) => PlayerId == other.PlayerId && OwnPlayerId == other.OwnPlayerId
        && Case == other.Case && Lines(Ours).SequenceEqual(Lines(other.Ours))
        && Lines(Theirs).SequenceEqual(Lines(other.Theirs));

    private static IEnumerable<int> Lines(IReadOnlyList<CombatUnit> units) => units.Select(u => u.Line).Order();
}
