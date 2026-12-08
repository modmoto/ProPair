using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ProPair.Domain.Rules;

namespace ProPair.Domain.Melee;

/// <param name="Width">Models side by side; null: a full rank for the unit's Height. Not used for characters.</param>
public sealed record SideUnit(MeleeUnit Unit, int? Width = null, bool Crush = true,
    IReadOnlyList<WeaponPick>? Weapons = null, int? X = null, int? File = null);

public sealed record WeaponPick(int Row, string Weapon, bool Later = false);

public sealed record WeaponOption(string Name, double HpLost, double HpTaken);

public sealed record WeaponChoice(string Side, MeleeUnit Unit, int Row, string Part, string Selected, bool PerRound,
    IReadOnlyList<WeaponOption> Options);

/// <summary>Units and characters of one side. Characters join the first unit of the side.</summary>
public sealed record MeleeSide(string Name, IReadOnlyList<SideUnit> Units, bool Charging, bool LaterRound = false);

/// <summary>What one source (a unit's attack row, a special attack) did at one Agility Step, over all targets.</summary>
/// <param name="Wounds">Wounds before saves; Unsaved after armour and special saves; HpLost after Multiple Wounds.</param>
/// <param name="Detail">The numbers behind it, e.g. "hit 3+, wound 4+, armour 5+".</param>
public sealed record AttackLine(string Side, string Source, string Kind, double Attacks, double Hits, double Wounds,
    double Unsaved, double HpLost, string Detail, MeleeUnit? Crusher = null, double? OtherHpLost = null)
{
    public MeleeUnit? Wielder { get; init; }
    public int Row { get; init; }
    public bool Automatic { get; init; }
}

/// <summary>One rank as it stands: the places characters cover, then the rank-and-file models.</summary>
public sealed record FormationRank(int Characters, int Models);

public sealed record FormationPreview(int Width, IReadOnlyList<FormationRank> Ranks, int ProperRanks, double Attacks);

public sealed record StepResult(int Agility, IReadOnlyList<AttackLine> Lines);

public sealed record UnitOutcome(string Name, double ModelsStart, double ModelsLeft, double HpLost, int ProperRanks,
    bool Wiped, double BreakChance, BreakTest? Test, MeleeUnit Lead);

/// <param name="Difference">By how much the Combat was lost.</param>
/// <param name="Penalty">What of it is left as modifier to the Discipline after the rules.</param>
/// <param name="Rules">The rules that count here, as the rules name them.</param>
/// <param name="HealthPointLosses">Unstable: lost instead of taking the test; null otherwise.</param>
public sealed record BreakRule(string Name, string Effect);

public sealed record BreakTest(int Discipline, int Difference, int Penalty, IReadOnlyList<BreakRule> Rules, bool Reroll,
    double Passes, int? HealthPointLosses);

public sealed record ScoreItem(string Label, double Points);

public sealed record SideOutcome(string Name, IReadOnlyList<UnitOutcome> Units, IReadOnlyList<ScoreItem> Static,
    IReadOnlyList<ScoreItem> Casualty, double Score, double HpDealt, double BreakChance);

/// <param name="Winner">"A", "B" or "Draw" (both sides win).</param>
public sealed record MeleeResult(IReadOnlyList<StepResult> Steps, SideOutcome A, SideOutcome B, string Winner,
    IReadOnlyList<string> NotConsidered, IReadOnlyList<string> Assumptions)
{
    public IReadOnlyList<WeaponChoice> Weapons { get; init; } = [];
    public FirstRoundWounds? FirstRound { get; init; }
}

public sealed record FirstRoundWounds(double OnA, double OnB);

/// <summary>
/// One Round of Combat of two sides, with average values: attacks by Agility Step, highest first (charging +1 Agility),
/// simultaneous within a step; casualties leave after the step, so the side that strikes first gives the enemy fewer
/// attacks in the later steps. Then the Combat Score and the Break Tests of the losing side.
/// </summary>
public static partial class MeleeSimulation
{
    private const int ImpactStep = 10;
    private const int StompStep = 0;
    private const int MaxRankBonus = 4;

    public static readonly IReadOnlyList<string> Assumptions =
    [
        "Average values; models and wounds are fractions.",
        "Units are centred on each other: models across the enemy front and one at each corner fight; attacks are split by frontage.",
        "One Round of Combat (the first, or a later one without charge, Impact Hits and First Strike): First Strike counts in the first only, no pursuit, no terrain, no flank or rear.",
        "Impact Hits and Stomp Attack are made by the models of the front rank.",
        "Break Test: 2D6 at most Discipline minus the score difference.",
    ];

    public static MeleeResult Run(MeleeSide a, MeleeSide b)
    {
        (a, b) = Placed(a, b);
        var (chosenA, chosenB, choices) = Arm(a, b);
        return Simulate(chosenA, chosenB) with { Weapons = choices };
    }

    private static (MeleeSide A, MeleeSide B, List<WeaponChoice> Choices) Arm(MeleeSide a, MeleeSide b)
    {
        var open = new[] { a, b }.SelectMany((side, s) => Body.Build(side).SelectMany(body => body.Pools)
                .SelectMany(pool => pool.Unit.Attacks.Select((row, i) => (
                    Side: s, pool.Source, Row: i, row.Name, Options: Weapons.Options(row, pool.Unit.Mounted),
                    Master: row.Rules.Any(r => r.Is("Weapon Master"))))))
            .Where(x => x.Options.Count > 0)
            .ToList();
        var sides = new[] { a, b };
        var choices = new List<WeaponChoice>();
        if (open.Count == 0) return (a, b, choices);

        var later = a.LaterRound || b.LaterRound;
        foreach (var round in later ? new[] { false, true } : [false])
            foreach (var part in open)
            {
                var forRound = part.Master && round;
                var picked = sides[part.Side].Units.First(u => ReferenceEquals(u.Unit, part.Source)).Weapons?
                    .FirstOrDefault(p => p.Row == part.Row && p.Later == forRound)?.Weapon;
                var options = part.Options.Select(option =>
                {
                    var tried = sides.ToArray();
                    tried[part.Side] = Pick(tried[part.Side], part.Source, part.Row, option, forRound);
                    var result = Simulate(tried[0] with { LaterRound = round }, tried[1] with { LaterRound = round });
                    var dealt = result.Steps.SelectMany(step => step.Lines)
                        .Where(l => ReferenceEquals(l.Wielder, part.Source) && l.Row == part.Row
                            && l.Side == sides[part.Side].Name)
                        .Sum(l => l.HpLost);
                    var taken = (part.Side == 0 ? result.A : result.B).Units.Sum(u => u.HpLost);
                    return new WeaponOption(option, dealt, taken);
                }).ToList();

                // without Weapon Master the weapon of the first round stays
                var decides = part.Master || !round;
                var chosen = picked ?? (decides
                    ? options.MaxBy(o => o.HpLost)!.Name
                    : sides[part.Side].Units.First(u => ReferenceEquals(u.Unit, part.Source)).Weapons!
                        .First(p => p.Row == part.Row).Weapon);
                if (picked is null && decides)
                    sides[part.Side] = Pick(sides[part.Side], part.Source, part.Row, chosen, forRound);
                if (round == later)
                    choices.Add(new WeaponChoice(sides[part.Side].Name, part.Source, part.Row, part.Name, chosen,
                        part.Master, options));
            }

        return (sides[0], sides[1], choices);
    }

    private static MeleeSide Pick(MeleeSide side, MeleeUnit unit, int row, string weapon, bool later) => side with
    {
        Units = side.Units.Select(u => ReferenceEquals(u.Unit, unit)
            ? u with
            {
                Weapons = (u.Weapons ?? []).Where(p => p.Row != row || p.Later != later)
                    .Append(new WeaponPick(row, weapon, later)).ToList(),
            }
            : u).ToList(),
    };

    public static SpreadSampler Spread(MeleeSide a, MeleeSide b)
    {
        (a, b) = Placed(a, b);
        var (chosenA, chosenB, _) = Arm(a, b);
        return new SpreadSampler(dice => Roll(chosenA, chosenB, dice));
    }

    private static int Roll(MeleeSide a, MeleeSide b, Dice dice)
    {
        var sideA = Body.Build(a);
        var sideB = Body.Build(b);
        if (a.LaterRound || b.LaterRound) FightFirstRound(a, b, sideA, sideB, dice);
        Strike(a, b, sideA, sideB, dice);
        return (int)Math.Round(Score(a, sideA, sideB).Total - Score(b, sideB, sideA).Total, MidpointRounding.AwayFromZero);
    }

