using ProPair.Domain.Melee;
using ProPair.Domain.Rules;

namespace ProPair.Domain.Tests;

public class MeleeTests
{
    private static MeleeUnit Unit(string name, int models, int att = 1, int off = 4, int str = 4, int ap = 0, int agi = 3,
        int hp = 1, int def = 4, int res = 4, int arm = 0, int dis = 8, int height = 1, bool character = false,
        string baseSize = "25×25", params string[] rules) =>
        new(name, character, models, height, ModelBase.Parse(baseSize), hp, def, res, arm, dis,
            [new MeleeAttackRow(name, att, off, str, ap, agi, [])], rules.Select(RuleToken.Parse).ToList(),
            rules.Select(RuleToken.Parse).ToList(), []);

    private static MeleeSide Side(string name, bool charging, params SideUnit[] units) => new(name, units, charging);

    [Fact]
    public void ALaterRoundKeepsTheWoundsOfTheFirstAndNamesTheRulesOfTheLosersTest()
    {
        var a = Side("A", true, new SideUnit(Unit("Knights", 10, att: 5, str: 6)));
        var b = Side("B", false, new SideUnit(Unit("Levies", 30, str: 3, rules: "Stubborn")));

        Assert.Null(MeleeSimulation.Run(a, b).FirstRound);
        var later = MeleeSimulation.Run(a with { LaterRound = true }, b with { LaterRound = true });
        var summary = ProPair.Domain.Preparations.CombatSummary.Of(later);

        Assert.True(summary.FirstWoundsOnThem > 0);
        Assert.Contains("Stubborn", summary.Rules!);
    }

    [Fact]
    public void Each_loser_unit_keeps_its_break_chance_and_they_add_up_to_the_total()
    {
        var a = Side("A", true, new SideUnit(Unit("Knights", 10, att: 5, str: 6)));
        var b = Side("B", false, new SideUnit(Unit("Levies", 30, str: 3)), new SideUnit(Unit("Archers", 20, str: 3)));
        var summary = ProPair.Domain.Preparations.CombatSummary.Of(MeleeSimulation.Run(a, b));

        Assert.Equal(["Levies", "Archers"], summary.Breaks!.Select(u => u.Name));
        var combined = 1 - summary.Breaks!.Aggregate(1.0, (all, u) => all * (1 - u.Chance));
        Assert.True(Math.Abs(combined - summary.BreakChance) < .001);
    }

    [Theory]
    [InlineData(4, 4, 4)]
    [InlineData(5, 4, 3)]
    [InlineData(8, 4, 2)]
    [InlineData(3, 4, 4)]
    [InlineData(1, 5, 5)]
    public void ToHit(int off, int def, int needed) => Assert.Equal(needed, Tables.ToHit(off, def));

    [Theory]
    [InlineData(4, 4, 4)]
    [InlineData(3, 4, 5)]
    [InlineData(6, 4, 2)]
    [InlineData(1, 5, 6)]
    public void ToWound(int str, int res, int needed) => Assert.Equal(needed, Tables.ToWound(str, res));

    [Theory]
    [InlineData(3, 0, 4)]
    [InlineData(3, 2, 6)]
    [InlineData(3, 3, 7)]
    [InlineData(6, 0, 2)]
    public void ArmourSave(int armour, int ap, int needed) => Assert.Equal(needed, Tables.ArmourSave(armour, ap));

    [Fact]
    public void FullRankWidthAndSolidRanksFollowTheHeightTable()
    {
        Assert.Equal([5, 5, 5, 3, 3, 1], Enumerable.Range(0, 6).Select(Tables.FullRankWidth));
        Assert.Equal([4, 4, 3, 2, 2, 2], Enumerable.Range(0, 6).Select(Tables.SolidRanks));
    }

    [Fact]
    public void TwentyModelsFiveWideAreFourRanks()
    {
        var f = Formation.Of(5, 1, new ModelBase(25, 25), 20, [], 0, false);
        Assert.Equal(4, f.ProperRanks);
        Assert.Equal([5, 5, 5, 5], f.RankAndFilePerRank);
    }

    [Fact]
    public void AnIncompleteRearRankIsNotAProperRank()
    {
        var f = Formation.Of(5, 1, new ModelBase(25, 25), 18, [], 0, false);
        Assert.Equal(3, f.ProperRanks);
    }

    [Fact]
    public void ACharacterOnAMatchingBaseDisplacesModelsToTheRear()
    {
        // 50x25 base in a unit of 25x25: two files wide, one rank
        var f = Formation.Of(5, 1, new ModelBase(25, 25), 15, [(2, 1)], 0, false);
        Assert.Equal(3, f.RankAndFilePerRank[0]);
        Assert.Equal(3, f.ProperRanks);
        Assert.Equal(15, f.RankAndFilePerRank.Sum());
    }

    [Fact]
    public void ACharacterOnAMismatchingBaseStandsBesideAndCountsForNoRank()
    {
        var character = ModelBase.Parse("40×40");
        Assert.False(character.Matches(ModelBase.Parse("25×50")));
        var f = Formation.Of(5, 1, new ModelBase(25, 50), 20, [], 1, false);
        Assert.Equal(4, f.ProperRanks);
        Assert.Equal(6, f.FrontFiles);
    }

    [Fact]
    public void ABaseThatIsAMultipleMatches() =>
        Assert.True(ModelBase.Parse("40×40").Matches(ModelBase.Parse("20×20")));

    [Fact]
    public void LightTroopsHaveNoProperRanks() =>
        Assert.Equal(0, Formation.Of(5, 1, new ModelBase(25, 25), 20, [], 0, true).ProperRanks);

