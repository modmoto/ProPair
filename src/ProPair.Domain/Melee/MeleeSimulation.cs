using System.Globalization;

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
    bool Wiped, double BreakChance, string Note, MeleeUnit Lead);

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
        "Every unit is in contact with the whole front of the enemy; attacks are split by frontage.",
        "One Round of Combat (the first, or a later one without charge, Impact Hits and First Strike): First Strike counts in the first only, no pursuit, no terrain, no flank or rear.",
        "Impact Hits and Stomp Attack are made by the models of the front rank.",
        "Break Test: 2D6 at most Discipline minus the score difference.",
    ];

    public static MeleeResult Run(MeleeSide a, MeleeSide b)
    {
        var sideA = Body.Build(a);
        var sideB = Body.Build(b);
        var steps = new List<StepResult>();
        foreach (var body in sideA.Concat(sideB)) body.Reform();
        ChooseSupport(a, sideA, sideB);
        ChooseSupport(b, sideB, sideA);

        foreach (var agility in Agilities())
        {
            foreach (var body in sideA.Concat(sideB)) body.Reform();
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
        var scoreA = Score(a, sideA, sideB);
        var scoreB = Score(b, sideB, sideA);
        var winner = Math.Abs(scoreA.Total - scoreB.Total) < 0.05 ? "Draw" : scoreA.Total > scoreB.Total ? "A" : "B";
        var outcomeA = Outcome(a, sideA, sideB, scoreA, scoreB, winner != "A" && winner != "Draw");
        var outcomeB = Outcome(b, sideB, sideA, scoreB, scoreA, winner != "B" && winner != "Draw");
        var notConsidered = a.Units.Concat(b.Units).SelectMany(u => RuleEffects.NotConsidered(u.Unit))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        return new MeleeResult(steps, outcomeA, outcomeB, winner, notConsidered, Assumptions);
    }

    /// <summary>The formation a unit of side <paramref name="own"/> starts with, and the attacks it makes in it.</summary>
    /// <returns>Null for a unit that is not the rank and file of its side.</returns>
    public static FormationPreview? Preview(MeleeSide own, MeleeSide enemy, MeleeUnit unit)
    {
        var bodies = Body.Build(own);
        var body = bodies.FirstOrDefault(b => ReferenceEquals(b.RankAndFile?.Unit, unit));
        if (body is null) return null;
        ChooseSupport(own, bodies, Body.Build(enemy));
        var attacks = body.Pools.Sum(pool => pool.Unit.Attacks.Sum(row =>
            Attacks(body, pool, row, Effect(pool.Unit, row, own.Charging && !own.LaterRound, !own.LaterRound))));

        var joined = body.Characters.Where(c => c.InFormation).ToList();
        var ranks = body.Form.RankAndFilePerRank
            .Select((models, rank) => new FormationRank(joined.Where(c => c.Ranks > rank).Sum(c => c.Files), models))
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
        public double Start { get; } = models;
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
            Form = Formation.Of(Width, rf.Height, rf.Base, (int)Math.Round(RankAndFile.Models), inside, beside,
                rf.Has("Light Troops"), Lance ? 3 : null);
        }

        /// <summary>How much of the enemy's attacks this part of the body takes: its share of the front.</summary>
        public IEnumerable<(Pool Pool, double Weight)> Targets()
        {
            if (RankAndFile is { Alive: true } && Form.RankAndFilePerRank.Count > 0)
                yield return (RankAndFile, Form.RankAndFilePerRank[0]);
            foreach (var c in Characters.Where(c => c.Alive))
                yield return (c, (c.InFormation ? c.Files : 1) * Math.Min(1, c.Models));
        }
    }

    // ---- attacks ---------------------------------------------------------------------------------------------

    private sealed record Effective(int Att, int Off, int Str, int AP, int Agi, bool Hatred, bool Zeal, bool Fury,
        bool Poison, bool Lethal, bool Divine, bool Flaming, bool Magical, bool Toxic, double MultipleWounds, double Impact,
        double Stomp, int ExtraRanks, bool IgnoresParry);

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
        return new Effective(Math.Max(0, att), Math.Clamp(off, 0, 10), Math.Clamp(str, 0, 10), Math.Clamp(ap, 0, 10),
            Math.Clamp(agi, 0, 10), Has("Hatred"), Has("Zeal"), Has("Fury"), Has("Poison Attacks"), Has("Lethal Strike"),
            Has("Divine Attacks"), Has("Flaming Attacks"), Has("Magical Attacks"), Has("Toxic Attacks"), Value("Multiple Wounds"),
            charging ? Value("Impact Hits") : 0, Value("Stomp Attack"), ExtraRanks(rules), Has("Paired Weapons"));
    }

    /// <summary>Extra ranks that fight: Fight in Extra Rank (X), Spear 1.</summary>
    private static int ExtraRanks(List<RuleToken> rules) => (int)Math.Max(
        rules.Where(r => r.Is("Fight in Extra Rank")).Select(r => r.Average() ?? 1).DefaultIfEmpty(0).Max(),
        rules.Any(r => r.Is("Spear") || r.Is("Spear and Shield")) ? 1 : 0);

    /// <summary>Highest Agility Step first: Impact Hits at 10, Stomp Attack at 0.</summary>
    private static IEnumerable<int> Agilities() => Enumerable.Range(0, ImpactStep + 1).Reverse();

    private static void Fight(MeleeSide side, List<Body> own, List<Body> enemy, int agility,
        List<(Pool, double)> losses, List<AttackLine> lines)
    {
        foreach (var body in own)
        {
            var formation = body.Form;
            foreach (var pool in body.Pools.Where(p => p.Alive))
            {
                var unit = pool.Unit;
                var isRankAndFile = ReferenceEquals(pool, body.RankAndFile);
                var front = isRankAndFile ? FrontModels(formation, 0) : Math.Min(1, pool.Models);
                foreach (var row in unit.Attacks)
                {
                    var e = Effect(unit, row, side.Charging && !side.LaterRound, !side.LaterRound);
                    var source = row.Name.Length > 0 ? row.Name : unit.Name;
                    if (e.Agi == agility && e.Att > 0)
                    {
                        var attacks = Attacks(body, pool, row, e);
                        if (attacks > 0) Resolve(side.Name, source, "Attacks", e, attacks, false, enemy, losses, lines);
                    }

                    if (agility == ImpactStep && e.Impact > 0 && front > 0)
                        Resolve(side.Name, source, "Impact Hits", e, front * e.Impact, true, enemy, losses, lines);
                    if (agility == StompStep && e.Stomp > 0 && front > 0)
                        Resolve(side.Name, source, "Stomp Attack", e with { }, front * e.Stomp, true, enemy, losses,
                            lines, onlySmall: true);
                }
            }
        }
    }

    private static double FrontModels(Formation formation, int rank) =>
        rank < formation.RankAndFilePerRank.Count ? formation.RankAndFilePerRank[rank] : 0;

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
            ? FrontModels(body.Form, 0) * e.Att
                + SupportingAttacks(body.Form, pool, row, e, body.Lance && body.Width == 3 ? 2 : 0)
            : Math.Min(1, pool.Models) * e.Att;

    private static double SupportingAttacks(Formation formation, Pool pool, MeleeAttackRow row, Effective e, int lanceRanks) =>
        Enumerable.Range(1, 1 + e.ExtraRanks + lanceRanks).Sum(rank => FrontModels(formation, rank))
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

        var autoWounds = e.Poison && !automatic ? attacks * p6Hit : 0;
        var rolled = Math.Max(0, hits - autoWounds);
        var needWound = Tables.ToWound(e.Str, target.Res);
        var pWound = Tables.RollChance(needWound);
        var pWound0 = pWound;
        if (e.Zeal) pWound = Tables.Reroll(pWound);
        var lethal = e.Lethal ? rolled * (e.Zeal ? 1 / 6.0 + (1 - pWound0) / 6.0 : 1 / 6.0) : 0;
        var wounds = autoWounds + rolled * pWound;

        var armour = Tables.SaveChance(Tables.ArmourSave(target.Arm, e.AP));
        var aegis = Tables.SpecialSaveChance(e.Divine ? 7 : target.Save("Aegis", e.Magical, e.Flaming));
        var regeneration = Tables.SpecialSaveChance(e.Flaming ? 7 : target.Save("Regeneration", e.Magical, e.Flaming));
        // only one Special Save per attack: the better one
        var special = Math.Max(aegis, regeneration);
        var unsaved = (wounds - lethal) * (1 - armour) * (1 - special) + lethal * (1 - aegis);
        var multiple = e.MultipleWounds > 0 ? Math.Min(e.MultipleWounds, target.Hp) : 1;

        var saves = $"armour {Format(Tables.ArmourSave(target.Arm, e.AP))}";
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
        var battleStandard = own.SelectMany(b => b.Characters).Any(c => c.Unit.Has("Battle Standard Bearer"));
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
            new("Wiped enemy unit", enemy.Count(b => b.Wiped)),
        ];
        return new Points(fixedScore, casualty, dealt);
    }

    private static SideOutcome Outcome(MeleeSide side, List<Body> own, List<Body> enemy, Points mine, Points theirs,
        bool lost)
    {
        // a Break Test takes whole numbers
        var difference = (int)Math.Round(theirs.Total - mine.Total, MidpointRounding.AwayFromZero);
        var units = own.Select(b => Unit(b, enemy, lost ? difference : 0, lost)).ToList();
        var breaks = 1 - units.Aggregate(1.0, (all, u) => all * (1 - u.BreakChance));
        return new SideOutcome(side.Name, units, mine.Static, mine.Casualty, mine.Total, mine.HpDealt, breaks);
    }

    private static UnitOutcome Unit(Body body, List<Body> enemy, int difference, bool lost)
    {
        var rf = body.RankAndFile;
        var start = body.Pools.Sum(p => p.Start);
        var left = body.Pools.Sum(p => p.Models);
        var hpLost = body.Pools.Sum(p => p.HpLost);
        var chance = 0.0;
        var note = "";
        if (lost && !body.Wiped)
        {
            var lead = body.Lead;
            var modifier = difference;
            var steady = body.StartRanks > enemy.Max(e => e.StartRanks);
            var solid = body.StartRanks >= Tables.SolidRanks(lead.Height);
            if (steady) modifier = Math.Min(modifier, 2);
            if (steady && solid && body.StartRanks > 0) modifier = 0;
            if (lead.Has("Stubborn")) modifier = (modifier + 1) / 2;

            if (lead.Has("Unstable"))
            {
                note = $"Unstable: loses {modifier.ToString(CultureInfo.InvariantCulture)} wounds instead of a Break Test";
            }
            else
            {
                var pass = Tables.TwoDiceAtMost(lead.Dis - modifier);
                if (lead.Has("Courageous")) pass = Tables.Reroll(pass);
                chance = 1 - pass;
                note = $"Break Test: Discipline {lead.Dis}, modifier -{modifier}";
            }
        }

        return new UnitOutcome(body.Name, start, left, hpLost, body.StartRanks, body.Wiped, chance, note, body.Lead);
    }
}