    private static (MeleeSide A, MeleeSide B) Placed(MeleeSide a, MeleeSide b)
    {
        if (a.Units.Concat(b.Units).Any(u => u.X is not null)) return (a, b);
        var sideA = Body.Build(a);
        var sideB = Body.Build(b);
        var slotsA = sideA.SelectMany(body => body.Slots()).ToList();
        var slotsB = sideB.SelectMany(body => body.Slots()).ToList();
        if (slotsA.Count == 0 || slotsB.Count == 0) return (a, b);

        var moveA = slotsA.Sum(x => x.To - x.From) <= slotsB.Sum(x => x.To - x.From);
        var (moving, still) = moveA ? (slotsA, slotsB) : (slotsB, slotsA);
        var widest = moving.Concat(still).Max(x => x.To - x.From);
        int Touching(int by) =>
            moving.Count(m => still.Any(t => m.From + by <= t.To && m.To + by >= t.From))
            + still.Count(t => moving.Any(m => m.From + by <= t.To && m.To + by >= t.From));
        var alone = (moveA ? sideA : sideB).Where(body => body.Alone).SelectMany(body => body.Slots()).ToList();
        var aloneStill = (moveA ? sideB : sideA).Where(body => body.Alone).SelectMany(body => body.Slots()).ToList();
        int AloneTouching(int by) =>
            alone.Count(m => still.Any(t => m.From + by <= t.To && m.To + by >= t.From))
            + aloneStill.Count(t => moving.Any(m => m.From + by <= t.To && m.To + by >= t.From));
        var shift = moving.SelectMany(m => still.SelectMany(t => new[] { t.From - m.From, t.From - m.To, t.To - m.From, t.To - m.To }))
            .Where(by => Math.Abs(by) < widest)
            .Prepend(0)
            .Distinct()
            .OrderByDescending(Touching).ThenByDescending(AloneTouching).ThenBy(Math.Abs).ThenBy(by => by)
            .First();

        MeleeSide Pin(MeleeSide side, List<Body> bodies, int by)
        {
            var places = new Dictionary<MeleeUnit, int>(ReferenceEqualityComparer.Instance);
            foreach (var body in bodies)
            {
                if (body.RankAndFile is { } rf) places[rf.Source] = body.Left + by;
                foreach (var c in body.Characters.Where(c => !c.InFormation || body.RankAndFile is null))
                    places[c.Source] = c.Left + by;
            }

            return side with
            {
                Units = side.Units.Select(u => places.TryGetValue(u.Unit, out var x) ? u with { X = x } : u).ToList(),
            };
        }

        return (Pin(a, sideA, moveA ? shift : 0), Pin(b, sideB, moveA ? 0 : shift));
    }

    private static MeleeResult Simulate(MeleeSide a, MeleeSide b)
    {
        var sideA = Body.Build(a);
        var sideB = Body.Build(b);
        var first = a.LaterRound || b.LaterRound ? FightFirstRound(a, b, sideA, sideB) : null;
        var steps = Strike(a, b, sideA, sideB);
        var scoreA = Score(a, sideA, sideB);
        var scoreB = Score(b, sideB, sideA);
        // less than half a point apart is a draw: nobody tests
        var winner = Math.Abs(scoreA.Total - scoreB.Total) < 0.5 ? "Draw" : scoreA.Total > scoreB.Total ? "A" : "B";
        var outcomeA = Outcome(a, sideA, sideB, scoreA, scoreB, winner != "A" && winner != "Draw");
        var outcomeB = Outcome(b, sideB, sideA, scoreB, scoreA, winner != "B" && winner != "Draw");
        var notConsidered = a.Units.Concat(b.Units).SelectMany(u => RuleEffects.NotConsidered(u.Unit))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        return new MeleeResult(steps, outcomeA, outcomeB, winner, notConsidered, Assumptions) { FirstRound = first };
    }

    /// <summary>All attacks of one Round of Combat; returns what happened at each Agility Step.</summary>
    private static List<StepResult> Strike(MeleeSide a, MeleeSide b, List<Body> sideA, List<Body> sideB,
        Dice? dice = null)
    {
        var steps = new List<StepResult>();
        foreach (var body in sideA.Concat(sideB)) body.Reform();
        Afflicted(sideA, sideB);
        // models with Dying Blow stay until the end of Agility Step 0
        var dying = new List<(Pool Pool, double Hp)>();
        TakeWeapons(a, sideA);
        TakeWeapons(b, sideB);
        ChooseSupport(a, sideA, sideB);
        ChooseSupport(b, sideB, sideA);

        foreach (var agility in Agilities())
        {
            foreach (var body in sideA.Concat(sideB)) body.Reform();
            Body.Touch(sideA, sideB);
            Body.Touch(sideB, sideA);
            var losses = new List<(Pool Pool, double Hp)>();
            var lines = new List<AttackLine>();
            var reactions = new List<Reaction>();
            Fight(a, sideA, sideB, agility, losses, lines, reactions, dice);
            Fight(b, sideB, sideA, agility, losses, lines, reactions, dice);
            // before any casualties are removed
            HitBack(reactions, losses, lines, dice);
            if (lines.Count == 0) continue;
            // simultaneous: only now do the casualties leave
            foreach (var (pool, hp) in losses)
                if (pool.Unit.Has("Dying Blow")) dying.Add((pool, hp));
                else pool.Take(hp);

            steps.Add(new StepResult(agility, lines));
        }

        foreach (var (pool, hp) in dying) pool.Take(hp);
        foreach (var body in sideA.Concat(sideB)) body.Reform();
        return steps;
    }

    private static void Afflicted(List<Body> sideA, List<Body> sideB)
    {
        List<RuleToken> From(List<Body> bodies) => bodies.SelectMany(b => b.Pools).Where(p => p.Alive)
            .SelectMany(p => p.Unit.Rules).Where(r => r.Is("Afflict")).ToList();
        var (onA, onB) = (From(sideB), From(sideA));
        foreach (var (bodies, afflictions) in new[] { (sideA, onA), (sideB, onB) })
            foreach (var pool in bodies.SelectMany(b => b.Pools))
                pool.Unit = Afflict.Apply(pool.Unit, afflictions);
    }

    /// <summary>
    /// Before a later round: the first one is fought with its charge, the loser is taken to hold, and the survivors
    /// are what the next round starts with.
    /// </summary>
    private static FirstRoundWounds FightFirstRound(MeleeSide a, MeleeSide b, List<Body> sideA, List<Body> sideB,
        Dice? dice = null)
    {
        var first = a with { LaterRound = false };
        var second = b with { LaterRound = false };
        Strike(first, second, sideA, sideB, dice);
        var wounds = new FirstRoundWounds(sideA.SelectMany(body => body.Pools).Sum(pool => pool.HpLost),
            sideB.SelectMany(body => body.Pools).Sum(pool => pool.HpLost));
        var scoreA = Score(first, sideA, sideB);
        var scoreB = Score(second, sideB, sideA);
        var difference = (int)Math.Round(Math.Abs(scoreA.Total - scoreB.Total), MidpointRounding.AwayFromZero);
        if (Math.Abs(scoreA.Total - scoreB.Total) >= 0.5)
        {
            var (losers, winners) = scoreA.Total < scoreB.Total ? (sideA, sideB) : (sideB, sideA);
            // Unstable units lose the Health Points instead of testing
            var losses = losers.Where(body => !body.Wiped)
                .Select(body => (body, TakeBreakTest(body, losers, winners, difference).HealthPointLosses))
                .ToList();
            foreach (var (body, hp) in losses)
                if (hp is { } lost && body.Pools.FirstOrDefault(pool => pool.Alive) is { } pool)
                    pool.HpLeft -= Math.Min(pool.HpLeft, lost);
        }

        foreach (var body in sideA.Concat(sideB)) body.StartNextRound();
        return wounds;
    }

    /// <summary>The formation a unit of side <paramref name="own"/> starts with, and the attacks it makes in it.</summary>
    /// <returns>Null for a unit that is not the rank and file of its side.</returns>
    public static FormationPreview? Preview(MeleeSide own, MeleeSide enemy, MeleeUnit unit)
    {
        (own, enemy) = Placed(own, enemy);
        (own, enemy, _) = Arm(own, enemy);
        var bodies = Body.Build(own);
        var body = bodies.FirstOrDefault(b => ReferenceEquals(b.RankAndFile?.Source, unit));
        if (body is null) return null;
        var opponents = Body.Build(enemy);
        if (own.LaterRound) FightFirstRound(own, enemy, bodies, opponents);
        Afflicted(bodies, opponents);
        TakeWeapons(own, bodies);
        ChooseSupport(own, bodies, opponents);
        Body.Touch(bodies, opponents);
        var attacks = body.Pools.Sum(pool => pool.Unit.Attacks.Sum(row =>
        {
            var e = Effect(pool.Unit, row, own.Charging && !own.LaterRound, !own.LaterRound);
            var crush = pool.Crush && e.Crushable && e.Att > 0;
            var parts = Front(body, pool) * row.Parts;
            return (crush ? parts : parts * e.Att + Rage(pool, e) * row.Parts) + Supporting(body, pool, row, e);
        }));

        var joined = body.Characters.Where(c => c.InFormation).ToList();
        var ranks = body.Form.RankAndFilePerRank
            .Select((models, rank) => new FormationRank(joined.Where(c => c.Ranks > rank).Sum(c => c.Files),
                (int)Math.Round(models)))
            .Where(rank => rank.Characters + rank.Models > 0)
            .ToList();
        return new FormationPreview(body.Width, ranks, body.Form.ProperRanks, attacks);
    }

