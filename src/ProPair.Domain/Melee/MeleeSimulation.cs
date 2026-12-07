namespace ProPair.Domain.Melee;

/// <param name="Width">Models side by side; null: a full rank for the unit's Height. Not used for characters.</param>
public sealed record SideUnit(MeleeUnit Unit, int? Width = null);

/// <summary>Units and characters of one side. Characters join the first unit of the side.</summary>
public sealed record MeleeSide(string Name, IReadOnlyList<SideUnit> Units, bool Charging, bool LaterRound = false);

/// <summary>What one source (a unit's attack row, a special attack) did at one Agility Step, over all targets.</summary>
/// <param name="Wounds">Wounds before saves; Unsaved after armour and special saves; HpLost after Multiple Wounds.</param>
/// <param name="Detail">The numbers behind it, e.g. "hit 3+, wound 4+, armour 5+".</param>
public sealed record AttackLine(string Side, string Source, string Kind, double Attacks, double Hits, double Wounds,
    double Unsaved, double HpLost, string Detail);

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
    IReadOnlyList<string> NotConsidered, IReadOnlyList<string> Assumptions);

/// <summary>
/// One Round of Combat of two sides, with average values: attacks by Agility Step, highest first (charging +1 Agility),
/// simultaneous within a step; casualties leave after the step, so the side that strikes first gives the enemy fewer
/// attacks in the later steps. Then the Combat Score and the Break Tests of the losing side.
/// </summary>
public static class MeleeSimulation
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
        var sideA = Body.Build(a);
        var sideB = Body.Build(b);
        if (a.LaterRound || b.LaterRound) FightFirstRound(a, b, sideA, sideB);
        var steps = Strike(a, b, sideA, sideB);
        var scoreA = Score(a, sideA, sideB);
        var scoreB = Score(b, sideB, sideA);
        // less than half a point apart is a draw: nobody tests
        var winner = Math.Abs(scoreA.Total - scoreB.Total) < 0.5 ? "Draw" : scoreA.Total > scoreB.Total ? "A" : "B";
        var outcomeA = Outcome(a, sideA, sideB, scoreA, scoreB, winner != "A" && winner != "Draw");
        var outcomeB = Outcome(b, sideB, sideA, scoreB, scoreA, winner != "B" && winner != "Draw");
        var notConsidered = a.Units.Concat(b.Units).SelectMany(u => RuleEffects.NotConsidered(u.Unit))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        return new MeleeResult(steps, outcomeA, outcomeB, winner, notConsidered, Assumptions);
    }

    /// <summary>All attacks of one Round of Combat; returns what happened at each Agility Step.</summary>
    private static List<StepResult> Strike(MeleeSide a, MeleeSide b, List<Body> sideA, List<Body> sideB)
    {
        var steps = new List<StepResult>();
        foreach (var body in sideA.Concat(sideB)) body.Reform();
        ChooseSupport(a, sideA, sideB);
        ChooseSupport(b, sideB, sideA);

        foreach (var agility in Agilities())
        {
            foreach (var body in sideA.Concat(sideB)) body.Reform();
            Body.Touch(sideA, sideB);
            Body.Touch(sideB, sideA);
            var losses = new List<(Pool Pool, double Hp)>();
            var lines = new List<AttackLine>();
            Fight(a, sideA, sideB, agility, losses, lines);
            Fight(b, sideB, sideA, agility, losses, lines);
            if (lines.Count == 0) continue;
            // simultaneous: only now do the casualties leave
            foreach (var (pool, hp) in losses)
            {
                var lost = Math.Min(pool.HpLeft, hp);
                pool.HpLeft -= lost;
                pool.HpLost += lost;
            }

            steps.Add(new StepResult(agility, lines));
        }

        foreach (var body in sideA.Concat(sideB)) body.Reform();
        return steps;
    }

    /// <summary>
    /// Before a later round: the first one is fought with its charge, the loser is taken to hold, and the survivors
    /// are what the next round starts with.
    /// </summary>
    private static void FightFirstRound(MeleeSide a, MeleeSide b, List<Body> sideA, List<Body> sideB)
    {
        var first = a with { LaterRound = false };
        var second = b with { LaterRound = false };
        Strike(first, second, sideA, sideB);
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
    }

    /// <summary>The formation a unit of side <paramref name="own"/> starts with, and the attacks it makes in it.</summary>
    /// <returns>Null for a unit that is not the rank and file of its side.</returns>
    public static FormationPreview? Preview(MeleeSide own, MeleeSide enemy, MeleeUnit unit)
    {
        var bodies = Body.Build(own);
        var body = bodies.FirstOrDefault(b => ReferenceEquals(b.RankAndFile?.Unit, unit));
        if (body is null) return null;
        var opponents = Body.Build(enemy);
        if (own.LaterRound) FightFirstRound(own, enemy, bodies, opponents);
        ChooseSupport(own, bodies, opponents);
        Body.Touch(bodies, opponents);
        var attacks = body.Pools.Sum(pool => pool.Unit.Attacks.Sum(row =>
            Attacks(body, pool, row, Effect(pool.Unit, row, own.Charging && !own.LaterRound, !own.LaterRound))));

        var joined = body.Characters.Where(c => c.InFormation).ToList();
        var ranks = body.Form.RankAndFilePerRank
            .Select((models, rank) => new FormationRank(joined.Where(c => c.Ranks > rank).Sum(c => c.Files),
                (int)Math.Round(models)))
            .Where(rank => rank.Characters + rank.Models > 0)
            .ToList();
        return new FormationPreview(body.Width, ranks, body.Form.ProperRanks, attacks);
    }

    // ---- state ----------------------------------------------------------------------------------------------

    private sealed class Pool(MeleeUnit unit, int models)
    {
        public MeleeUnit Unit => unit;
        public double HpLeft { get; set; } = (double)models * unit.Hp;
        public double HpLost { get; set; }
        public double Models => HpLeft / unit.Hp;
        public double Start { get; set; } = models;
        public bool Alive => HpLeft > 0.0001;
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
        public Pool? RankAndFile { get; init; }
        public List<Pool> Characters { get; } = [];
        public int Width { get; init; }
        public Formation Form { get; private set; } = new(1, [], 0, 1);
        public int StartRanks { get; private set; }
        public IEnumerable<Pool> Pools => (RankAndFile is null ? [] : new[] { RankAndFile }).Concat(Characters);
        public bool Wiped => Pools.All(p => !p.Alive);
        public double HpLeft => Pools.Sum(p => p.HpLeft);
        public MeleeUnit Lead => (RankAndFile ?? Characters[0]).Unit;

        /// <summary>"A unit entirely with Lance Formation."</summary>
        public bool Lance => RankAndFile is not null && Pools.All(p => p.Unit.LanceFormation);

        /// <summary>Lance Formation never counts more than one Proper Rank for Rank Bonus.</summary>
        public int BonusRanks => Lance ? Math.Min(1, StartRanks) : StartRanks;

        public static List<Body> Build(MeleeSide side)
        {
            var bodies = new List<Body>();
            var characters = side.Units.Where(u => u.Unit.Character).ToList();
            foreach (var u in side.Units.Where(u => !u.Unit.Character))
                bodies.Add(new Body
                {
                    Name = u.Unit.Name,
                    RankAndFile = new Pool(u.Unit, u.Unit.Models),
                    Width = u.Width ?? u.Unit.DefaultWidth,
                });

            if (bodies.Count == 0)
                foreach (var c in characters)
                    bodies.Add(new Body { Name = c.Unit.Name, Width = 1, Characters = { new Pool(c.Unit, 1) } });
            else
                foreach (var c in characters)
                    bodies[0].Characters.Add(new Pool(c.Unit, 1));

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
                if (body.Characters.Count > 0 && body.RankAndFile is not null)
                    body.Name += " + " + string.Join(", ", body.Characters.Select(c => c.Unit.Name));
                body.Reform();
                body.StartRanks = body.Form.ProperRanks;
            }

            return bodies;
        }

        /// <summary>Wiped before this round, so it gives the enemy nothing any more.</summary>
        public bool Gone { get; private set; }

        public void StartNextRound()
        {
            Reform();
            Gone = Wiped;
            StartRanks = Form.ProperRanks;
            foreach (var pool in Pools)
            {
                pool.Start = pool.Models;
                pool.HpLost = 0;
                pool.Support.Clear();
            }
        }

        /// <summary>Files of the front rank that touch the enemy; null: all of them.</summary>
        private int? _contact;

        /// <summary>Width of the front in mm; 0 if a base is unknown.</summary>
        private int Frontage()
        {
            if (Wiped) return 0;
            if (RankAndFile is null) return Characters.Where(c => c.Alive).Sum(c => c.Unit.Base.Width);
            var beside = Characters.Where(c => c.Alive && !c.InFormation).ToList();
            var files = Form.FrontFiles - Math.Min(2, beside.Count);
            return files * RankAndFile.Unit.Base.Width + beside.Sum(c => c.Unit.Base.Width);
        }

        /// <summary>
        /// Only models touching the enemy fight: those across its front and one at each corner. With several units on
        /// one side the enemy's front is shared between them by their width.
        /// </summary>
        public static void Touch(List<Body> own, List<Body> enemy)
        {
            var ours = own.Sum(b => b.Frontage());
            var theirs = enemy.Sum(b => b.Frontage());
            foreach (var body in own)
            {
                var width = body.RankAndFile?.Unit.Base.Width ?? 0;
                body._contact = ours > 0 && theirs > 0 && width > 0
                    ? (int)((long)theirs * body.Frontage() / ours / width) + 2
                    : null;
            }
        }

        /// <summary>Rank-and-file models of this rank that fight; characters in the front take their places first.</summary>
        public double Fighting(int rank)
        {
            if (rank >= Form.RankAndFilePerRank.Count) return 0;
            var models = Form.RankAndFilePerRank[rank];
            if (_contact is not { } files) return models;
            if (rank == 0) files -= Characters.Where(c => c.Alive && c.InFormation).Sum(c => c.Files);
            return Math.Clamp((double)files, 0, models);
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

    private sealed record Effective(int Att, int Off, int Str, int AP, int Agi, bool Hatred, bool Zeal, bool Fury,
        bool Poison, bool Lethal, bool Divine, bool Flaming, bool Magical, bool Toxic, RuleToken? MultipleWounds,
        double Impact, double Stomp, int ExtraRanks, bool IgnoresParry, bool DoublePoison, bool Spear);

    private static Effective Effect(MeleeUnit unit, MeleeAttackRow row, bool charging, bool firstRound)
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

        bool Has(string name) => rules.Any(r => r.Is(name) && !r.Conditional);
        double Value(string name) => rules.Where(r => r.Is(name) && !r.Conditional).Select(r => r.Average() ?? 0)
            .DefaultIfEmpty(0).Max();
        if (Has("Toxic Attacks")) (str, ap) = (3, 10);
        // Great Weapon "always Agi 0": not even the charge raises it. With Elven Finesse it is -1 Agility instead.
        if (Has("Great Weapon"))
            agi = Has("Elven Finesse") ? row.PrintedAgi - 1 + (charging ? 1 : 0) : 0;
        return new Effective(Math.Max(0, att), Math.Clamp(off, 0, 10), Math.Clamp(str, 0, 10), Math.Clamp(ap, 0, 10),
            Math.Clamp(agi, 0, 10), Has("Hatred"), Has("Zeal"), Has("Fury"), Has("Poison Attacks"), Has("Lethal Strike"),
            Has("Divine Attacks"), Has("Flaming Attacks"), Has("Magical Attacks"), Has("Toxic Attacks"),
            rules.Where(r => r.Is("Multiple Wounds") && !r.Conditional).MaxBy(r => r.Average() ?? 0),
            charging ? Value("Impact Hits") : 0, Value("Stomp Attack"), ExtraRanks(rules), Has("Paired Weapons"),
            rules.Count(r => r.Is("Poison Attacks") && !r.Conditional) > 1, IsSpear(rules));
    }

    /// <summary>Extra ranks that fight: every Fight in Extra Rank counts, a Spear brings one.</summary>
    private static int ExtraRanks(List<RuleToken> rules) =>
        (int)rules.Where(r => r.Is("Fight in Extra Rank") && !r.Conditional).Sum(r => r.Average() ?? 1)
        + (IsSpear(rules) ? 1 : 0);

    private static bool IsSpear(List<RuleToken> rules) => rules.Any(r => r.Is("Spear") || r.Is("Spear and Shield"));

    /// <summary>Highest Agility Step first: Impact Hits at 10, Stomp Attack at 0.</summary>
    private static IEnumerable<int> Agilities() => Enumerable.Range(0, ImpactStep + 1).Reverse();

    /// <summary>Only one part of a model makes Impact Hits or a Stomp Attack: the one that hurts most.</summary>
    private static MeleeAttackRow? SpecialPart(MeleeSide side, MeleeUnit unit, List<Body> enemy, Func<Effective, double> hits)
    {
        var targets = enemy.SelectMany(b => b.Targets()).ToList();
        return unit.Attacks
            .Select(row => (Row: row, E: Effect(unit, row, side.Charging && !side.LaterRound, !side.LaterRound)))
            .Where(x => hits(x.E) > 0)
            .OrderByDescending(x => targets.Sum(t => Hit(x.E, hits(x.E) * t.Weight, t.Pool.Unit, true).HpLost))
            .Select(x => x.Row)
            .FirstOrDefault();
    }

    private static void Fight(MeleeSide side, List<Body> own, List<Body> enemy, int agility,
        List<(Pool, double)> losses, List<AttackLine> lines)
    {
        foreach (var body in own)
        {
            foreach (var pool in body.Pools.Where(p => p.Alive))
            {
                var unit = pool.Unit;
                var isRankAndFile = ReferenceEquals(pool, body.RankAndFile);
                var front = isRankAndFile ? body.Fighting(0) : 1;
                var impact = SpecialPart(side, unit, enemy, e => e.Impact);
                var stomp = SpecialPart(side, unit, enemy, e => e.Stomp);
                foreach (var row in unit.Attacks)
                {
                    var e = Effect(unit, row, side.Charging && !side.LaterRound, !side.LaterRound);
                    var source = row.Name.Length > 0 ? row.Name : unit.Name;
                    if (e.Agi == agility && e.Att > 0)
                    {
                        var attacks = Attacks(body, pool, row, e);
                        if (attacks > 0) Resolve(side.Name, source, "Attacks", e, attacks, false, enemy, losses, lines);
                    }

                    if (agility == ImpactStep && ReferenceEquals(row, impact) && front > 0)
                        Resolve(side.Name, source, "Impact Hits", e, front * e.Impact, true, enemy, losses, lines);
                    if (agility == StompStep && ReferenceEquals(row, stomp) && front > 0)
                        Resolve(side.Name, source, "Stomp Attack", e with { }, front * e.Stomp, true, enemy, losses,
                            lines, onlySmall: true);
                }
            }
        }
    }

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
            var best = pool.Unit.Attacks
                .Select(row => (Row: row, E: Effect(pool.Unit, row, side.Charging && !side.LaterRound, !side.LaterRound)))
                .OrderByDescending(x => total <= 0 ? 0 : targets.Sum(t => Hit(x.E, t.Weight, t.Pool.Unit, false).HpLost))
                .ThenByDescending(x => x.E.Str).ThenByDescending(x => x.E.AP);
            foreach (var (row, e) in best)
            {
                var attacks = Math.Min(e.Att, left);
                pool.Support[row] = attacks;
                left -= attacks;
            }
        }
    }

    private static double Attacks(Body body, Pool pool, MeleeAttackRow row, Effective e) =>
        ReferenceEquals(pool, body.RankAndFile)
            ? body.Fighting(0) * e.Att
                // Lance Formation: two extra ranks for every model with it, in a unit exactly three wide
                + SupportingAttacks(body, pool, row, e, pool.Unit.LanceFormation && body.Width == 3 ? 2 : 0)
            : pool.Alive ? e.Att : 0;

    private static double SupportingAttacks(Body body, Pool pool, MeleeAttackRow row, Effective e, int lanceRanks) =>
        Enumerable.Range(1, 1 + e.ExtraRanks + lanceRanks).Sum(body.Fighting)
        * pool.Support.GetValueOrDefault(row);

    private static void Resolve(string side, string source, string kind, Effective e, double attacks, bool automatic,
        List<Body> enemy, List<(Pool, double)> losses, List<AttackLine> lines, bool onlySmall = false)
    {
        var targets = enemy.SelectMany(b => b.Targets().Select(t => (Body: b, t.Pool, t.Weight)))
            .Where(t => !onlySmall || t.Pool.Unit.Height <= 1).ToList();
        // a body's share of the front, then the part of it inside the body
        var bodyWeight = targets.GroupBy(t => t.Body).ToDictionary(g => g.Key, g => (double)g.Key.Form.FrontFiles);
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
                hpLost += r.HpLost;
                if (detail.Length == 0) detail = r.Detail;
                losses.Add((t.Pool, r.HpLost));
            }
        }

        lines.Add(new AttackLine(side, source, kind, attacks, hits, wounds, unsaved, hpLost, detail));
    }

    private sealed record Shot(double Hits, double Wounds, double Unsaved, double HpLost, string Detail);

    private static Shot Hit(Effective e, double attacks, MeleeUnit target, bool automatic)
    {
        var p6Hit = 0.0;
        double hits;
        string hitText;
        if (automatic)
        {
            hits = attacks;
            hitText = "hits";
        }
        else
        {
            var need = Tables.ToHit(e.Off, target.Parry && !e.IgnoresParry ? Math.Max(target.Def, e.Off) : target.Def);
            // Distracting: -1 to hit, not if that makes it worse than 5+
            if (target.Has("Distracting") && need + 1 <= 5) need++;
            var chance = Tables.RollChance(need);
            p6Hit = e.Hatred ? 1 / 6.0 + (1 - chance) / 6.0 : 1 / 6.0;
            if (e.Hatred) chance = Tables.Reroll(chance);
            hits = attacks * (chance + (e.Fury ? p6Hit : 0));
            hitText = $"hit {need}+";
        }

        // twice Poison Attacks: a 5 wounds as well
        var autoWounds = e.Poison && !automatic ? attacks * p6Hit * (e.DoublePoison ? 2 : 1) : 0;
        autoWounds = Math.Min(autoWounds, hits);
        var rolled = Math.Max(0, hits - autoWounds);
        var needWound = Tables.ToWound(e.Str, target.Res);
        var pWound = Tables.RollChance(needWound);
        var pWound0 = pWound;
        if (e.Zeal) pWound = Tables.Reroll(pWound);
        var lethal = e.Lethal ? rolled * (e.Zeal ? 1 / 6.0 + (1 - pWound0) / 6.0 : 1 / 6.0) : 0;
        var wounds = autoWounds + rolled * pWound;

        // a Spear has 1 more Armour Penetration against Centauroid or Mount
        var ap = Math.Min(10, e.AP + (e.Spear && target.Mounted && !automatic ? 1 : 0));
        var armour = Tables.SaveChance(Tables.ArmourSave(target.Arm, ap));
        var aegis = Tables.SpecialSaveChance(e.Divine ? 7 : target.Save("Aegis", e.Magical, e.Flaming));
        var regeneration = Tables.SpecialSaveChance(e.Flaming ? 7 : target.Save("Regeneration", e.Magical, e.Flaming));
        // only one Special Save per attack: the better one
        var special = Math.Max(aegis, regeneration);
        var unsaved = (wounds - lethal) * (1 - armour) * (1 - special) + lethal * (1 - aegis);
        var multiple = e.MultipleWounds?.CappedAverage(target.Hp) ?? 1;

        var saves = $"armour {Format(Tables.ArmourSave(target.Arm, ap))}";
        if (target.Save("Aegis", e.Magical, e.Flaming) < 7 && !e.Divine) saves += $", aegis {target.Save("Aegis", e.Magical, e.Flaming)}+";
        if (target.Save("Regeneration", e.Magical, e.Flaming) < 7 && !e.Flaming) saves += $", regeneration {target.Save("Regeneration", e.Magical, e.Flaming)}+";
        var detail = $"{hitText}, wound {needWound}+, {saves}";
        return new Shot(hits, wounds, unsaved, unsaved * multiple, detail);
    }

    private static string Format(int need) => need >= 7 ? "-" : $"{need}+";

    // ---- score -----------------------------------------------------------------------------------------------

    private sealed record Points(IReadOnlyList<ScoreItem> Static, IReadOnlyList<ScoreItem> Casualty, double HpDealt)
    {
        public double Total => Static.Sum(i => i.Points) + Casualty.Sum(i => i.Points);
    }

    private static Points Score(MeleeSide side, List<Body> own, List<Body> enemy)
    {
        var standards = own.Count(b => b.RankAndFile is not null && b.RankAndFile.Unit.Has("Standard Bearer"));
        var battleStandard = own.SelectMany(b => b.Pools).Any(c => c.Alive && c.Unit.BattleStandard);
        List<ScoreItem> fixedScore =
        [
            new("Charge", side.Charging && !side.LaterRound ? 1 : 0),
            new("Rank Bonus", Math.Min(MaxRankBonus, own.Max(b => b.BonusRanks))),
            new("Standard Bearer", standards),
            new("Battle Standard Bearer", battleStandard ? 1 : 0),
        ];

        var dealt = enemy.SelectMany(b => b.Pools).Sum(p => p.HpLost);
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
        var presence = side.Where(u => u.Has("Commanding Presence")).Select(u => u.Dis).DefaultIfEmpty(0).Max();
        if (presence > discipline)
        {
            discipline = presence;
            rules.Add(new BreakRule("Commanding Presence", "its Discipline is used"));
        }

        var ranks = body.Form.ProperRanks;
        var steady = ranks > enemy.Where(e => !e.Wiped).Select(e => e.Form.ProperRanks).DefaultIfEmpty(0).Max();
        var solid = ranks >= Tables.SolidRanks(body.Lead.Height);
        var bodyguard = ranks > 0 && body.Characters.Any(c => c.Alive) && unit.Any(u => u.Has("Bodyguard"));
        var steadfast = (steady && solid) || bodyguard;
        var stubborn = unit.Any(u => u.Has("Stubborn"));
        var unstable = unit.All(u => u.Has("Unstable"));
        if (!unstable)
        {
            if (bodyguard) rules.Add(new BreakRule("Bodyguard", "counts as Steadfast"));
            if (steadfast) rules.Add(new BreakRule("Steadfast", "no modifier"));
            else if (steady) rules.Add(new BreakRule("Steady", "modifier at most −2"));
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
        var passes = Tables.TwoDiceAtMost(discipline - penalty);
        if (courage.Count > 0) passes = Tables.Reroll(passes);
        return new BreakTest(discipline, difference, penalty, rules, courage.Count > 0, passes, null);
    }
}
