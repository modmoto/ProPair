using ProPair.Domain.Rules;

namespace ProPair.Domain.Tests;

public class UnitProfileTests
{
    private static StatLine Line(string kind, string name, string stats, params string[] rules) => new(kind, name,
        stats.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split(':')).Select(s => new Stat(s[0], s[1]))
            .ToList(),
        rules.Select(r => new RuleRef(r, null)).ToList());

    private static StatChange Add(string source, string line, string stat, string by, bool weapon = false) =>
        new(source, line, stat, ChangeKind.Add, by, weapon);

    private static StatChange[] Always(string source, string stat, string value) =>
    [
        new(source, "Offensive", stat, ChangeKind.AtMost, value, true),
        new(source, "Offensive", stat, ChangeKind.AtLeast, value, true),
    ];

    // the priest on its bell, as in the army book: the crew fights with great weapons, the chassis is part of it
    private static readonly ModelProfile Priest = new("Swarm Priest",
    [
        Line("Global", "Swarm Priest", "Adv:5 Mar:5 Dis:5", "Callous"),
        Line("Defensive", "Swarm Priest", "HP:3 Def:2 Res:3 Arm:0"),
        Line("Offensive", "Swarm Priest", "Att:1 Off:2 Str:3 AP:0 Agi:4", "Hand Weapon"),
        Line("Size", "Swarm Priest", "Height:1"),
    ]);

    private static readonly Mounted Platform = new(new MountRef("Sacred Platform", "platform", true),
    [
        new ModelProfile("Sacred Platform",
        [
            Line("Global", "Sacred Platform", "Adv:0 Mar:3 Dis:C", "Terror"),
            Line("Defensive", "Sacred Platform", "HP:7 Def:1 Res:5 Arm:C", "Aegis (5+)"),
            Line("Offensive", "Acolyte (8)", "Att:1 Off:3 Str:3 AP:0 Agi:4", "Great Weapon"),
        ], "Sacred Platform",
        [
            Add("great weapon", "Offensive", "Str", "2", true), .. Always("great weapon", "Agi", "0"),
            new StatChange("sacred platform", "Defensive", "Arm", ChangeKind.Add, "1", ToRider: true),
        ]),
        new ModelProfile("Chassis",
            [Line("Offensive", "Chassis", "Str:5 AP:2"), Line("Size", "Chassis", "Height:5")], "Sacred Platform"),
    ]);

    /// <summary>"Str:3(4)[5]": printed 3, always 4, sometimes 5.</summary>
    private static string Row(IReadOnlyList<ProfileSection> profile, string kind, int row = 0) => string.Join(" ",
        profile.Single(s => s.Kind == kind).Rows[row].Cells.Select(c =>
            $"{c.Label}:{c.Value}{(c.Now is null ? "" : $"({c.Now})")}{(c.Conditional is null ? "" : $"[{c.Conditional}]")}"));

    private static Taken Upgrade(string name, string? kind, params StatChange[] changes) =>
        new(new RuleRef(name, null), new UnitOption(name, null, [], [], changes), kind, null, 1);

    [Fact]
    public void The_mount_replaces_global_and_defensive_values_except_where_it_says_as_the_rider()
    {
        var profile = UnitProfile.Build([Priest], [Platform], []);

        Assert.Equal("Cha:5\"(0\") Mob:5\"(3\") Dis:5 Hgt:1(5)", Row(profile, "Global"));
        // armour: the rider's, which this mount raises
        Assert.Equal("HP:3(7) Def:2(1) Res:3(5) Arm:0(1)", Row(profile, "Defensive"));
    }

    [Fact]
    public void Rider_and_mount_attack_in_rows_of_their_own_with_their_own_weapons()
    {
        var profile = UnitProfile.Build([Priest], [Platform], []);

        var attacks = profile.Single(s => s.Kind == "Offensive").Rows;
        Assert.Equal(["Swarm Priest", "Acolyte (8)", "Chassis"], attacks.Select(r => r.Name));
        Assert.Equal([null, "Sacred Platform", "Sacred Platform"], attacks.Select(r => r.Mount?.Name));
        Assert.Equal("Att:1 Off:2 Str:3 AP:0 Agi:4", Row(profile, "Offensive"));
        Assert.Equal("Att:1 Off:3 Str:3(5) AP:0 Agi:4(0)", Row(profile, "Offensive", 1));
        Assert.Equal("Str:5 AP:2", Row(profile, "Offensive", 2));
    }

    [Fact]
    public void What_a_chosen_mount_brings_is_an_upgrade()
    {
        var profile = UnitProfile.Build([Priest], [Platform], []);

        var global = profile.Single(s => s.Kind == "Global").Rules;
        Assert.Equal([("Callous", false), ("Terror", true)], global.Select(r => (r.Name, r.Upgrade)));
    }

    [Fact]
    public void Upgrades_change_values_and_stand_in_the_block_they_change()
    {
        var profile = UnitProfile.Build([Priest], [],
        [
            Upgrade("Shield", "Rule", Add("shield", "Defensive", "Arm", "1")),
            Upgrade("Halberd", "Melee Weapon", Add("halberd", "Offensive", "Str", "1", true)),
            Upgrade("Wizard Master", "Rule"),
        ]);

        Assert.Equal("HP:3 Def:2 Res:3 Arm:0(1)", Row(profile, "Defensive"));
        Assert.Equal("Att:1 Off:2 Str:3(4) AP:0 Agi:4", Row(profile, "Offensive"));
        Assert.Equal("Shield", Assert.Single(profile.Single(s => s.Kind == "Defensive").Rules).Name);
        Assert.Equal(["Hand Weapon", "Halberd"], profile.Single(s => s.Kind == "Offensive").Rows[0].Rules.Select(r => r.Name));
        Assert.Contains(profile.Single(s => s.Kind == "Global").Rules, r => r is { Name: "Wizard Master", Upgrade: true });
    }

    [Fact]
    public void A_chosen_weapon_replaces_the_one_carried_and_two_carried_ones_are_not_assumed()
    {
        var armed = Priest with
        {
            Changes = [Add("great weapon", "Offensive", "Str", "2", true), Add("spear", "Offensive", "AP", "1", true)],
        };

        Assert.Equal("Att:1 Off:2 Str:3 AP:0 Agi:4", Row(UnitProfile.Build([armed], [], []), "Offensive"));
        Assert.Equal("Att:1 Off:2 Str:3(4) AP:0 Agi:4", Row(UnitProfile.Build([armed], [],
            [Upgrade("Halberd", "Melee Weapon", Add("halberd", "Offensive", "Str", "1", true))]), "Offensive"));
    }

    [Fact]
    public void Items_add_up_by_their_number_and_offensive_values_end_at_ten()
    {
        var runes = Upgrade("Rune of Might", "Weapon Enchant",
            Add("rune of might", "Offensive", "Str", "1"),
            Add("rune of might", "Offensive", "Str", "1") with { Needs = 2 },
            Add("rune of might", "Offensive", "Agi", "9"));

        Assert.Equal("Att:1 Off:2 Str:3(4) AP:0 Agi:4(10)", Row(UnitProfile.Build([Priest], [], [runes]), "Offensive"));
        Assert.Equal("Att:1 Off:2 Str:3(5) AP:0 Agi:4(10)",
            Row(UnitProfile.Build([Priest], [], [runes with { Count = 2 }]), "Offensive"));
    }

    // the sloop of the army book: the lance is written at the crew, the chassis has none
    private static readonly ModelProfile Sloop = new("Sky Sloop",
        [
            Line("Defensive", "Sky Sloop", "HP:4 Arm:2"),
            Line("Offensive", "Crew (2)", "Str:3 AP:0") with { Carries = ["light lance"] },
            Line("Offensive", "Chassis", "Str:5 AP:2") with { Carries = ["sky reaper"] },
        ],
        Changes:
        [
            Add("light lance", "Offensive", "Str", "1", true) with { Conditional = true },
            Add("light lance", "Offensive", "AP", "1", true) with { Conditional = true },
        ]);

    [Fact]
    public void A_bonus_of_the_charge_stands_beside_the_value_only_where_the_weapon_is_carried()
    {
        var profile = UnitProfile.Build([Sloop], [], []);

        Assert.Equal("Str:3[4] AP:0[1]", Row(profile, "Offensive"));
        Assert.Equal("Str:5 AP:2", Row(profile, "Offensive", 1));
    }

    [Fact]
    public void Conditional_bonuses_come_on_top_of_what_always_applies()
    {
        var profile = UnitProfile.Build([Sloop], [],
        [
            Upgrade("Rune", "Weapon Enchant", Add("rune", "Offensive", "Str", "1")),
            Upgrade("Shield", "Rule", Add("shield", "Defensive", "Arm", "1") with { Conditional = true }),
        ]);

        Assert.Equal("Str:3(4)[5] AP:0[1]", Row(profile, "Offensive"));
        // nothing written at a row: it counts for every attack
        Assert.Equal("Str:5(6) AP:2", Row(profile, "Offensive", 1));
        Assert.Equal("HP:4 Arm:2[3]", Row(profile, "Defensive"));
    }
}