    // ---- state ----------------------------------------------------------------------------------------------

    private sealed class Pool(MeleeUnit unit, int models, bool crush = true, IReadOnlyList<WeaponPick>? picks = null,
        int? x = null, int? file = null)
    {
        public int? PlacedX => x;
        public int? PlacedFile => file;
        public int Left { get; set; }
        public int File { get; set; }
        public IReadOnlyList<WeaponPick> Picks => picks ?? [];
        public MeleeUnit Source { get; } = unit;
        public MeleeUnit Unit { get; set; } = unit;
        public MeleeUnit Later { get; set; } = unit;
        public bool Crush => crush;
        public double HpLeft { get; set; } = (double)models * unit.Hp;
        public double HpLost { get; set; }
        public double Models => HpLeft / Source.Hp;
        public double Start { get; set; } = models;
        public bool Alive => HpLeft > 0.0001;
        public void Take(double hp)
        {
            var lost = Math.Min(HpLeft, hp);
            HpLeft -= lost;
            HpLost += lost;
        }

        /// <summary>A character that stands inside the formation.</summary>
        public bool InFormation { get; set; }
        public int Files { get; set; } = 1;
        public int Ranks { get; set; } = 1;

        /// <summary>Attacks one model in a supporting rank makes with each of its parts.</summary>
        public Dictionary<MeleeAttackRow, int> Support { get; } = new(ReferenceEqualityComparer.Instance);
    }

    private sealed class Body
    {
        public required string Name { get; set; }
        public string Side { get; set; } = "";
        public Pool? RankAndFile { get; init; }
        public List<Pool> Characters { get; } = [];
        public int Width { get; init; }
        public Formation Form { get; private set; } = new(1, [], 0, 1);
        public int StartRanks { get; private set; }
        public IEnumerable<Pool> Pools => (RankAndFile is null ? [] : new[] { RankAndFile }).Concat(Characters);
        public bool Wiped => Pools.All(p => !p.Alive);
        public double HpLeft => Pools.Sum(p => p.HpLeft);
        public MeleeUnit Lead => (RankAndFile ?? Characters[0]).Source;
        public bool Has(string rule) => Pools.Any(p => p.Alive && p.Unit.Has(rule));

        /// <summary>"A unit entirely with Lance Formation."</summary>
        public bool Lance => RankAndFile is not null && Pools.All(p => p.Unit.LanceFormation);

        /// <summary>Lance Formation never counts more than one Proper Rank for Rank Bonus.</summary>
        public int BonusRanks => Lance ? Math.Min(1, StartRanks) : StartRanks;

        public static List<Body> Build(MeleeSide side)
        {
            var bodies = new List<Body>();
            var joiners = side.Units.Where(u => u.Unit.Joins).ToList();
            Pool Of(SideUnit u, int models) => new(u.Unit, models, u.Crush, u.Weapons, u.X, u.File);
            Body Single(SideUnit u) => u.Unit.Character || u.Unit.Joins
                ? new Body { Name = u.Unit.Name, Width = 1, Alone = true, Characters = { Of(u, 1) } }
                : new Body
                {
                    Name = u.Unit.Name,
                    RankAndFile = Of(u, u.Unit.Models),
                    Width = u.Width ?? u.Unit.DefaultWidth,
                    Alone = u.Unit.StandsAlone,
                };

            foreach (var u in side.Units.Where(u => u.Unit.IsMainUnit))
                bodies.Add(Single(u));
            var mains = bodies.Count;
            foreach (var u in side.Units.Where(u => u.Unit.StandsAlone))
                bodies.Add(Single(u));
            if (mains == 0)
                foreach (var c in joiners)
                    bodies.Add(Single(c));
            else
                foreach (var c in joiners)
                    bodies[0].Characters.Add(Of(c, 1));

            foreach (var body in bodies.Where(b => b.RankAndFile is not null))
            {
                var rf = body.RankAndFile!.Unit;
                foreach (var c in body.Characters)
                {
                    c.InFormation = c.Unit.Base.Matches(rf.Base);
                    (c.Files, c.Ranks) = c.InFormation ? Formation.Cover(c.Unit.Base, rf.Base) : (1, 1);
                }
            }

            foreach (var body in bodies)
            {
                body.Side = side.Name;
                var members = body.Pools.Select(p => p.Source).ToList();
                foreach (var pool in body.Pools)
                {
                    var rankAndFile = ReferenceEquals(pool, body.RankAndFile);
                    var own = OwnEffects.Apply(pool.Source);
                    var unit = members.Select(m => ReferenceEquals(m, pool.Source) ? own : m).ToList();
                    pool.Unit = JoinedEffects.Apply(own, rankAndFile, unit, side.Charging && !side.LaterRound, true);
                    pool.Later = JoinedEffects.Apply(own, rankAndFile, unit, false, false);
                }

                if (body.Characters.Count > 0 && body.RankAndFile is not null)
                    body.Name += " + " + string.Join(", ", body.Characters.Select(c => c.Unit.Name));
                body.Reform();
                body.StartRanks = body.Form.ProperRanks;
            }

            Arrange(bodies);
            return bodies;
        }

        /// <summary>Wiped before this round, so it gives the enemy nothing any more.</summary>
        public bool Gone { get; private set; }

        public double Appetite { get; set; }

        public void StartNextRound()
        {
            // it caused a loss: Hatred for those attacks in the next round
            if (Appetite >= 0.5)
                foreach (var pool in Pools)
                    pool.Later = pool.Later with
                    {
                        Attacks = pool.Later.Attacks.Select(row =>
                            row.Rules.Concat(pool.Later.ModelRules).Any(r => r.Is("Unholy Appetite"))
                                ? row with { Rules = [.. row.Rules, new RuleToken("Hatred", "")] }
                                : row).ToList(),
                    };
            Reform();
            Gone = Wiped;
            StartRanks = Form.ProperRanks;
            foreach (var pool in Pools)
            {
                pool.Unit = pool.Later;
                pool.Start = pool.Models;
                pool.HpLost = 0;
                pool.Support.Clear();
            }
        }

        public bool Alone { get; init; }
        public int Left { get; set; }

        private int? _front;
        private int _files;
        private readonly Dictionary<Pool, Dictionary<Body, double>> _aim = [];

        public IReadOnlyDictionary<Body, double> Aim(Pool pool) =>
            _aim.GetValueOrDefault(pool) ?? (IReadOnlyDictionary<Body, double>)NoAim;

        private static readonly Dictionary<Body, double> NoAim = [];

        public List<(int From, Body Target)> Targeted { get; } = [];

        public static void Touch(List<Body> own, List<Body> enemy)
        {
            var targets = enemy.Where(e => !e.Wiped)
                .Select(e => (Body: e, Span: e.Slots().ToList()))
                .Where(e => e.Span.Count > 0)
                .Select(e => (e.Body, From: e.Span.Min(x => x.From), To: e.Span.Max(x => x.To)))
                .ToList();
            var slots = own.SelectMany(b => b.Slots().Select(slot => (Body: b, Slot: slot))).ToList();
            var aimed = new Body?[slots.Count];
            var struck = new Dictionary<Body, int>();
            foreach (var tied in new[] { false, true })
                for (var i = 0; i < slots.Count; i++)
                {
                    if (aimed[i] is not null) continue;
                    var (_, from, to) = slots[i].Slot;
                    var touching = targets.Where(t => from <= t.To && to >= t.From).ToList();
                    if (touching.Any(t => !t.Body.Alone)) touching = touching.Where(t => !t.Body.Alone).ToList();
                    if (touching.Count == 0) continue;
                    var most = touching.Max(t => Math.Min(to, t.To) - Math.Max(from, t.From));
                    var best = touching.Where(t => Math.Min(to, t.To) - Math.Max(from, t.From) == most).ToList();
                    if (best.Count > 1 && !tied) continue;
                    aimed[i] = best.MinBy(t => struck.GetValueOrDefault(t.Body)).Body;
                    struck[aimed[i]!] = struck.GetValueOrDefault(aimed[i]!) + 1;
                }

            foreach (var body in own)
            {
                body._aim.Clear();
                body.Targeted.Clear();
                body.Targeted.AddRange(slots.Select((slot, i) => (slot, Target: aimed[i]))
                    .Where(x => ReferenceEquals(x.slot.Body, body) && x.Target is not null)
                    .Select(x => (x.slot.Slot.From, x.Target!)));
                var mine = slots.Select((slot, i) => (slot.Body, slot.Slot.Pool, Target: aimed[i]))
                    .Where(x => ReferenceEquals(x.Body, body) && x.Target is not null)
                    .ToList();
                foreach (var pool in mine.GroupBy(x => x.Pool))
                    body._aim[pool.Key] = pool.GroupBy(x => x.Target!).ToDictionary(g => g.Key, g => (double)g.Count() / pool.Count());
                body._front = mine.Count(x => ReferenceEquals(x.Pool, body.RankAndFile));
                var covered = body.Characters.Where(c => c.Alive && c.InFormation && body._aim.ContainsKey(c)).Sum(c => c.Files);
                body._files = body._front.Value + covered;
                if (body.RankAndFile is { } rf && !body._aim.ContainsKey(rf) && covered > 0)
                    body._aim[rf] = body._aim[body.Characters.First(c => c.InFormation && body._aim.ContainsKey(c))];
            }
        }