    [Fact]
    public void EqualUnitsDealTheSameAndTheScoreIsADraw()
    {
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 5))), Side("B", false, new SideUnit(Unit("B", 5))));
        // 5 attacks, 4+ to hit and 4+ to wound, no armour: 5 * 1/2 * 1/2
        Assert.Equal(1.25, result.A.HpDealt, 3);
        Assert.Equal(1.25, result.B.HpDealt, 3);
        Assert.Equal("Draw", result.Winner);
    }

    [Fact]
    public void TheChargerStrikesFirstAndTheEnemyHasFewerAttacksAfterwards()
    {
        var result = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 5))), Side("B", false, new SideUnit(Unit("B", 5))));
        Assert.Equal(2, result.Steps.Count);
        Assert.Equal(4, result.Steps[0].Agility);
        Assert.Equal(1.25, result.A.HpDealt, 3);
        // 5 - 1.25 = 3.75 models are left: 3.75 attacks
        Assert.Equal(3.75 * .25, result.B.HpDealt, 3);
        Assert.Contains(result.A.Static, i => i.Label == "Charge" && i.Points == 1);
    }

    [Fact]
    public void SimultaneousAttacksOfOneStepDoNotReduceEachOther()
    {
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 5))), Side("B", false, new SideUnit(Unit("B", 5))));
        Assert.Single(result.Steps);
        Assert.Equal(2, result.Steps[0].Lines.Count);
    }

    [Fact]
    public void ArmourAndSpecialSavesReduceTheWounds()
    {
        var plain = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 5))), Side("B", false, new SideUnit(Unit("B", 5))));
        var armoured = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 5))),
            Side("B", false, new SideUnit(Unit("B", 5, arm: 3, rules: "Aegis (5+)"))));
        // armour 3 saves on 4+ (1/2), aegis 5+ saves 1/3: 1.25 * 1/2 * 2/3
        Assert.Equal(1.25 * 0.5 * (2 / 3.0), armoured.A.HpDealt, 3);
        Assert.True(armoured.A.HpDealt < plain.A.HpDealt);
    }

    [Fact]
    public void LethalStrikeIgnoresArmourOnASixToWound()
    {
        var lethal = Unit("A", 5, rules: "Lethal Strike");
        var attacker = lethal with { Attacks = [new MeleeAttackRow("A", 1, 4, 4, 0, 3, [RuleToken.Parse("Lethal Strike")])] };
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(attacker)), Side("B", false, new SideUnit(Unit("B", 5, arm: 6))));
        // 5 front attacks, 1/2 hit, wounds 1/2 of which 1/6 lethal
        var hits = 5 * 0.5;
        var lethalWounds = hits / 6;
        var normal = hits * 0.5 - lethalWounds;
        // armour 6 saves on 2+ (5/6)
        Assert.Equal(normal * (1 - 5 / 6.0) + lethalWounds, result.A.HpDealt, 3);
    }

    [Fact]
    public void FuryAddsAHitOnASix()
    {
        var attacker = Unit("A", 5) with { Attacks = [new MeleeAttackRow("A", 1, 4, 4, 0, 3, [RuleToken.Parse("Fury")])] };
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(attacker)), Side("B", false, new SideUnit(Unit("B", 5))));
        Assert.Equal(5 * (0.5 + 1 / 6.0) * 0.5, result.A.HpDealt, 3);
    }

    [Fact]
    public void ADevastatingChargeCountsOnlyWhenCharging()
    {
        var lance = new MeleeAttackRow("A", 1, 4, 4, 0, 3, [RuleToken.Parse("Lance")]);
        var rider = Unit("A", 5) with { Attacks = [lance] };
        var charging = MeleeSimulation.Run(
            Side("A", true, new SideUnit(rider)), Side("B", false, new SideUnit(Unit("B", 5))));
        var standing = MeleeSimulation.Run(
            Side("A", false, new SideUnit(rider)), Side("B", false, new SideUnit(Unit("B", 5))));
        // charging: Str 6 wounds on 2+ (5/6) instead of 4+
        Assert.Equal(5 * 0.5 * (5 / 6.0), charging.A.HpDealt, 3);
        Assert.Equal(5 * 0.5 * 0.5, standing.A.HpDealt, 3);
    }

    [Fact]
    public void LanceUnitsStandThreeWideAndLaterRoundsLoseFirstRoundBonuses()
    {
        var lance = new MeleeAttackRow("A", 1, 4, 4, 0, 3, [RuleToken.Parse("Lance"), RuleToken.Parse("First Strike")]);
        var rider = Unit("A", 12) with { Attacks = [lance], Rules = [RuleToken.Parse("Lance"), RuleToken.Parse("Lance Formation")], Height = 3 };
        Assert.Equal(3, rider.DefaultWidth);
        Assert.Equal(5, (rider with { Rules = [RuleToken.Parse("Lance")], Height = 2 }).DefaultWidth);
        var first = MeleeSimulation.Run(
            Side("A", true, new SideUnit(rider)), Side("B", false, new SideUnit(Unit("B", 5))));
        var later = MeleeSimulation.Run(
            new MeleeSide("A", [new SideUnit(rider)], true, true), new MeleeSide("B", [new SideUnit(Unit("B", 5))], false, true));
        Assert.True(first.A.HpDealt > later.A.HpDealt);
        Assert.Contains(later.A.Static, i => i.Label == "Charge" && i.Points == 0);
    }

    [Theory]
    [InlineData(3, 5)]
    [InlineData(5, 3)]
    public void SupportingRanksUseTheBetterPartOfTheModelUpToItsRestrictedAttacks(int riderStr, int mountStr)
    {
        var rider = new MeleeAttackRow("Rider", 2, 4, riderStr, 0, 3, []);
        var mount = new MeleeAttackRow("Mount", 2, 4, mountStr, 0, 3, []);
        var unit = Unit("A", 10) with { Attacks = [rider, mount], Height = 2 };
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(unit)), Side("B", false, new SideUnit(Unit("B", 20))));
        var attacks = result.Steps.SelectMany(s => s.Lines).Where(l => l.Side == "A")
            .ToDictionary(l => l.Source, l => l.Attacks);
        var (better, worse) = riderStr > mountStr ? ("Rider", "Mount") : ("Mount", "Rider");
        Assert.Equal(20, attacks[better]);
        Assert.Equal(10, attacks[worse]);
    }

    [Fact]
    public void LanceFormationHasProperRanksThreeWideButARankBonusOfOne()
    {
        var knights = Unit("A", 12, rules: "Lance Formation") with { Height = 2 };
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(knights)), Side("B", false, new SideUnit(Unit("B", 5))));
        Assert.Equal(4, result.A.Units[0].ProperRanks);
        Assert.Contains(result.A.Static, i => i.Label == "Rank Bonus" && i.Points == 1);
        // 3 in front, 3 supporting ranks of 3
        Assert.Equal(12, result.Steps.SelectMany(s => s.Lines).Where(l => l.Side == "A").Sum(l => l.Attacks), 3);
    }

    [Theory]
    [InlineData("Shield", true, true)]
    [InlineData("Spear and Shield", true, false)]
    [InlineData("Great Weapon,Shield", false, false)]
    [InlineData("Halberd and Shield", false, false)]
    [InlineData("Hand-and-a-Half,Great Weapon,Shield", true, true)]
    public void ShieldAndParryFollowTheWeapon(string rules, bool shield, bool parry)
    {
        var unit = Unit("A", 5) with { Rules = rules.Split(',').Select(RuleToken.Parse).ToList() };
        Assert.Equal(shield, unit.UsesShield);
        Assert.Equal(parry, unit.Parry);
    }

    [Fact]
    public void TheFormationPreviewShowsRanksAndAttacks()
    {
        var unit = Unit("A", 29);
        var side = Side("A", false, new SideUnit(unit, 6));
        var preview = MeleeSimulation.Preview(side, Side("B", false, new SideUnit(Unit("B", 5))), unit)!;
        Assert.Equal([6, 6, 6, 6, 5], preview.Ranks.Select(r => r.Models));
        Assert.Equal(12, preview.Attacks);
    }

    [Fact]
    public void ABreakTestUsesTheHighestDisciplineSteadfastAndTheReroll()
    {
        var levies = Unit("B", 40, rules: "Courageous");
        var hero = Unit("Hero", 1) with { Character = true, Dis = 9, Hp = 20 };
        var result = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 10, rules: "Standard Bearer") with { Attacks = [new MeleeAttackRow("A", 2, 6, 6, 6, 5, [])] })),
            Side("B", false, new SideUnit(levies), new SideUnit(hero)));
        var test = result.B.Units[0].Test!;
        Assert.Equal(9, test.Discipline);
        Assert.Contains(test.Rules, r => r.Name == "Steadfast");
        Assert.Equal(0, test.Penalty);
        Assert.True(test.Reroll);
        Assert.Equal(Tables.Reroll(Tables.TwoDiceAtMost(9)), test.Passes, 3);
    }

    [Fact]
    public void RanksStandardAndChargeMakeTheStaticScore()
    {
        var standard = Unit("A", 20, rules: "Standard Bearer");
        var result = MeleeSimulation.Run(
            Side("A", true, new SideUnit(standard)), Side("B", false, new SideUnit(Unit("B", 10))));
        Assert.Equal(1 + 4 + 1, result.A.Static.Sum(i => i.Points));
        Assert.Equal(2, result.B.Static.Sum(i => i.Points));
    }

    [Fact]
    public void WoundsCausedAndWipedUnitsCountForTheScore()
    {
        var strong = Unit("A", 5, att: 10, off: 8, str: 8, agi: 5);
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(strong)), Side("B", false, new SideUnit(Unit("B", 1, hp: 1))));
        Assert.Equal("A", result.Winner);
        Assert.Contains(result.A.Casualty, i => i.Label == "Wiped enemy unit" && i.Points == 1);
    }

    [Fact]
    public void ABreakTestUsesTheScoreDifferenceAsModifier()
    {
        var strong = Unit("A", 20, att: 3, off: 7, str: 6, agi: 5);
        var result = MeleeSimulation.Run(
            Side("A", true, new SideUnit(strong)), Side("B", false, new SideUnit(Unit("B", 20, dis: 7))));
        Assert.Equal("A", result.Winner);
        var b = result.B.Units[0];
        Assert.InRange(b.BreakChance, 0.01, 1);
        Assert.Equal(7, b.Test!.Discipline);
    }

    [Fact]
    public void UnknownRulesAreListedAsNotConsidered()
    {
        var unit = Unit("A", 5, rules: ["Fearless", "Weird Rule (3)"]);
        var result = MeleeSimulation.Run(Side("A", false, new SideUnit(unit)), Side("B", false, new SideUnit(Unit("B", 5))));
        Assert.Equal(["Weird Rule (3)"], result.NotConsidered);
    }

    [Fact]
    public void ACharacterJoinsTheFirstUnitAndAttacksWithIt()
    {
        var hero = Unit("Hero", 1, att: 3, off: 6, str: 5, hp: 3, character: true, baseSize: "25×25");
        var alone = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 10))), Side("B", false, new SideUnit(Unit("B", 10))));
        var joined = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 10)), new SideUnit(hero)), Side("B", false, new SideUnit(Unit("B", 10))));
        Assert.Single(joined.A.Units);
        Assert.True(joined.A.HpDealt > alone.A.HpDealt);
    }

    [Fact]
    public void ACharacterInAUnitTakesNoLossesAndMakesAllItsAttacks()
    {
        var hero = Unit("Hero", 1, att: 3, hp: 3, agi: 1, character: true);
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 10)), new SideUnit(hero)),
            Side("B", false, new SideUnit(Unit("B", 20, agi: 5))));
        var alone = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 10))), Side("B", false, new SideUnit(Unit("B", 20, agi: 5))));
        Assert.Equal(alone.A.Units[0].HpLost, result.A.Units[0].HpLost, 3);
        Assert.Equal(3, result.Steps.SelectMany(step => step.Lines).Single(l => l.Source == "Hero").Attacks);
    }

    [Theory]
    [InlineData("Battle Standard Bearer")]
    [InlineData("Battle Standard Bearer and Imperial Authority")]
    [InlineData("Bannerman")]
    public void ABattleStandardAddsOneToTheStaticCombatScore(string upgrade)
    {
        var hero = Unit("Hero", 1, character: true, rules: upgrade);
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 10)), new SideUnit(hero)), Side("B", false, new SideUnit(Unit("B", 10))));
        Assert.Equal(1, result.A.Static.Single(i => i.Label == "Battle Standard Bearer").Points);
    }

    [Fact]
    public void TheSecondRoundStartsWithTheSurvivorsOfTheFirst()
    {
        var a = new SideUnit(Unit("A", 20));
        var b = new SideUnit(Unit("B", 20));
        var first = MeleeSimulation.Run(Side("A", true, a), Side("B", false, b));
        var second = MeleeSimulation.Run(
            new MeleeSide("A", [a], true, LaterRound: true), new MeleeSide("B", [b], false, LaterRound: true));
        Assert.Equal(first.B.Units[0].ModelsLeft, second.B.Units[0].ModelsStart, 3);
        Assert.True(second.B.Units[0].ModelsLeft < second.B.Units[0].ModelsStart);
    }

    [Fact]
    public void LessThanHalfAPointApartIsADrawWithoutBreakTest()
    {
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 10))), Side("B", false, new SideUnit(Unit("B", 10, arm: 1))));
        Assert.InRange(Math.Abs(result.A.Score - result.B.Score), 0.05, 0.49);
        Assert.Equal("Draw", result.Winner);
        Assert.All(result.A.Units.Concat(result.B.Units), u => Assert.Null(u.Test));
    }

    private static IEnumerable<AttackLine> Lines(MeleeResult result, string source, string kind = "Attacks") =>
        result.Steps.SelectMany(step => step.Lines).Where(l => l.Source == source && l.Kind == kind);

    [Fact]
    public void AGreatWeaponStrikesAtAgilityZeroEvenWhenCharging()
    {
        var result = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 10, rules: "Great Weapon"))), Side("B", false, new SideUnit(Unit("B", 10))));
        Assert.Equal("A", Assert.Single(result.Steps.Single(step => step.Agility == 0).Lines).Source);
    }

    [Theory]
    [InlineData(4, "Great Weapon and Elven Finesse")]
    [InlineData(0, "Crossbow (4+) and Great Weapon")]
    [InlineData(0, "Great Weapon")]
    public void AGreatWeaponIsRecognisedUnderItsOtherNamesToo(int agility, string written)
    {
        ProfileCell Cell(string label, string value, string? now = null) => new(label, value, now);
        ProfileSection Section(string kind, params ProfileCell[] cells) =>
            new(kind, [new ProfileRow("A", null, cells, kind == "Offensive" ? [new RuleRef(written, null)] : [], "")], []);
        var unit = MeleeUnit.From(new ListCard("A", [],
        [
            Section("Global", Cell("Hgt", "1"), Cell("Dis", "8")),
            Section("Defensive", Cell("HP", "1"), Cell("Def", "4"), Cell("Res", "4"), Cell("Arm", "0")),
            Section("Offensive", Cell("Att", "1"), Cell("Off", "4"), Cell("Str", "4"), Cell("AP", "0"), Cell("Agi", "4", "0")),
        ], new UnitFacts(false, 10, "25×25")))!;
        var result = MeleeSimulation.Run(
            Side("A", true, new SideUnit(unit)), Side("B", false, new SideUnit(Unit("B", 10, agi: 9))));
        Assert.Equal(agility, result.Steps.Single(step => step.Lines.Any(l => l.Source == "A")).Agility);
    }

    [Fact]
    public void LanceFormationExtraRanksCountPerModelWithTheRule()
    {
        var knights = Unit("Knights", 12, rules: "Lance Formation");
        var side = Side("A", false, new SideUnit(knights), new SideUnit(Unit("Hero", 1, character: true)));
        var preview = MeleeSimulation.Preview(side, Side("B", false, new SideUnit(Unit("B", 20))), knights)!;
        // 2 knights beside the hero, 9 in the three ranks behind, and the hero
        Assert.Equal(12, preview.Attacks);
    }

    [Theory]
    [InlineData("D3", 2, 5 / 3.0)]
    [InlineData("D3", 5, 2)]
    [InlineData("D6", 3, 2.5)]
    [InlineData("3", 2, 2)]
    public void MultipleWoundsAreCappedForEveryDieResult(string dice, int hp, double expected) =>
        Assert.Equal(expected, RuleToken.Parse($"Multiple Wounds ({dice})").CappedAverage(hp)!.Value, 6);

    [Fact]
    public void UnstableLossesOfTheFirstRoundAreGoneInTheSecond()
    {
        var a = new SideUnit(Unit("A", 20, att: 3, agi: 6));
        var b = new SideUnit(Unit("B", 30, rules: "Unstable"));
        var first = MeleeSimulation.Run(Side("A", true, a), Side("B", false, b));
        var second = MeleeSimulation.Run(
            new MeleeSide("A", [a], true, LaterRound: true), new MeleeSide("B", [b], false, LaterRound: true));
        var lost = first.B.Units[0].Test!.HealthPointLosses!.Value;
        Assert.True(lost > 0);
        Assert.Equal(first.B.Units[0].ModelsLeft - lost, second.B.Units[0].ModelsStart, 3);
    }

    [Theory]
    [InlineData(10, 3, 10)]
    [InlineData(10, 5, 14)]
    public void OnlyModelsTouchingTheEnemyFight(int width, int enemyWidth, int attacks)
    {
        var wide = Unit("A", 30);
        var enemy = Unit("B", 15);
        var preview = MeleeSimulation.Preview(Side("A", false, new SideUnit(wide, width)),
            Side("B", false, new SideUnit(enemy, enemyWidth)), wide)!;
        Assert.Equal(attacks, preview.Attacks);
    }

    [Fact]
    public void ASingleModelOnABroadBaseIsTouchedByFourSmallOnes()
    {
        var spears = Unit("Spears", 25, rules: "Spear");
        var monster = Unit("Monster", 1, hp: 6, character: true, baseSize: "50×50");
        var preview = MeleeSimulation.Preview(Side("A", false, new SideUnit(spears)),
            Side("B", false, new SideUnit(monster)), spears)!;
        Assert.Equal(12, preview.Attacks);
    }

    [Fact]
    public void ASpearHasOneMoreArmourPenetrationAgainstMounts()
    {
        var spears = new SideUnit(Unit("A", 5, rules: "Spear"));
        var foot = MeleeSimulation.Run(Side("A", false, spears), Side("B", false, new SideUnit(Unit("B", 5, arm: 3))));
        var mounted = MeleeSimulation.Run(Side("A", false, spears),
            Side("B", false, new SideUnit(Unit("B", 5, arm: 3) with { Mounted = true })));
        Assert.EndsWith("armour 4+", Lines(foot, "A").Single().Detail);
        Assert.EndsWith("armour 5+", Lines(mounted, "A").Single().Detail);
    }

    [Fact]
    public void TwicePoisonAttacksWoundsOnFiveAndSix()
    {
        var once = MeleeSimulation.Run(Side("A", false, new SideUnit(Unit("A", 5, str: 1, rules: "Poison Attacks"))),
            Side("B", false, new SideUnit(Unit("B", 5, res: 8))));
        var twice = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 5, str: 1, rules: ["Poison Attacks", "Poison Attacks"]))),
            Side("B", false, new SideUnit(Unit("B", 5, res: 8))));
        Assert.True(Lines(twice, "A").Single().Wounds > Lines(once, "A").Single().Wounds + .5);
    }

    [Fact]
    public void ASpearAndFightInExtraRankAddUp()
    {
        var unit = Unit("A", 20, rules: ["Spear", "Fight in Extra Rank"]);
        var preview = MeleeSimulation.Preview(Side("A", false, new SideUnit(unit)),
            Side("B", false, new SideUnit(Unit("B", 20))), unit)!;
        Assert.Equal(20, preview.Attacks);
    }

    [Fact]
    public void OnlyOnePartOfAModelMakesImpactHits()
    {
        var chariot = Unit("Chariot", 1) with
        {
            Attacks =
            [
                new MeleeAttackRow("Chassis", 0, 3, 5, 2, 3, [RuleToken.Parse("Impact Hits (3)")]),
                new MeleeAttackRow("Beast", 1, 3, 3, 0, 3, [RuleToken.Parse("Impact Hits (1)")]),
            ],
        };
        var result = MeleeSimulation.Run(Side("A", true, new SideUnit(chariot, 1)), Side("B", false, new SideUnit(Unit("B", 20))));
        var impact = Assert.Single(result.Steps.Single(step => step.Agility == 10).Lines);
        Assert.Equal("Chassis", impact.Source);
    }

    [Theory]
    [InlineData(1, 0.0)]
    [InlineData(2, 1.0)]
    public void APartOfAModelFightsAsThatPartUnlessItHasMoreHealthPoints(int hp, double wholeModels)
    {
        // A strikes first and takes less than one model of B
        var result = MeleeSimulation.Run(
            Side("A", false, new SideUnit(Unit("A", 5, agi: 6, str: 3))),
            Side("B", false, new SideUnit(Unit("B", 5, att: 2, hp: hp))));
        var left = result.B.Units[0].ModelsLeft;
        Assert.InRange(left, 4.1, 4.9);
        Assert.Equal(2 * (wholeModels == 0 ? left : Math.Ceiling(left)), Lines(result, "B").Single().Attacks, 6);
    }

    [Fact]
    public void AnAegisAgainstMeleeAttacksCountsButOneAgainstMagicalAttacksOnlyForThose()
    {
        var melee = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 5))),
            Side("B", false, new SideUnit(Unit("B", 5, rules: "Aegis (5+, against Melee Attacks)"))));
        var magicalOnly = MeleeSimulation.Run(
            Side("A", true, new SideUnit(Unit("A", 5))),
            Side("B", false, new SideUnit(Unit("B", 5, rules: "Aegis (5+, against Magical Attacks)"))));
        Assert.Equal(1.25 * (2 / 3.0), melee.A.HpDealt, 3);
        Assert.Equal(1.25, magicalOnly.A.HpDealt, 3);
    }

    [Fact]
    public void ModelBasesAreReadFromTheArmyBook()
    {
        Assert.Equal(new ModelBase(25, 50), ModelBase.Parse("25×50"));
        Assert.False(ModelBase.Parse("").Known);
    }

    private static MeleeUnit With(string name, int models, int att = 1, int height = 1, int hp = 1, bool character = false,
        string[]? rules = null, string[]? row = null, string tags = "") =>
        new(name, character, models, height, ModelBase.Parse("25×25"), hp, 4, 4, 0, 8,
            [new MeleeAttackRow(name, att, 4, 4, 0, 3, (row ?? []).Select(RuleToken.Parse).ToList())
            {
                Tags = tags.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            }],
            (rules ?? []).Select(RuleToken.Parse).ToList(),
            (rules ?? []).Concat(row ?? []).Select(RuleToken.Parse).ToList(), []);

    private static MeleeResult Fight(SideUnit[] ours, MeleeUnit theirs, bool charging = false) =>
        MeleeSimulation.Run(new MeleeSide("A", ours, charging), new MeleeSide("B", [new SideUnit(theirs)], false));

    private static List<AttackLine> Ours(MeleeResult result) =>
        result.Steps.SelectMany(s => s.Lines).Where(l => l.Side == "A").ToList();

    [Theory]
    [InlineData("Devastating Charge (1 At)", 15)]
    [InlineData("First Strike (1 At, 1 Of)", 15)]
    [InlineData("Extra Support (2)", 10)]
    public void BonusesCountInTheirShortSpelling(string rule, int attacks)
    {
        var result = Fight([new SideUnit(With("Us", 20, row: [rule]))], With("Them", 20), charging: true);
        Assert.Equal(attacks, Ours(result).Sum(l => l.Attacks), 3);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 1)]
    public void MultipleWoundsCountOnlyTowardsTheNamedHeight(int height, int factor)
    {
        var line = Ours(Fight([new SideUnit(With("Us", 5, row: ["Multiple Wounds (2, towards Height (1-2))"]))],
            With("Them", 6, height: height, hp: 3))).Single();
        Assert.Equal(line.Unsaved * factor, line.HpLost, 3);
    }

    [Fact]
    public void GrindAttackHitsAutomaticallyAlsoWithoutAttacks()
    {
        var line = Ours(Fight([new SideUnit(With("Us", 5, att: 0, row: ["Grind Attack (2)"]))], With("Them", 20))).Single();
        Assert.Equal("Grind Attack", line.Kind);
        Assert.Equal(10, line.Hits, 3);
    }

    [Fact]
    public void EveryPartCountedInTheRowNameAttacksAndGrinds()
    {
        var shrine = With("Wretched One (2)", 1, att: 3, row: ["Grind Attack (D6+1)"]);
        var lines = Ours(Fight([new SideUnit(shrine)], With("Them", 20)));
        Assert.Equal(6, lines.Single(l => l.Kind == "Attacks").Attacks, 3);
        Assert.Equal(9, lines.Single(l => l.Kind == "Grind Attack").Hits, 3);
    }

    [Fact]
    public void CrushAttackReplacesTheAttacksUnlessSwitchedOff()
    {
        var giant = With("Giant", 1, att: 5, height: 5, hp: 6, character: true, row: ["Crush Attack"]);
        var crush = Ours(Fight([new SideUnit(giant)], With("Them", 20))).Single();
        var normal = Ours(Fight([new SideUnit(giant, Crush: false)], With("Them", 20))).Single();
        Assert.Equal(("Crush Attack", 1.0), (crush.Kind, crush.Attacks));
        Assert.Equal(("Attacks", 5.0), (normal.Kind, normal.Attacks));
        Assert.Equal(normal.HpLost, crush.OtherHpLost!.Value, 3);
        Assert.Equal(crush.HpLost, normal.OtherHpLost!.Value, 3);
        Assert.Same(giant, normal.Crusher);
    }

    [Fact]
    public void AnAttachedModelJoinsTheUnitAndItsSacredRelicAddsARank()
    {
        var levies = With("Levies", 25);
        var relic = With("Reliquary", 1, rules: ["Attached", "Sacred Relic"]);
        var alone = Fight([new SideUnit(levies)], With("Them", 20));
        var joined = Fight([new SideUnit(levies), new SideUnit(relic)], With("Them", 20));
        Assert.Single(joined.A.Units);
        double Levies(MeleeResult r) => Ours(r).Where(l => l.Source == "Levies").Sum(l => l.Attacks);
        Assert.True(Levies(joined) > Levies(alone));
    }

    [Fact]
    public void ACharactersUnitBuffReachesTheRankAndFile()
    {
        var troops = With("Troops", 20);
        var lord = With("Lord", 1, character: true, rules: ["Ghoul Lord"]);
        double PerAttack(MeleeResult r) => Ours(r).Where(l => l.Source == "Troops").Sum(l => l.Wounds / l.Attacks);
        Assert.True(PerAttack(Fight([new SideUnit(troops), new SideUnit(lord)], With("Them", 20)))
            > PerAttack(Fight([new SideUnit(troops)], With("Them", 20))));
    }

    [Theory]
    [InlineData("Navigator's Banner")]
    [InlineData("Navigator’s Banner")]
    public void ABannerWorksWithEitherApostropheAndOnlyInTheFirstRound(string banner)
    {
        var them = With("Them", 20, rules: [banner]);
        string Detail(bool later) => MeleeSimulation.Run(new MeleeSide("A", [new SideUnit(With("Us", 20))], false, later),
                new MeleeSide("B", [new SideUnit(them)], false, later))
            .Steps.SelectMany(s => s.Lines).First(l => l.Side == "A").Detail;
        Assert.Contains("aegis 5+", Detail(false));
        Assert.DoesNotContain("aegis", Detail(true));
    }

    [Fact]
    public void PartsWithInnateWeaponsTakeNoOtherWeapon()
    {
        StatLine Row(string name, params string[] carries) => new("Offensive", name, [new Stat("Str", "5")],
            carries.Select(c => new RuleRef(c, null)).ToList(), "", carries.Select(RuleName.Of).ToList());
        var model = new ModelProfile("Bastion", [Row("Crew"), Row("Ram", "Innate Weapons")]);
        var option = new UnitOption("Great Weapon", null, [], [],
            [new StatChange(RuleName.Of("Great Weapon"), "Offensive", "Str", ChangeKind.Add, "2", Weapon: true)]);
        var rows = UnitProfile.Build([model], [], [new Taken(new RuleRef("Great Weapon", null), option, null, null, 1)])
            .Single(s => s.Kind == "Offensive").Rows;
        Assert.Equal(["7", null], rows.Select(r => r.Cells.Single().Now));
    }

    [Theory]
    [InlineData("Dragonforged Armour", "aegis 6+")]
    [InlineData("Talisman of Shielding", "aegis 5+")]
    [InlineData("Death Cheater", "regeneration 4+")]
    public void AnOwnItemGivesItsSave(string item, string save) =>
        Assert.Contains(save, Ours(Fight([new SideUnit(With("Us", 5))], With("Them", 20, rules: [item]))).Single().Detail);

    [Fact]
    public void ResistanceAndWeaknessRerollTheToWoundDice()
    {
        double Wounds(params string[] rules) =>
            Ours(Fight([new SideUnit(With("Us", 5))], With("Them", 20, rules: rules))).Single().Wounds;
        var plain = Wounds();
        Assert.Equal(plain / 2, Wounds("Resistance"), 6);
        Assert.Equal(plain * 1.5, Wounds("Weakness"), 6);
        Assert.Equal(plain, Wounds("Resistance", "Weakness"), 6);
        Assert.Equal(plain, Wounds("Resistance (Flaming Attacks)"), 6);
    }

    [Fact]
    public void ASpikedShieldHitsBackForPassedArmourSaves()
    {
        var bearer = With("Them", 20, rules: ["Spiked Shield", "Shield"]) with { Arm = 3 };
        var result = Fight([new SideUnit(With("Us", 5))], bearer);
        var back = result.Steps.SelectMany(s => s.Lines).Single(l => l.Kind == "Spiked Shield");
        Assert.Equal(("B", Ours(result).Single().Wounds / 2), (back.Side, back.Attacks));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(10, false)]
    public void UnholyAppetiteRerollsToHitAfterAHealthPointWasTaken(int resilience, bool rerolls)
    {
        var ghouls = new SideUnit(With("Us", 5, row: ["Unholy Appetite"]));
        var them = new SideUnit(With("Them", 20) with { Res = resilience });
        double HitRate(bool later)
        {
            var line = MeleeSimulation.Run(new MeleeSide("A", [ghouls], false, later), new MeleeSide("B", [them], false, later))
                .Steps.SelectMany(s => s.Lines).Single(l => l.Side == "A");
            return line.Hits / line.Attacks;
        }

        Assert.Equal(.5, HitRate(false), 6);
        Assert.Equal(rerolls ? .75 : .5, HitRate(true), 6);
    }

    [Theory]
    [InlineData(1, "Paired Weapons")]
    [InlineData(6, "Great Weapon")]
    public void OfSeveralWeaponsTheOneThatTakesTheMostIsUsed(int resilience, string weapon)
    {
        var unit = With("Us", 5, row: ["Paired Weapons", "Great Weapon"]);
        unit = unit with { Attacks = [unit.Attacks[0] with { OpenWeapon = true }] };
        var line = Ours(Fight([new SideUnit(unit)], With("Them", 20, att: 0) with { Res = resilience })).Single();
        Assert.Equal($"Us · {weapon}", line.Source);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModelsWithDyingBlowStillStrikeAfterTheyFell(bool dyingBlow)
    {
        var them = With("Them", 5, rules: dyingBlow ? ["Dying Blow"] : []);
        var fast = With("Us", 5, att: 2) with { Attacks = [new MeleeAttackRow("Us", 2, 4, 10, 10, 8, [])] };
        var result = Fight([new SideUnit(fast)], them);
        var answer = result.Steps.SelectMany(s => s.Lines).Where(l => l.Side == "B").Sum(l => l.Attacks);
        Assert.True(result.B.Units[0].ModelsLeft < 1);
        Assert.Equal(dyingBlow, answer >= 5);
    }

    [Fact]
    public void RageAddsAnAttackForEveryHealthPointLost()
    {
        var giant = With("Giant", 1, att: 3, height: 5, hp: 8, character: true, row: ["Rage"]);
        var fast = With("Us", 20) with { Attacks = [new MeleeAttackRow("Us", 1, 4, 8, 0, 8, [])] };
        var result = Fight([new SideUnit(fast)], giant);
        var lost = Ours(result).Sum(l => l.HpLost);
        var answer = result.Steps.SelectMany(s => s.Lines).Single(l => l.Side == "B");
        Assert.True(lost > 0);
        Assert.Equal(3 + lost, answer.Attacks, 6);
    }

    [Fact]
    public void AfflictWeakensUnitsInContactEachValueOnce()
    {
        var us = With("Us", 5);
        string Detail(params string[] rules) =>
            Ours(Fight([new SideUnit(us)], With("Them", 20, rules: rules) with { Arm = 3 })).Single().Detail;
        Assert.StartsWith("hit 4+", Detail());
        var cursed = With("Cursed", 5, rules: ["Afflict (-2 Di, -1 Arm)", "Afflict (-2 Di, -1 Arm)", "Afflict (-3 Df)"]);
        var result = Fight([new SideUnit(cursed)], With("Them", 20) with { Arm = 3 });
        Assert.Equal("hit 3+, wound 4+, armour 5+", Ours(result).Single().Detail);
    }

    [Fact]
    public void ThePickedWeaponReplacesTheStrongestOne()
    {
        var unit = With("Us", 5, row: ["Weapon Master", "Paired Weapons", "Great Weapon"]);
        unit = unit with { Attacks = [unit.Attacks[0] with { OpenWeapon = true }] };
        var them = With("Them", 20, att: 0) with { Res = 6 };
        var best = Fight([new SideUnit(unit)], them);
        var choice = Assert.Single(best.Weapons);
        Assert.Equal("Great Weapon", choice.Selected);
        Assert.Equal(choice.Options.Max(o => o.HpLost), Ours(best).Sum(l => l.HpLost), 6);

        var picked = Fight([new SideUnit(unit, Weapons: [new WeaponPick(0, "Paired Weapons")])], them);
        Assert.Equal("Paired Weapons", Assert.Single(picked.Weapons).Selected);
        Assert.Equal("Us · Paired Weapons", Ours(picked).Single().Source);
    }

    [Theory]
    [InlineData(true, "Great Weapon")]
    [InlineData(false, "Paired Weapons")]
    public void OnlyAWeaponMasterMayChangeTheWeaponForTheSecondRound(bool master, string second)
    {
        var unit = With("Us", 10, row: master ? ["Weapon Master", "Paired Weapons", "Great Weapon"] : ["Paired Weapons", "Great Weapon"]);
        unit = unit with { Attacks = [unit.Attacks[0] with { OpenWeapon = true }] };
        var side = new MeleeSide("A", [new SideUnit(unit, Weapons: [new WeaponPick(0, "Paired Weapons")])], false, true);
        var result = MeleeSimulation.Run(side,
            new MeleeSide("B", [new SideUnit(With("Them", 30, att: 0) with { Res = 6 })], false, true));
        Assert.Equal(second, Assert.Single(result.Weapons).Selected);
    }

    [Fact]
    public void AShieldCountsOnlyWithAOneHandedWeapon()
    {
        var unit = With("Us", 10, rules: ["Shield"], row: ["Weapon Master", "Sylvan Blades", "Hand Weapon"]);
        unit = unit with { Attacks = [unit.Attacks[0] with { OpenWeapon = true }], Arm = 1, ShieldAddsArmour = true };
        var choice = Assert.Single(Fight([new SideUnit(unit)], With("Them", 20)).Weapons);
        double Taken(string weapon) => choice.Options.Single(o => o.Name == weapon).HpTaken;
        Assert.True(Taken("Hand Weapon") < Taken("Sylvan Blades"));
    }

    private static string Detail(MeleeUnit us, MeleeUnit them, bool charging = false, string kind = "Attacks") =>
        Ours(Fight([new SideUnit(us)], them, charging)).First(l => l.Kind == kind).Detail;

    [Fact]
    public void TheAegisOfTheProfileCounts()
    {
        ProfileCell Cell(string label, string value) => new(label, value);
        ProfileSection Section(string kind, params ProfileCell[] cells) =>
            new(kind, [new ProfileRow("Lemure", null, cells, [], "")], []);
        var lemures = MeleeUnit.From(new ListCard("Lemures", [],
        [
            Section("Global", Cell("Hgt", "1"), Cell("Dis", "8")),
            Section("Defensive", Cell("HP", "1"), Cell("Def", "5"), Cell("Res", "5"), Cell("Arm", "0"), Cell("Aeg", "5+")),
            Section("Offensive", Cell("Att", "1"), Cell("Off", "4"), Cell("Str", "4"), Cell("AP", "0"), Cell("Agi", "4")),
        ], new UnitFacts(false, 20, "25×25")))!;
        Assert.Contains("aegis 5+", Detail(With("Us", 5), lemures));
    }

    [Fact]
    public void ArmourIsNeverHigherThanSix() =>
        Assert.Contains("armour 3+",
            Detail(With("Us", 5) with { Attacks = [new MeleeAttackRow("Us", 1, 4, 4, 2, 3, [])] }, With("Them", 20) with { Arm = 7 }));

    [Fact]
    public void DistractingComesAfterTheBonusToHitAndHeartRipperHitsOnThreeAtWorst()
    {
        var them = With("Them", 20, rules: ["Distracting"]) with { Def = 8 };
        // 5+ to hit, +1 from the Mask: 4+, then Distracting: 5+ again
        Assert.StartsWith("hit 5+", Detail(With("Us", 1, character: true, rules: ["Mask of Mindless Violence"]), them));
        Assert.StartsWith("hit 3+", Detail(With("Us", 1, character: true, row: ["Iron Fist", "Heart-Ripper"]), them));
    }

    [Theory]
    [InlineData("Mask of Mindless Violence", "Rage")]
    [InlineData("Horn of Bragh", "Dying Blow")]
    public void AnItemGivesAllItsRules(string item, string rule) =>
        Assert.True(OwnEffects.Apply(With("Hero", 1, character: true, rules: [item])).Has(rule));

    [Fact]
    public void ImpactHitsAndStompUseTheStrengthWithoutTheWeapon()
    {
        var ogre = With("Ogre", 3, height: 3, hp: 3, row: ["Great Weapon", "Impact Hits (1)", "Stomp Attack (1)"]);
        ogre = ogre with { Attacks = [ogre.Attacks[0] with { Str = 6, AP = 2, PrintedStr = 4, PrintedAP = 0 }] };
        var them = With("Them", 20) with { Arm = 4 };
        Assert.Equal("auto hits, wound 4+, armour 3+", Detail(ogre, them, charging: true, kind: "Impact Hits"));
        Assert.Equal("auto hits, wound 4+, armour 3+", Detail(ogre, them, charging: true, kind: "Stomp Attack"));
        Assert.Contains("wound 2+, armour 5+", Detail(ogre, them, charging: true));
    }

    [Fact]
    public void ASpikedShieldAlsoHitsBackWithARerolledSave()
    {
        var bearer = With("Them", 20, rules: ["Spiked Shield", "Shield", "Dusk Forged"]) with { Arm = 3 };
        var result = Fight([new SideUnit(With("Us", 5))], bearer);
        var back = result.Steps.SelectMany(s => s.Lines).Single(l => l.Kind == "Spiked Shield");
        // 4+ passes at once (1/2), or after a failed first roll (1/2 · 1/2)
        Assert.Equal(Ours(result).Single().Wounds * .75, back.Attacks, 6);
    }

    [Fact]
    public void ASpikedShieldHitsBackWithTheBearersStrengthAndApWithoutItsWeapon()
    {
        var bearer = With("Them", 20, rules: ["Spiked Shield", "Shield"]) with
        {
            Arm = 3,
            Attacks = [new MeleeAttackRow("Them", 1, 4, 4, 7, 3, []) { PrintedStr = 4, PrintedAP = 1 }],
        };
        var back = Fight([new SideUnit(With("Us", 5) with { Arm = 3 })], bearer).Steps.SelectMany(s => s.Lines)
            .Single(l => l.Kind == "Spiked Shield");
        Assert.Equal("auto hits, wound 4+, armour 5+", back.Detail);
    }

    [Theory]
    [InlineData("Diseased", "B", 1 / 6.0, "auto hits, wound 5+, armour -")]
    [InlineData("Burning Armour", "B", 1 / 6.0, "auto hits, wound 4+, armour -")]
    [InlineData("Mirror Scales", "B", 1 / 6.0, "auto hits, wound 4+, armour -")]
    [InlineData("Sacred Aquila", "A", 1 / 6.0, "auto hits, wound 5+, armour -")]
    public void HitsCausedByARuleStandOnTheirOwnLineInTheAgilityStep(string rule, string side, double perAttack,
        string detail)
    {
        var us = With("Us", 5, rules: rule == "Sacred Aquila" ? [rule] : null);
        var them = With("Them", 20, att: 0, rules: rule == "Sacred Aquila" ? null : [rule]) with { Res = 4 };
        var result = Fight([new SideUnit(us with { Res = 4 })], them);
        var step = result.Steps.Single(s => s.Lines.Any(l => l.Kind == "Attacks"));
        var attack = step.Lines.Single(l => l.Kind == "Attacks");
        var extra = step.Lines.Single(l => l.Kind == rule);
        Assert.Equal(side, extra.Side);
        Assert.Equal(attack.Attacks * perAttack, extra.Attacks, 6);
        Assert.Equal(detail, extra.Detail);
        Assert.True(extra.Automatic);
    }

    [Fact]
    public void AcidBloodHitsBackForEveryHealthPointLostAfterAFailedRegeneration()
    {
        var them = With("Them", 20, att: 0, rules: ["Acid Blood", "Regeneration (5+)"]);
        var step = Fight([new SideUnit(With("Us", 5))], them).Steps.Single();
        Assert.Equal(step.Lines.Single(l => l.Kind == "Attacks").HpLost, step.Lines.Single(l => l.Kind == "Acid Blood").Attacks, 6);
    }

    [Fact]
    public void FireRatsHitBackForEveryModelRemoved()
    {
        var step = Fight([new SideUnit(With("Us", 5))], With("Them", 20, att: 0, rules: ["Fire Rats"])).Steps.Single();
        Assert.Equal(step.Lines.Single(l => l.Kind == "Attacks").HpLost, step.Lines.Single(l => l.Kind == "Fire Rats").Attacks, 6);
    }

    [Theory]
    [InlineData(0, "armour -, aegis 5+")]
    [InlineData(3, "armour 4+")]
    public void NobilityGivesAegisAgainstAttacksWithoutArmourSave(int armour, string saves) =>
        Assert.EndsWith(saves, Detail(With("Us", 5), With("Them", 20, rules: ["Nobility"]) with { Arm = armour }));

    [Theory]
    [InlineData(false, "wound 3+")]
    [InlineData(true, "wound 4+")]
    public void GenerosityGivesBastardSwordsOnlyToModelsWithoutMount(bool mounted, string wound)
    {
        var knights = With("Knights", 10, rules: ["Nobility"]) with { Mounted = mounted };
        var paladin = With("Paladin", 1, character: true, rules: ["Generosity"]);
        var line = Ours(Fight([new SideUnit(knights), new SideUnit(paladin)], With("Them", 20))).First(l => l.Source == "Knights");
        Assert.Contains(wound, line.Detail);
    }

    [Fact]
    public void SlothImprovesTheAegisAgainstAttacksWithoutArmourSave()
    {
        var line = Ours(Fight([new SideUnit(With("Us", 5))], With("Them", 20, rules: ["Sloth"]))).Single();
        Assert.Equal(4 / 6.0, line.Unsaved / line.Wounds, 6);
    }

    private static BreakTest Losing(MeleeUnit loser, params MeleeUnit[] others)
    {
        var strong = With("Strong", 5, att: 3) with { Attacks = [new MeleeAttackRow("Strong", 3, 10, 10, 10, 9, [])] };
        var result = MeleeSimulation.Run(new MeleeSide("A", [new SideUnit(strong)], true),
            new MeleeSide("B", [new SideUnit(loser), .. others.Select(o => new SideUnit(o))], false));
        return result.B.Units[0].Test!;
    }

    [Fact]
    public void LifeIsCheapRaisesDisciplineToTenAtMost() =>
        Assert.Equal(10, Losing(With("Rats", 40, att: 0, rules: ["Life is Cheap"]) with { Dis = 9 }).Discipline);

    [Theory]
    [InlineData("General", true)]
    [InlineData("Wizard Adept", false)]
    public void BodyguardOnlyForTheCharactersItNames(string rule, bool guarded)
    {
        var guards = With("Guards", 30, att: 0, rules: ["Bodyguard (General, Marshal)"]);
        var test = Losing(guards, With("Hero", 1, att: 0, character: true, rules: [rule]));
        Assert.Equal(guarded, test.Rules.Any(r => r.Name == "Bodyguard"));
    }

    [Theory]
    [InlineData("Insignificant", 9)]
    [InlineData("Fearless", 6)]
    public void CommandingPresenceOnlyForTheUnitsItNames(string rule, int discipline)
    {
        var levies = With("Levies", 20, att: 0, rules: [rule]) with { Dis = 6 };
        var leader = With("Leader", 30, att: 0, rules: ["Commanding Presence (6”, Insignificant)"]) with { Dis = 9 };
        Assert.Equal(discipline, Losing(levies, leader).Discipline);
    }

    [Fact]
    public void ABattleStandardKilledInTheRoundStillCountsForTheStaticScore()
    {
        var bearer = With("Bearer", 1, att: 0, character: true, rules: ["Battle Standard Bearer"]) with { Res = 1 };
        var strong = With("Strong", 5, att: 3) with { Attacks = [new MeleeAttackRow("Strong", 3, 10, 10, 10, 9, [])] };
        var result = MeleeSimulation.Run(new MeleeSide("A", [new SideUnit(strong)], true), new MeleeSide("B", [new SideUnit(bearer)], false));
        Assert.True(result.B.Units[0].Wiped);
        Assert.Contains(result.B.Static, i => i.Label == "Battle Standard Bearer" && i.Points == 1);
    }

    [Fact]
    public void ATombHarbingerTakesUndyingWillAndAPendantAlwaysGivesItsWearerParry()
    {
        var skeletons = With("Skeletons", 20, rules: ["Undying Will"], tags: "Skeleton");
        var harbinger = With("Nomarch", 1, character: true, rules: ["Tomb Harbinger"], tags: "Skeleton");
        Assert.Equal(6, JoinedEffects.Apply(harbinger, false, [skeletons, harbinger], false, true).Def);
        var vampire = With("Vampire", 1, height: 3, character: true, rules: ["Hypnotic Pendant"]);
        Assert.True(JoinedEffects.Apply(vampire, false, [vampire], false, true).Parry);
    }

    [Fact]
    public void AValueRuleWithoutItsValueIsListedAsNotConsidered() =>
        Assert.Contains("Impact Hits", RuleEffects.NotConsidered(With("Beast", 1, row: ["Impact Hits", "Stomp Attack (1)"])));

    [Fact]
    public void EqualUnitsSpreadEvenlyAroundADraw()
    {
        var sampler = MeleeSimulation.Spread(
            Side("A", false, new SideUnit(Unit("A", 5))), Side("B", false, new SideUnit(Unit("B", 5))));
        sampler.Add(4000);
        var spread = sampler.Result();
        Assert.Equal(0, spread.Peak);
        Assert.Equal(11, spread.Bars.Count);
        Assert.Equal(spread.Win, spread.Loss, .04);
        Assert.Equal(1, spread.Win + spread.Draw + spread.Loss, 6);
    }

    [Fact]
    public void TheNumbersOfABarSumUpAwayFromThePeak()
    {
        var sampler = MeleeSimulation.Spread(
            Side("A", true, new SideUnit(Unit("A", 20, str: 5))), Side("B", false, new SideUnit(Unit("B", 20))));
        sampler.Add(2000);
        var spread = sampler.Result();
        foreach (var (bar, i) in spread.Bars.Select((b, i) => (b, i)))
        {
            Assert.Equal(bar.Difference >= spread.Peak, bar.Better);
            if (bar.Better && i + 1 < spread.Bars.Count)
                Assert.Equal(bar.Beyond, bar.Chance + spread.Bars[i + 1].Beyond, 6);
            if (!bar.Better && i > 0)
                Assert.Equal(bar.Beyond, bar.Chance + spread.Bars[i - 1].Beyond, 6);
        }
    }

    [Fact]
    public void ACombatKeepsItsKeyOverTheWireAndWhateverTheSidesAreCalled()
    {
        var combat = MeleeCombat.Of(Side("Mine", true, new SideUnit(Unit("A", 10, rules: "Impact Hits (D3)"))),
            Side("Opponent", false, new SideUnit(Unit("B", 10))));
        var sent = System.Text.Json.JsonSerializer.Deserialize<MeleeCombat>(
            System.Text.Json.JsonSerializer.Serialize(combat, MeleeCombat.Json), MeleeCombat.Json)!;
        var elsewhere = MeleeCombat.Of(combat.A with { Name = "Meine" }, combat.B with { Name = "Gegner" });
        Assert.Equal(combat.Key(), MeleeCombat.Of(sent.A, sent.B).Key());
        Assert.Equal(combat.Key(), elsewhere.Key());
        Assert.NotEqual(combat.Key(), MeleeCombat.Of(combat.A with { Charging = false }, combat.B).Key());
    }

    [Theory]
    [InlineData("Impact Hits (9D6)")]
    [InlineData("Stomp Attack (100000)")]
    public void ACombatWithAbsurdDiceIsRefused(string rule)
    {
        var combat = MeleeCombat.Of(Side("A", true, new SideUnit(Unit("A", 5, rules: rule))),
            Side("B", false, new SideUnit(Unit("B", 5))));
        Assert.Throws<ProPair.Domain.Common.DomainException>(combat.Check);
    }

    private static MeleeSide Heroes() => Side("A", false,
        new SideUnit(Unit("Hero one", 1, character: true, hp: 3, baseSize: "40×40")),
        new SideUnit(Unit("Hero two", 1, character: true, hp: 3, baseSize: "40×40")));

    private static MeleeSide Wall(int models = 20) => Side("B", false, new SideUnit(Unit("Wall", models, baseSize: "20×20")));

    [Fact]
    public void TwoHeroesSideBySideShareTheFiveModelsThreeToTwo()
    {
        var plan = MeleeSimulation.Field(Heroes(), Wall());
        Assert.Equal([3, 2], plan.Pieces.Where(p => p.Mine).Select(p => p.Strikers).OrderByDescending(x => x));
    }

    [Fact]
    public void AHeroClippedAtTheCornerIsStruckByOneModel()
    {
        var side = Heroes();
        var clipped = side with { Units = [side.Units[0] with { X = -30 }, side.Units[1] with { X = 50 }] };
        var plan = MeleeSimulation.Field(clipped, Wall());
        Assert.Equal([4, 1], plan.Pieces.Where(p => p.Mine).Select(p => p.Strikers));
    }

    [Fact]
    public void RankAndFileIsStruckBeforeASolitaryModelBesideIt()
    {
        var side = Side("A", false, new SideUnit(Unit("Blocks", 6, baseSize: "20×20"), Width: 3, X: -50),
            new SideUnit(Unit("Beast", 1, hp: 6, baseSize: "40×40", rules: "Solitary"), X: 10));
        var plan = MeleeSimulation.Field(side, Wall());
        var beast = plan.Pieces.Single(p => p.Mine && p.Kind == FieldKind.Alone);
        var blocks = plan.Pieces.Single(p => p.Mine && p.Kind == FieldKind.Unit);
        Assert.Equal(4, blocks.Strikers);
        Assert.Equal(1, beast.Strikers);
    }

    [Fact]
    public void TheFieldShowsEveryModelWhateverTheWidth()
    {
        foreach (var width in Enumerable.Range(1, 23))
        {
            var side = Side("A", false, new SideUnit(Unit("Mob", 23, baseSize: "20×20"), Width: width),
                new SideUnit(Unit("Boss", 1, character: true, baseSize: "40×40")));
            var plan = MeleeSimulation.Field(side, Wall());
            Assert.Equal(23, plan.Models.Count(m => m.Mine && m.Kind == FieldKind.Unit));
        }
    }

    [Fact]
    public void ModelsInContactAndTheRankBehindThemStrike()
    {
        var side = Side("A", false, new SideUnit(Unit("Blocks", 20, baseSize: "20×20"), Width: 5));
        var plan = MeleeSimulation.Field(side, Side("B", false, new SideUnit(Unit("Few", 3, baseSize: "20×20"), Width: 1)));
        var strikes = plan.Models.Where(m => m.Mine).GroupBy(m => m.Y).Select(rank => rank.Count(m => m.Strikes));
        Assert.Equal([3, 3, 0, 0], strikes);
    }

    [Fact]
    public void EveryPieceOfBothSidesHasItsOwnLetter()
    {
        var side = Side("A", false, new SideUnit(Unit("Blocks", 10, baseSize: "20×20")),
            new SideUnit(Unit("Boss", 1, character: true, baseSize: "20×20")));
        var plan = MeleeSimulation.Field(side, side);
        Assert.Equal(["A", "B", "C", "D"], plan.Pieces.Select(p => p.Mark).Order());
    }

    [Fact]
    public void ATapEndsTheUnitThere()
    {
        var plan = MeleeSimulation.Field(Wall(), Wall());
        var unit = plan.Pieces.First(p => p.Mine);
        Assert.Equal((7, unit.X), MeleeField.Tap(unit, unit.X + 6 * 20 + 1));
        Assert.Equal((7, unit.X - 40), MeleeField.Tap(unit, unit.X - 25));
        Assert.Equal((4, unit.X), MeleeField.Tap(unit, unit.X + 3 * 20 + 1));
        Assert.Equal((4, unit.X + 20), MeleeField.Tap(unit, unit.X + 21));
    }

    [Fact]
    public void ALoneModelBesideAWideUnitIsMovedIntoContact()
    {
        var side = Side("A", false, new SideUnit(Unit("Blocks", 5)),
            new SideUnit(Unit("Beast", 1, hp: 6, baseSize: "50×50", rules: "Solitary")));
        var plan = MeleeSimulation.Field(side, Side("B", false, new SideUnit(Unit("Few", 9), Width: 3)));
        var beast = plan.Pieces.Single(p => p.Mine && p.Kind == FieldKind.Alone);
        Assert.True(beast.Strikers + plan.Models.Count(m => !m.Mine && m.Aim == beast.Mark) > 0
                    || plan.Models.Any(m => m.Mine && m.Kind == FieldKind.Alone && m.Aim.Length > 0));
    }
}