        public IEnumerable<(Pool Pool, int From, int To)> Slots()
        {
            if (RankAndFile is { Alive: true } rf)
            {
                var covered = Characters.Where(c => c.Alive && c.InFormation)
                    .SelectMany(c => Enumerable.Range(c.File, c.Files)).ToHashSet();
                var wide = rf.Unit.Base.Wide();
                for (var column = 0; column < Columns; column++)
                    if (!covered.Contains(column))
                        yield return (rf, Left + column * wide, Left + (column + 1) * wide);
            }

            foreach (var c in Characters.Where(c => c.Alive))
                yield return (c, c.Left, c.Left + c.Unit.Base.Wide());
        }

        public int Columns => RankAndFile is null
            ? 0
            : Math.Min(Width, (int)Math.Ceiling(RankAndFile.Models - 1e-9)
                              + Characters.Where(c => c.Alive && c.InFormation).Sum(c => c.Files * c.Ranks));

        public double Fighting(int rank)
        {
            if (rank >= Form.RankAndFilePerRank.Count) return 0;
            var models = Form.RankAndFilePerRank[rank];
            if (_front is not { } front) return models;
            return Math.Clamp((double)(rank == 0 ? front : _files), 0, models);
        }

        private static void Arrange(List<Body> bodies)
        {
            foreach (var body in bodies.Where(b => b.RankAndFile is not null))
            {
                var next = Math.Max(0, (body.Columns - body.Characters.Where(c => c.InFormation).Sum(c => c.Files)) / 2);
                foreach (var c in body.Characters.Where(c => c.InFormation))
                {
                    c.File = Math.Clamp(c.PlacedFile ?? next, 0, Math.Max(0, body.Columns - c.Files));
                    next = c.File + c.Files;
                }
            }

            int Wide(Body b) => b.RankAndFile is { } rf
                ? b.Columns * rf.Unit.Base.Wide()
                : b.Characters[0].Unit.Base.Wide();

            var units = bodies.Where(b => !b.Alone && b.RankAndFile is not null).ToList();
            var row = units.Count > 0 ? units : bodies;
            var at = -row.Sum(Wide) / 2;
            foreach (var body in row)
            {
                var placed = body.RankAndFile?.PlacedX ?? (body.RankAndFile is null ? body.Characters[0].PlacedX : null);
                body.Left = placed ?? at;
                at += Wide(body);
            }

            var left = units.Count > 0 ? units.Min(b => b.Left) : 0;
            var right = units.Count > 0 ? units.Max(b => b.Left + Wide(b)) : 0;
            var onRight = true;
            int Beside(int? placed, int wide)
            {
                if (placed is { } x) return x;
                var free = onRight ? right : left - wide;
                if (onRight) right += wide;
                else left -= wide;
                onRight = !onRight;
                return free;
            }

            foreach (var body in units)
                foreach (var c in body.Characters)
                    c.Left = c.InFormation
                        ? body.Left + c.File * body.RankAndFile!.Unit.Base.Wide()
                        : Beside(c.PlacedX, c.Unit.Base.Wide());
            if (units.Count > 0)
                foreach (var body in bodies.Except(units))
                    body.Left = Beside(body.RankAndFile?.PlacedX ?? (body.RankAndFile is null ? body.Characters[0].PlacedX : null),
                        Wide(body));
            foreach (var body in bodies.Where(b => b.RankAndFile is null))
                foreach (var c in body.Characters)
                    c.Left = body.Left;
        }

        /// <summary>The formation of the models that are alive.</summary>
        public void Reform()
        {
            if (RankAndFile is null)
            {
                Form = new Formation(1, [], 0, Characters.Count(c => c.Alive) > 0 ? 1 : 0);
                return;
            }

            var inside = Characters.Where(c => c.Alive && c.InFormation).Select(c => (c.Files, c.Ranks)).ToList();
            var beside = Characters.Count(c => c.Alive && !c.InFormation);
            var rf = RankAndFile.Unit;
            // a model with several Health Points fights until the last one is gone
            var standing = rf.Hp == 1 ? RankAndFile.Models : Math.Ceiling(RankAndFile.Models - 1e-9);
            Form = Formation.Of(Width, rf.Height, rf.Base, standing, inside, beside,
                rf.Has("Light Troops"), Lance ? 3 : null);
        }

        /// <summary>
        /// Who takes the enemy's attacks. Characters in a unit are assumed to survive, so everything goes into the rank
        /// and file; characters on their own are the target themselves.
        /// </summary>
        public IEnumerable<(Pool Pool, double Weight)> Targets()
        {
            if (RankAndFile is not null)
            {
                if (RankAndFile.Alive && Form.RankAndFilePerRank.Count > 0)
                    yield return (RankAndFile, Math.Max(1, Form.RankAndFilePerRank[0]));
                yield break;
            }

            foreach (var c in Characters.Where(c => c.Alive))
                yield return (c, 1);
        }
    }

    // ---- attacks ---------------------------------------------------------------------------------------------

    private sealed record Effective(int Att, int Off, int Str, int AP, int Agi, IReadOnlyList<RuleToken> Rules, bool Fury,
        bool Divine, bool Flaming, bool Magical, double Impact, double Stomp, int ExtraRanks, bool IgnoresParry,
        bool Spear, bool Crushable, bool Charging, bool Crushing = false);

    private static readonly ConditionalWeakTable<MeleeUnit, Dictionary<(MeleeAttackRow, bool, bool), Effective>> Effects = [];

    private static Effective Effect(MeleeUnit unit, MeleeAttackRow row, bool charging, bool firstRound)
    {
        var known = Effects.GetValue(unit, _ => []);
        if (!known.TryGetValue((row, charging, firstRound), out var effect))
            known[(row, charging, firstRound)] = effect = Work(unit, row, charging, firstRound);
        return effect;
    }

    private static Effective Work(MeleeUnit unit, MeleeAttackRow row, bool charging, bool firstRound)
    {
        var tokens = row.Rules.Concat(unit.ModelRules).ToList();
        int att = row.Att, off = row.Off, str = row.Str, ap = row.AP, agi = row.Agi + (charging ? 1 : 0);
        var rules = new List<RuleToken>(tokens);

        void Apply(RuleToken source)
        {
            var (changes, granted) = RuleEffects.Granted(source);
            foreach (var (stat, by) in changes)
                switch (stat.ToLowerInvariant())
                {
                    case "str": str += by; break;
                    case "ap": ap += by; break;
                    case "agi": agi += by; break;
                    case "att": att += by; break;
                    case "off": off += by; break;
                }

            rules.AddRange(granted);
        }

        foreach (var token in tokens)
        {
            if (charging && token.Is("Devastating Charge")) Apply(token);
            if (charging && RuleEffects.WeaponCharge(token) is { } charge) Apply(charge);
            if (firstRound && token.Is("First Strike")) Apply(token);
        }

        // Guardian Patu: a Hand Weapon with +1 Strength, +1 Armour Penetration, "always Agi 0"
        if (row.Rules.Any(r => r.Is("Guardian Patu"))) (str, ap, agi) = (str + 1, ap + 1, 0);
        bool Has(string name) => rules.Any(r => r.Is(name) && !r.Conditional);
        double Value(string name) => rules.Where(r => r.Is(name) && !r.Conditional).Select(r => r.Average() ?? 0)
            .DefaultIfEmpty(0).Max();
        // Great Weapon "always Agi 0": not even the charge raises it. With Elven Finesse it is -1 Agility instead.
        if (Has("Great Weapon"))
            agi = Has("Elven Finesse") ? row.PrintedAgi - 1 + (charging ? 1 : 0) : 0;
        return new Effective(Math.Max(0, att), Math.Clamp(off, 0, 10), Math.Clamp(str, 0, 10), Math.Clamp(ap, 0, 10),
            Math.Clamp(agi, 0, 10), rules, Has("Fury"), Has("Divine Attacks"), Has("Flaming Attacks"),
            Has("Magical Attacks"), charging ? Value("Impact Hits") : 0, Value("Stomp Attack"), ExtraRanks(rules),
            Has("Paired Weapons") || (Has("Sylvan Blades") && !IsSpear(rules)), IsSpear(rules), rules.Any(RuleEffects.GivesCrush),
            charging);
    }

    private static Effective Crushed(Effective e) => e with
    {
        Str = 10, AP = 10, Crushing = true,
        Rules = [.. e.Rules.Where(r => !r.Is("Toxic Attacks")), new RuleToken("Multiple Wounds", "D3")],
    };

    // Impact Hits and Stomp Attack: "using the model part's Strength, Armour Penetration, and Attack Attributes, but not Weapons"
    private static Effective Unarmed(MeleeAttackRow row, Effective e) => e with
    {
        Str = Math.Clamp(e.Str - (row.Str - row.PrintedStr), 0, 10),
        AP = Math.Clamp(e.AP - (row.AP - row.PrintedAP), 0, 10),
    };

    private static (double Hits, Effective With)? Grind(MeleeAttackRow row, Effective e)
    {
        var token = e.Rules.Where(r => r.Is("Grind Attack") && !r.Conditional).MaxBy(r => r.Average() ?? 0);
        if (token?.Average() is not { } hits) return null;
        var set = RuleEffects.Granted(token).Changes;
        int Set(string stat, int otherwise) =>
            set.Where(c => c.Stat.Equals(stat, StringComparison.OrdinalIgnoreCase)).Select(c => (int?)c.By).FirstOrDefault()
            ?? otherwise;
        return (hits, e with
        {
            Str = Math.Clamp(Set("Str", e.Str - (row.Str - row.PrintedStr)), 0, 10),
            AP = Math.Clamp(Set("AP", e.AP - (row.AP - row.PrintedAP)), 0, 10),
        });
    }

    /// <summary>Extra ranks that fight: every Fight in Extra Rank counts, a Spear brings one.</summary>
    private static int ExtraRanks(List<RuleToken> rules) =>
        (int)rules.Where(r => r.Is("Fight in Extra Rank") && !r.Conditional).Sum(r => r.Average() ?? 1)
        + (IsSpear(rules) ? 1 : 0);

    private static bool IsSpear(List<RuleToken> rules) => rules.Any(r => r.Is("Spear") || r.Is("Spear and Shield"));

    private static void TakeWeapons(MeleeSide side, List<Body> own)
    {
        foreach (var pool in own.SelectMany(b => b.Pools))
        {
            var rows = pool.Unit.Attacks.ToList();
            var discarded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < rows.Count; i++)
            {
                var options = Weapons.Options(rows[i], pool.Unit.Mounted);
                if (options.Count == 0) continue;
                var master = rows[i].Rules.Any(r => r.Is("Weapon Master"));
                var weapon = pool.Picks.FirstOrDefault(p => p.Row == i && p.Later == (master && side.LaterRound))?.Weapon
                    ?? options[0];
                rows[i] = Weapons.With(rows[i], weapon);
                discarded.UnionWith(options.Where(o => o != weapon));
            }

            if (discarded.Count == 0) continue;
            bool Kept(RuleToken rule) => !discarded.Contains(rule.Name)
                || rows.Any(row => row.Rules.Any(x => x.Is(rule.Name)));
            var shielded = pool.Unit.UsesShield;
            pool.Unit = pool.Unit with
            {
                Attacks = rows,
                ModelRules = pool.Unit.ModelRules.Where(Kept).ToList(),
                Rules = pool.Unit.Rules.Where(Kept).ToList(),
            };
            // the shield only counts without a Two-Handed weapon
            if (!shielded && pool.Unit.UsesShield && pool.Unit.ShieldAddsArmour)
                pool.Unit = pool.Unit with { Arm = pool.Unit.Arm + 1 };
        }
    }

    /// <summary>Highest Agility Step first: Impact Hits at 10, Stomp Attack at 0.</summary>
    private static IEnumerable<int> Agilities() => Enumerable.Range(0, ImpactStep + 1).Reverse();

    /// <summary>Only one part of a model makes Impact Hits or a Stomp Attack: the one that hurts most.</summary>
    private static MeleeAttackRow? SpecialPart(MeleeSide side, MeleeUnit unit, List<Body> enemy, Func<Effective, double> hits)
    {
        var targets = enemy.SelectMany(b => b.Targets()).ToList();
        return unit.Attacks
            .Select(row => (Row: row, E: Unarmed(row, Effect(unit, row, side.Charging && !side.LaterRound, !side.LaterRound))))
            .Where(x => hits(x.E) > 0)
            .OrderByDescending(x => targets.Sum(t => Hit(x.E, hits(x.E) * t.Weight, t.Pool.Unit, true).HpLost))
            .Select(x => x.Row)
            .FirstOrDefault();
    }

    private static void Fight(MeleeSide side, List<Body> own, List<Body> enemy, int agility,
        List<(Pool, double)> losses, List<AttackLine> lines, List<Reaction> reactions, Dice? dice)
    {
        foreach (var body in own)
        {
            foreach (var pool in body.Pools.Where(p => p.Alive))
            {
                var unit = pool.Unit;
                var front = Front(body, pool);
                var aim = body.Aim(pool);
                var impact = agility == ImpactStep ? SpecialPart(side, unit, enemy, e => e.Impact) : null;
                var stomp = agility == StompStep ? SpecialPart(side, unit, enemy, e => e.Stomp) : null;
                foreach (var (row, index) in unit.Attacks.Select((r, i) => (r, i)))
                {
                    var first = lines.Count;
                    var e = Effect(unit, row, side.Charging && !side.LaterRound, !side.LaterRound);
                    var source = row.Name.Length > 0 ? row.Name : unit.Name;
                    var before = lines.Count;
                    var struck = new List<Reaction>();
                    var parts = front * row.Parts;
                    if (e.Agi == agility && e.Att > 0)
                    {
                        var support = Supporting(body, pool, row, e);
                        var rage = front > 0 ? Rage(pool, e) * row.Parts : 0;
                        if (!e.Crushable)
                        {
                            var attacks = parts * e.Att + rage + support;
                            if (attacks > 0) Resolve(side.Name, source, "Attacks", e, attacks, false, aim, losses, lines, reactions: struck, dice: dice);
                        }
                        else if (front > 0)
                        {
                            var other = pool.Crush ? (E: e, Attacks: parts * e.Att + rage) : (E: Crushed(e), Attacks: parts);
                            var compare = (pool.Source, Expected(other.E, other.Attacks, aim));
                            if (pool.Crush)
                                Resolve(side.Name, source, "Crush Attack", Crushed(e), parts, false, aim, losses, lines, reactions: struck, dice: dice,
                                    crush: compare);
                            else
                                Resolve(side.Name, source, "Attacks", e, parts * e.Att + rage, false, aim, losses, lines, reactions: struck, dice: dice,
                                    crush: compare);
                            // a Restricted Attack cannot be a Crush Attack
                            if (support > 0) Resolve(side.Name, source, "Attacks", e, support, false, aim, losses, lines, reactions: struck, dice: dice);
                        }
                        else if (support > 0)
                            Resolve(side.Name, source, "Attacks", e, support, false, aim, losses, lines, reactions: struck, dice: dice);
                    }

                    if (e.Rules.Any(r => r.Is("Unholy Appetite")))
                        body.Appetite += lines.Skip(before).Sum(l => l.HpLost);

                    if (e.Agi == agility && front > 0 && Grind(row, e) is { } grind)
                        Resolve(side.Name, source, "Grind Attack", grind.With, Hits(dice, e, "Grind Attack", parts, grind.Hits), true, aim, losses, lines,
                            reactions: struck, dice: dice);
                    if (agility == ImpactStep && ReferenceEquals(row, impact) && front > 0)
                        Resolve(side.Name, source, "Impact Hits", Unarmed(row, e), Hits(dice, e, "Impact Hits", front, e.Impact), true, aim, losses, lines,
                            reactions: struck, dice: dice);
                    if (agility == StompStep && ReferenceEquals(row, stomp) && front > 0)
                        Resolve(side.Name, source, "Stomp Attack", Unarmed(row, e), Hits(dice, e, "Stomp Attack", front, e.Stomp), true, aim, losses,
                            lines, onlySmall: true, reactions: struck, dice: dice);
                    React(side, body, pool, struck, reactions);
                    for (var i = first; i < lines.Count; i++)
                        lines[i] = lines[i] with { Wielder = pool.Source, Row = index };
                }
            }
        }
    }

    private static double Hits(Dice? dice, Effective e, string rule, double models, double average) =>
        dice is null
            ? models * average
            : dice.Sum(models, e.Rules.Where(r => r.Is(rule) && !r.Conditional).MaxBy(r => r.Average() ?? 0)?.Outcomes()
                               ?? [(int)average]);

    /// <summary>
    /// A model in a supporting rank makes at most its Restricted Attacks: they are taken from the parts of the model
    /// (rider, mount) that hurt the enemy most.
    /// </summary>
    private static void ChooseSupport(MeleeSide side, List<Body> own, List<Body> enemy)
    {
        var targets = enemy.SelectMany(b => b.Targets()).ToList();
        var total = targets.Sum(t => t.Weight);
        foreach (var pool in own.Select(b => b.RankAndFile).OfType<Pool>())
        {
            var left = Tables.RestrictedAttacks(pool.Unit.Height);
            foreach (var token in pool.Unit.Attacks
                         .SelectMany(row => Effect(pool.Unit, row, side.Charging && !side.LaterRound, !side.LaterRound).Rules)
                         .Where(r => r.Is("Extra Support") && !r.Conditional))
            {
                var value = (int)(token.Average() ?? 0);
                left = token.Args.StartsWith('+') ? Tables.RestrictedAttacks(pool.Unit.Height) + value : Math.Max(left, value);
            }

            var best = pool.Unit.Attacks
                .Select(row => (Row: row, E: Effect(pool.Unit, row, side.Charging && !side.LaterRound, !side.LaterRound)))
                .OrderByDescending(x => total <= 0 ? 0 : targets.Sum(t => Hit(x.E, t.Weight, t.Pool.Unit, false).HpLost))
                .ThenByDescending(x => x.E.Str).ThenByDescending(x => x.E.AP);
            foreach (var (row, e) in best)
            {
                var attacks = Math.Min(e.Att * row.Parts, left);
                pool.Support[row] = attacks;
                left -= attacks;
            }
        }
    }

    // Rage: +1 attack for every Health Point the wounded model has lost
    private static double Rage(Pool pool, Effective e) => e.Rules.Any(r => r.Is("Rage"))
        ? Math.Ceiling(pool.Models - 1e-9) * pool.Source.Hp - pool.HpLeft
        : 0;

    private static double Front(Body body, Pool pool) =>
        ReferenceEquals(pool, body.RankAndFile) ? body.Fighting(0) : pool.Alive && body.Aim(pool).Count > 0 ? 1 : 0;

    private static double Supporting(Body body, Pool pool, MeleeAttackRow row, Effective e) =>
        ReferenceEquals(pool, body.RankAndFile)
            ? Enumerable.Range(1, 1 + e.ExtraRanks + (pool.Unit.LanceFormation && body.Width == 3 ? 2 : 0))
                  .Sum(body.Fighting)
              * pool.Support.GetValueOrDefault(row)
            : 0;

    private static int SupportingRanks(MeleeSide side, Body body, Pool pool) => pool.Support
        .Where(support => support.Value > 0)
        .Select(support => 1 + Effect(pool.Unit, support.Key, side.Charging && !side.LaterRound, !side.LaterRound).ExtraRanks
                             + (pool.Unit.LanceFormation && body.Width == 3 ? 2 : 0))
        .DefaultIfEmpty(0)
        .Max();

    private static double Expected(Effective e, double attacks, IReadOnlyDictionary<Body, double> aim)
    {
        var lines = new List<AttackLine>();
        Resolve("", "", "", e, attacks, false, aim, [], lines);
        return lines.Sum(l => l.HpLost);
    }

    private static void Resolve(string side, string source, string kind, Effective e, double attacks, bool automatic,
        IReadOnlyDictionary<Body, double> aim, List<(Pool, double)> losses, List<AttackLine> lines, bool onlySmall = false,
        (MeleeUnit Unit, double Other)? crush = null, List<Reaction>? reactions = null, Dice? dice = null)
    {
        var targets = aim.Keys.SelectMany(b => b.Targets().Select(t => (Body: b, t.Pool, t.Weight)))
            .Where(t => !onlySmall || t.Pool.Unit.Height <= 1).ToList();
        var bodyWeight = targets.GroupBy(t => t.Body).ToDictionary(g => g.Key, g => aim[g.Key]);
        var totalBodies = bodyWeight.Values.Sum();
        if (totalBodies <= 0) return;

        double hits = 0, wounds = 0, unsaved = 0, hpLost = 0;
        var detail = "";
        foreach (var group in targets.GroupBy(t => t.Body))
        {
            var inner = group.Sum(t => t.Weight);
            if (inner <= 0) continue;
            foreach (var t in group)
            {
                var share = attacks * bodyWeight[group.Key] / totalBodies * t.Weight / inner;
                var r = Hit(e, share, t.Pool.Unit, automatic);
                hits += r.Hits;
                wounds += r.Wounds;
                unsaved += r.Unsaved;
                var lost = Lost(dice, r, share);
                hpLost += lost;
                if (detail.Length == 0) detail = r.Detail;
                losses.Add((t.Pool, lost));
                if (reactions is null) continue;
                // the attacker is filled in by the caller
                if (!automatic && r.ArmourPassed > 0 && Spiked(t.Pool.Unit))
                    reactions.Add(new Reaction(group.Key.Side, "Spiked Shield", t.Pool, null, r.ArmourPassed));
                var defender = t.Pool.Unit;
                void Back(string kind, double count, Effective? with = null)
                {
                    if (count > 0 && defender.Has(kind)) reactions.Add(new Reaction(group.Key.Side, kind, t.Pool, null, count, with));
                }

                Back("Acid Blood", r.Acid);
                Back("Diseased", r.Ones);
                Back("Burning Armour", r.Ones);
                // the attack itself, with Automatic Hits
                Back("Mirror Scales", r.Ones, e with { Rules = [.. e.Rules.Where(x => !x.Is("Poison Attacks"))] });
                Back("Rune of Retribution", r.WallSaved, Plain(e.Str, e.AP));
                Back("Fire Rats", r.HpLost / Math.Max(1, defender.Hp));
                Back("Furs on Fire!", r.HpLost / Math.Max(1, defender.Hp));
                if (r.Ones > 0) reactions.Add(new Reaction(side, Ones, t.Pool, null, r.Ones));
            }
        }

        lines.Add(new AttackLine(side, source, kind, attacks, hits, wounds, unsaved, hpLost, detail, crush?.Unit,
            crush?.Other) { Automatic = automatic });
    }

    /// <param name="ArmourPassed">Wounds saved by armour with a roll of 4+.</param>
    /// <param name="Ones">To-hit rolls of 1.</param>
    /// <param name="Acid">Health Points lost after a failed Regeneration Save.</param>
    /// <param name="WallSaved">Wounds saved by the Aegis of Shield Wall.</param>
    private sealed record Shot(double Hits, double Wounds, double Unsaved, double HpLost, string Detail,
        double ArmourPassed, double Ones, double Acid, double WallSaved, IReadOnlyList<int> Multiple);

    private static double Lost(Dice? dice, Shot shot, double attacks) =>
        dice is null || attacks <= 0 ? shot.HpLost : dice.Wounds(attacks, shot.Unsaved / attacks, shot.Multiple);

    /// <summary>Hits a rule causes in the same Agility Step: from <paramref name="From"/> on <paramref name="Target"/>.</summary>
    private sealed record Reaction(string Side, string Kind, Pool From, Pool? Target, double Hits, Effective? With = null);

    private const string Ones = "Ones";

    private static Effective Plain(int str, int ap, params RuleToken[] rules) =>
        new(0, 0, str, ap, 0, rules, false, false, false, false, 0, 0, 0, false, false, false, false);

    private static void React(MeleeSide side, Body body, Pool attacker, List<Reaction> struck, List<Reaction> reactions)
    {
        // Sacred Aquila: to-hit 1s of the bearer and the rank and file hit their own unit
        var aquila = body.Pools.Any(p => p.Unit.Has("Sacred Aquila"))
            && (ReferenceEquals(attacker, body.RankAndFile) || attacker.Unit.Has("Sacred Aquila"));
        var own = body.RankAndFile is { Alive: true } rankAndFile ? rankAndFile : attacker;
        foreach (var reaction in struck)
            if (reaction.Kind != Ones) reactions.Add(reaction with { Target = attacker });
            else if (aquila) reactions.Add(new Reaction(side.Name, "Sacred Aquila", own, own, reaction.Hits));
        struck.Clear();
    }

    private static bool Spiked(MeleeUnit unit) =>
        unit.Has("Spiked Shield") && unit.UsesShield && unit.Parry && unit.Height is >= 1 and <= 3;

    // hits rules cause in return, each on its own line: Spiked Shield with the bearer's Str and AP without its weapon
    private static void HitBack(List<Reaction> reactions, List<(Pool, double)> losses, List<AttackLine> lines,
        Dice? dice)
    {
        foreach (var group in reactions.Where(r => r.Target is not null)
                     .GroupBy(r => (r.Side, r.Kind, r.From, r.Target, r.With)))
        {
            var (side, kind, from, target, given) = group.Key;
            var with = kind switch
            {
                "Spiked Shield" => from.Unit.Attacks.FirstOrDefault(a => !a.Tagged("Mount")) is { } row
                    ? Unarmed(row, Effect(from.Unit, row, false, false)) with { Rules = [] }
                    : null,
                "Sacred Aquila" => Plain(3, 0),
                "Acid Blood" or "Diseased" => Plain(3, 10, new RuleToken("Toxic Attacks", "")),
                "Burning Armour" => Plain(4, 0, new RuleToken("Flaming Attacks", "")),
                "Fire Rats" or "Furs on Fire!" => Plain(3, 0, new RuleToken("Flaming Attacks", "")),
                _ => given,
            };
            if (with is null) continue;
            var hits = group.Sum(r => r.Hits);
            var shot = Hit(with, hits, target!.Unit, true);
            var lost = Lost(dice, shot, hits);
            losses.Add((target, lost));
            lines.Add(new AttackLine(side, from.Unit.Name, kind, hits, shot.Hits, shot.Wounds, shot.Unsaved, lost,
                shot.Detail) { Automatic = true });
        }
    }

    private static Shot Hit(Effective e, double attacks, MeleeUnit target, bool automatic)
    {
        bool Has(string name) => e.Rules.Any(r => r.Is(name) && r.CountsAgainst(target));
        var hatred = Has("Hatred");
        bool Defends(string name) => target.Rules.Any(r => r.Is(name));
        var rerollOnes = Has("Reroll Ones");
        var p6Hit = 0.0;
        var ones = 0.0;
        var need = 7;
        double hits;
        string hitText;
        if (automatic)
        {
            hits = attacks;
            hitText = "auto hits, ";
        }
        else
        {
            need = Tables.ToHit(e.Off, target.Parry && !e.IgnoresParry && !Has("Ignore Parry")
                ? Math.Max(target.Def, e.Off)
                : target.Def);
            if (Has("Hit Bonus") || Defends("Easy to Hit")) need--;
            // Giant Slayer: its Crush Attack hits models of Height 5 better
            if (e.Crushing && target.Height >= 5 && Has("Giant Slayer")) need--;
            // a modifier with a limit comes after those without: Distracting, not if that makes it worse than 5+
            if (target.Has("Distracting") && need + 1 <= 5) need++;
            // "always hits on at least 3+"
            var atLeast = e.Rules.Where(r => r.Is("Hits At Least")).Select(r => r.SaveValue()).Min();
            if (atLeast is { } best) need = Math.Min(need, best);
            need = Math.Max(2, need);
            var chance = Tables.RollChance(need);
            p6Hit = hatred ? 1 / 6.0 + (1 - chance) / 6.0 : rerollOnes ? 7 / 36.0 : 1 / 6.0;
            if (hatred) chance = Tables.Reroll(chance);
            else if (rerollOnes) chance += chance / 6;
            hits = attacks * (chance + (e.Fury ? p6Hit : 0));
            // a 1 always fails, so a reroll of failed hits or of 1s rolls it again
            ones = attacks * (hatred || rerollOnes ? 1 / 36.0 : 1 / 6.0);
            hitText = $"hit {need}+, ";
        }

        // twice Poison Attacks: a 5 wounds as well
        var poison = e.Rules.Count(r => r.Is("Poison Attacks") && r.CountsAgainst(target));
        var autoWounds = poison > 0 && !automatic ? attacks * p6Hit * (poison > 1 ? 2 : 1) : 0;
        autoWounds = Math.Min(autoWounds, hits);
        var rolled = Math.Max(0, hits - autoWounds);
        var toxic = Has("Toxic Attacks") && !e.Crushing;
        var (str, armourPenetration) = toxic ? (3, 10) : (e.Str, e.AP);
        if (Defends("Max Strength 5")) str = Math.Min(5, str);
        var needWound = Tables.ToWound(str, target.Res);
        if (!automatic && Has("Artistry of Death")) needWound = Math.Max(2, needWound - 1);
        var pWound = Tables.RollChance(needWound);
        var pWound0 = pWound;
        // Resistance and Weakness, for all attacks or those named in the bracket
        bool Against(string name) => target.Rules.Any(r => r.Is(name)
            && (r.Args.Length == 0 || r.Args.Equals("Melee Attacks", StringComparison.OrdinalIgnoreCase) || Has(r.Args)));
        var resisted = Against("Resistance");
        var weak = Against("Weakness");
        var zeal = Has("Zeal") || weak;
        // a die is rerolled once: rerolling failures and successes cancel each other
        var rerollFailed = zeal && !resisted;
        var rerollPassed = resisted && !zeal;
        var six = 1 / 6.0;
        if (rerollFailed)
        {
            six += (1 - pWound0) / 6;
            pWound = Tables.Reroll(pWound);
        }
        else if (rerollPassed)
        {
            six = pWound0 / 6;
            pWound *= pWound0;
        }
        else if (rerollOnes) pWound += pWound / 6;

        var lethal = Has("Lethal Strike") ? rolled * six : 0;
        var wounds = autoWounds + rolled * pWound;

        // a Spear has 1 more Armour Penetration against Centauroid or Mount
        var ap = Math.Min(10, armourPenetration + (e.Spear && target.Mounted && !automatic ? 1 : 0));
        // "Armour can never be higher than 6"
        var needArmour = Tables.ArmourSave(Math.Min(6, target.Arm), ap);
        // Sheltering Standard: Armour Penetration up to 3 never takes the save below 6+
        if (needArmour > 6 && ap <= 3 && target.Arm > 0 && Defends("Sheltering Standard")) needArmour = 6;
        var armour = Tables.SaveChance(needArmour);
        // passed with a roll of 4 or more (Spiked Shield)
        var fourUp = Tables.SaveChance(Math.Max(4, needArmour));
        if (Defends("Reroll Armour"))
        {
            fourUp += (1 - armour) * fourUp;
            armour = Tables.Reroll(armour);
        }
        else if (Defends("Reroll Armour Ones"))
        {
            fourUp += fourUp / 6;
            armour += armour / 6;
        }
        var aegisNeed = Defends("No Aegis") ? 7 : target.Save("Aegis", e.Magical, e.Flaming);
        var walled = false;
        // Shield Wall: 6+, against charging models 5+
        if (!Defends("No Aegis") && Defends("Shield Wall") && target.UsesShield && target.Height is >= 1 and <= 3)
        {
            walled = (e.Charging ? 5 : 6) < aegisNeed;
            aegisNeed = Math.Min(aegisNeed, e.Charging ? 5 : 6);
        }
        var regenerationNeed = Defends("No Regeneration") ? 7 : target.Save("Regeneration", e.Magical, e.Flaming);
        // Sloth: Aegis (+1, max. 4+) against attacks without an Armour Save
        var sloth = Defends("Sloth") && !Defends("No Aegis") && target.Height is >= 1 and <= 4;
        var bareNeed = sloth && aegisNeed > 4 ? aegisNeed - 1 : aegisNeed;
        // Nobility: Aegis (5+, against no Armour Save)
        if (Defends("Nobility") && !Defends("No Aegis")) bareNeed = Math.Min(bareNeed, 5);
        var aegis = Tables.SpecialSaveChance(e.Divine ? 7 : aegisNeed);
        var bareAegis = Tables.SpecialSaveChance(e.Divine ? 7 : bareNeed);
        var regeneration = Tables.SpecialSaveChance(e.Flaming ? 7 : regenerationNeed);
        // only one Special Save per attack: the better one
        var special = Math.Max(needArmour >= 7 ? bareAegis : aegis, regeneration);
        var unsaved = (wounds - lethal) * (1 - armour) * (1 - special) + lethal * (1 - bareAegis);
        var wounding = e.Rules.Where(r => r.Is("Multiple Wounds") && r.CountsAgainst(target))
            .MaxBy(r => r.CappedAverage(target.Hp) ?? 1);
        var multiple = wounding?.CappedAverage(target.Hp) ?? 1;

        var regenerates = regenerationNeed < 7 && !e.Flaming && regeneration >= (needArmour >= 7 ? bareAegis : aegis);
        var acid = regenerates ? (wounds - lethal) * (1 - armour) * (1 - regeneration) * multiple : 0;
        var wallSaved = walled && !regenerates && needArmour < 7 ? (wounds - lethal) * (1 - armour) * aegis : 0;

        var saves = $"armour {Format(needArmour)}";
        var shownAegis = needArmour >= 7 ? bareNeed : aegisNeed;
        if (shownAegis < 7 && !e.Divine) saves += $", aegis {shownAegis}+";
        if (regenerationNeed < 7 && !e.Flaming) saves += $", regeneration {regenerationNeed}+";
        var detail = $"{hitText}wound {needWound}+, {saves}";
        var passed = (wounds - lethal) * fourUp;
        return new Shot(hits, wounds, unsaved, unsaved * multiple, detail, passed, ones, acid, wallSaved,
            wounding?.Outcomes(target.Hp) ?? [1]);
    }

    private static string Format(int need) => need >= 7 ? "-" : $"{need}+";

    // ---- score -----------------------------------------------------------------------------------------------

    private sealed record Points(IReadOnlyList<ScoreItem> Static, IReadOnlyList<ScoreItem> Casualty, double HpDealt)
    {
        public double Total => Static.Sum(i => i.Points) + Casualty.Sum(i => i.Points);
    }

    private static Points Score(MeleeSide side, List<Body> own, List<Body> enemy)
    {
        // the Static Combat Score is taken at the start of the round
        static bool Fought(Pool pool) => pool.Start > 1e-9;
        bool Brings(string rule) => own.SelectMany(b => b.Pools).Any(p => Fought(p) && p.Unit.Has(rule));
        var standards = own.Count(b => b.RankAndFile is { } rf && Fought(rf) && rf.Unit.Has("Standard Bearer"));
        var battleStandard = own.SelectMany(b => b.Pools).Any(c => Fought(c) && c.Unit.BattleStandard);
        List<ScoreItem> fixedScore =
        [
            new("Charge", side.Charging && !side.LaterRound ? 1 : 0),
            new("Rank Bonus", Math.Min(MaxRankBonus, own.Max(b => b.BonusRanks))),
            new("Standard Bearer", standards),
            new("Battle Standard Bearer", battleStandard ? 1 : 0),
            new("Banner of Shamut", Brings("Banner of Shamut") ? 1 : 0),
            new("Knight Banneret", Brings("Knight Banneret") ? 1 : 0),
        ];

        // Life is Cheap: the first two losses do not count
        var cheap = enemy.SelectMany(b => b.Pools).Where(p => p.Unit.Has("Life is Cheap")).Sum(p => p.HpLost);
        var dealt = enemy.SelectMany(b => b.Pools).Sum(p => p.HpLost) - Math.Min(2, cheap);
        List<ScoreItem> casualty =
        [
            new("Health Point losses caused on enemy units", Math.Round(dealt, 1)),
            new("Wiped enemy unit", enemy.Count(b => b.Wiped && !b.Gone)),
        ];
        return new Points(fixedScore, casualty, dealt);
    }

    private static SideOutcome Outcome(MeleeSide side, List<Body> own, List<Body> enemy, Points mine, Points theirs,
        bool lost)
    {
        // a Break Test takes whole numbers
        var difference = (int)Math.Round(theirs.Total - mine.Total, MidpointRounding.AwayFromZero);
        var units = own.Select(b => Unit(b, own, enemy, difference, lost)).ToList();
        var breaks = 1 - units.Aggregate(1.0, (all, u) => all * (1 - u.BreakChance));
        return new SideOutcome(side.Name, units, mine.Static, mine.Casualty, mine.Total, mine.HpDealt, breaks);
    }

    private static UnitOutcome Unit(Body body, List<Body> own, List<Body> enemy, int difference, bool lost)
    {
        var start = body.Pools.Sum(p => p.Start);
        var left = body.Pools.Sum(p => p.Models);
        var hpLost = body.Pools.Sum(p => p.HpLost);
        var test = lost && !body.Wiped ? TakeBreakTest(body, own, enemy, difference) : null;
        var breaks = test is null || test.HealthPointLosses is not null ? 0 : 1 - test.Passes;
        return new UnitOutcome(body.Name, start, left, hpLost, body.StartRanks, body.Wiped, breaks, test, body.Lead);
    }

    // a rule for some only, "(6", Insignificant)", "(General, Marshal)": by their rules, names or tags; a distance is not a condition
    private static bool Benefits(IReadOnlyList<MeleeUnit> models, RuleToken rule)
    {
        var qualities = rule.Parts().Where(p => !Regex.IsMatch(p, @"^\d+\s*[""”″']*$")).ToList();
        return qualities.Count == 0 || qualities.Any(q => models.Any(m => m.Has(q) || m.Attacks.Any(a => a.Tagged(q))
            || RuleName.Forms(m.Name).Contains(RuleName.Of(q))));
    }

    /// <summary>
    /// The rules of the Break Test. Ranks count as they are at the end of the Round of Combat. The units of one side
    /// in the comparison are taken to be in range of each other (Commanding Presence, Beacon of Courage).
    /// </summary>
    private static BreakTest TakeBreakTest(Body body, List<Body> own, List<Body> enemy, int difference)
    {
        var unit = body.Pools.Where(p => p.Alive).Select(p => p.Unit).ToList();
        var side = own.SelectMany(b => b.Pools).Where(p => p.Alive).Select(p => p.Unit).ToList();
        var rules = new List<BreakRule>();

        // "Any reference to a unit's Discipline means the highest Discipline among the unit's models."
        var discipline = unit.Max(u => u.Dis);
        var presence = side.SelectMany(u => u.Rules.Where(r => r.Is("Commanding Presence")).Select(r => (u.Dis, Rule: r)))
            .Where(x => Benefits(unit, x.Rule)).Select(x => x.Dis).DefaultIfEmpty(0).Max();
        if (presence > discipline)
        {
            discipline = presence;
            rules.Add(new BreakRule("Commanding Presence", "its Discipline is used"));
        }

        var ranks = body.Form.ProperRanks;
        var steady = ranks > enemy.Where(e => !e.Wiped).Select(e => e.Form.ProperRanks).DefaultIfEmpty(0).Max();
        var solid = ranks >= Tables.SolidRanks(body.Lead.Height);
        // Bodyguard (X): only for a Character that fulfils X; it gains Stubborn
        var guards = unit.SelectMany(u => u.Rules).Where(r => r.Is("Bodyguard")).ToList();
        var guarded = body.Characters.Any(c => c.Alive && guards.Any(g => Benefits([c.Unit], g)));
        var bodyguard = ranks > 0 && guarded;
        var steadfast = (steady && solid) || bodyguard;
        var stubborn = unit.Any(u => u.Has("Stubborn")) || guarded;
        var unstable = unit.All(u => u.Has("Unstable"));
        if (!unstable)
        {
            if (bodyguard) rules.Add(new BreakRule("Bodyguard", "counts as Steadfast"));
            if (steadfast) rules.Add(new BreakRule("Steadfast", "no modifier"));
            else if (steady) rules.Add(new BreakRule("Steady", "modifier at most −2"));
        }

        if (!unstable && steady && solid && unit.Any(u => u.Has("Life is Cheap")))
        {
            // "Discipline … can never be higher than 10"
            discipline = Math.Min(10, discipline + 2);
            rules.Add(new BreakRule("Life is Cheap", "+2 Discipline"));
        }

        var penalty = steadfast ? 0 : steady ? Math.Min(difference, 2) : difference;
        if (stubborn)
        {
            rules.Add(new BreakRule("Stubborn", unstable ? "losses halved" : "modifier halved"));
            penalty = (penalty + 1) / 2;
        }

        // "a unit containing Courageous must reroll failed Courage Tests"
        var courage = new[] { "Courageous", "Battle Fever" }.Where(r => unit.Any(u => u.Has(r))).ToList();
        if (side.Any(u => u.Has("Beacon of Courage") || u.BattleStandard)) courage.Add("Beacon of Courage");

        if (unstable)
        {
            var losses = stubborn ? (difference + 1) / 2 : difference;
            if (courage.Contains("Beacon of Courage"))
            {
                losses -= 1 + (steady ? 1 : 0) + (solid ? 1 : 0);
                rules.Add(new BreakRule("Beacon of Courage", "−1"));
                if (steady) rules.Add(new BreakRule("Steady", "−1"));
                if (solid) rules.Add(new BreakRule("Solid", "−1"));
            }

            rules.Add(new BreakRule("Unstable", "no test, loses Health Points"));
            return new BreakTest(discipline, difference, penalty, rules, false, 1, Math.Max(0, losses));
        }

        rules.AddRange(courage.Select(c => new BreakRule(c, "reroll if failed")));
        // Pride: Minimised, the lowest two of three dice
        var minimised = unit.Any(u => u.Has("Pride"));
        if (minimised) rules.Add(new BreakRule("Pride", "lowest 2 of 3D6"));
        var passes = minimised ? Tables.MinimisedAtMost(discipline - penalty) : Tables.TwoDiceAtMost(discipline - penalty);
        if (courage.Count > 0) passes = Tables.Reroll(passes);
        return new BreakTest(discipline, difference, penalty, rules, courage.Count > 0, passes, null);
    }
}
