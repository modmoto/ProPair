using ProPair.Domain.Rules;

namespace ProPair.Domain.Tests;

public class ListRulesTests
{
    private static RuleCard Text(string name, string text = "Does something.") =>
        new(name, [new RuleSection(name, "Rule", [new RuleField("", [new TextRun(text)])])], []);

    private static UnitOption Option(string name, string? card, params UnitOption[] options) => new(name, card, [], options);

    private static ModelProfile Model(string name, params RuleRef[] rules) =>
        new(name, [new StatLine("Global", name, [], rules)]);

    private static readonly ArmyRules Army = new("daemon-legions",
        [
            new UnitRules("Myrmidons", [Model("Myrmidon", new RuleRef("Fury", "fury"))],
            [
                Option("Spear", "spear"),
                Option("Command Group", null),
                Option("Standard Bearer", "standard bearer", Option("Banner of Unity", "banner of unity")),
            ]),
            new UnitRules("Knight", [Model("Knight")],
            [
                new UnitOption("Horse", "horse",
                    [Model("Horse", new RuleRef("Swiftstride", "swiftstride")) with { Mount = "Horse" }], []),
                Option("Paired Weapons", "paired weapons", Option("Rune of Might", "rune of might")),
                Option("General", "general"),
                Option("Totem Bearer", "totem bearer#2"),
                Option("Weal and Woe", "weal and woe"),
                Option("Shamanism", null, Option("Insects", "insects")),
            ]),
            new UnitRules("Ghaa, the Chefling", [Model("Ghaa")], []),
        ],
        new Dictionary<string, RuleCard>
        {
            ["fury"] = Text("Fury"),
            ["spear"] = new("Spear", [new RuleSection("Spear", "Melee Weapon",
                [new RuleField("", [new TextRun("Fight in Extra Rank", Bold: true, Card: "extra rank")])])], []),
            ["extra rank"] = Text("Fight in Extra Rank"),
            ["standard bearer"] = Text("Standard Bearer"),
            ["banner of unity"] = Text("Banner of Unity"),
            ["horse"] = new("Horse", [], [Model("Horse", new RuleRef("Swiftstride", "swiftstride"))]),
            ["swiftstride"] = Text("Swiftstride"),
            ["paired weapons"] = Text("Paired Weapons"),
            ["rune of might"] = Text("Rune of Might"),
            ["general"] = Text("General"),
            ["totem bearer"] = Text("Totem Bearer", "The common one."),
            ["totem bearer#2"] = Text("Totem Bearer", "The knight's own."),
            ["weal and woe"] = Text("Weal and Woe"),
            ["insects"] = Text("Insects"),
            ["unused"] = Text("Unused"),
        },
        new Dictionary<string, string> { ["fury"] = "fury", ["totem bearer"] = "totem bearer" });

    /// <summary>"word→card" for every tappable part, in order.</summary>
    private static string[] Terms(string line)
    {
        var list = ListRules.Annotate(Army, line);
        return list.Lines.SelectMany(l => l.Terms).Select(t => $"{line.Substring(t.Start, t.Length)}→{t.Card}").ToArray();
    }

    [Fact]
    public void An_option_written_without_its_value_takes_it_from_the_army_book()
    {
        var army = new ArmyRules("ogre-khans", [new UnitRules("Giant", [Model("Giant")], [Option("First Strike (Fury)", "first strike")])],
            new Dictionary<string, RuleCard> { ["first strike"] = Text("First Strike") }, new Dictionary<string, string>());
        var card = ListRules.Annotate(army, "260 - Giant, First Strike").Cards["@0"];
        Assert.Contains(Rules(card), r => r.Name == "First Strike (Fury)");
    }

    [Fact]
    public void Unit_and_every_upgrade_open_their_own_card() =>
        Assert.Equal(
            ["Myrmidons→@0", "Spear→spear", "Standard Bearer→standard bearer", "Banner of Unity→banner of unity"],
            Terms("295 - 15 Myrmidons, Spear, Standard Bearer (Banner of Unity)"));

    /// <summary>All rules of a unit card, block by block.</summary>
    private static IEnumerable<RuleRef> Rules(ListCard card) =>
        card.Profile.SelectMany(s => s.Rows.SelectMany(r => r.Rules).Concat(s.Rules));

    [Fact]
    public void Unit_card_has_its_own_rules_and_the_upgrades_of_the_line_marked_as_such()
    {
        var list = ListRules.Annotate(Army, "295 - 15 Myrmidons, Spear, Flag of Nowhere, Standard Bearer");

        // the spear is a weapon: it stands with the attacks, of which this unit has none here
        Assert.Equal([new RuleRef("Spear", "spear", true), new RuleRef("Fury", "fury"),
                new RuleRef("Flag of Nowhere", null, true), new RuleRef("Standard Bearer", "standard bearer", true)],
            Rules(list.Cards["@0"]).OrderByDescending(r => r.Name == "Spear"));
    }

    [Fact]
    public void Everything_named_on_a_card_comes_along_and_nothing_else()
    {
        var cards = ListRules.Annotate(Army, "295 - 15 Myrmidons, Spear").Cards.Keys.Order(StringComparer.Ordinal);

        // special rule of the profile, rule named inside the spear's text
        Assert.Equal(["@0", "extra rank", "fury", "spear"], cards);
    }

    [Fact]
    public void A_mount_adds_its_profile_to_the_unit()
    {
        var list = ListRules.Annotate(Army, "170 - Knight, Horse");

        Assert.Contains(new RuleRef("Swiftstride", "swiftstride", true), Rules(list.Cards["@0"]));
        Assert.True(list.Cards.ContainsKey("swiftstride"));
    }

    [Fact]
    public void Counted_options_in_brackets_are_found_below_their_parent()
    {
        Assert.Equal(["Knight→@0", "Paired Weapons→paired weapons", "Rune of Might→rune of might"],
            Terms("380 - Knight, Paired Weapons (2x Rune of Might)"));
        Assert.Contains(new RuleRef("2x Rune of Might", "rune of might", true),
            Rules(ListRules.Annotate(Army, "380 - Knight, Paired Weapons (2x Rune of Might)").Cards["@0"]));
    }

    [Fact]
    public void A_group_without_a_text_is_plain_but_what_it_holds_opens() =>
        Assert.Equal(["Knight→@0", "Insects→insects"], Terms("380 - Knight, Shamanism (Insects)"));

    [Fact]
    public void Joined_names_are_separated_unless_the_whole_is_a_name()
    {
        Assert.Equal(["Knight→@0", "General→general"], Terms("380 - Knight, General and The Dead Arise"));
        Assert.Equal(["Knight→@0", "Weal and Woe→weal and woe"], Terms("380 - Knight, Weal and Woe"));
    }

    [Fact]
    public void The_units_own_option_wins_over_the_common_one() =>
        Assert.Equal(["Knight→@0", "Totem Bearer→totem bearer#2"], Terms("380 - Knight, Totem Bearer"));

    [Fact]
    public void Singular_counts_commas_in_names_and_other_apostrophes_are_found()
    {
        Assert.Equal(["Myrmidon→@0"], Terms("100 - Myrmidon"));
        Assert.Equal(["Ghaa, the Chefling→@0"], Terms("500 - Ghaa, the Chefling"));
        Assert.Equal(["Myrmidons→@0"], Terms("575 15x Myrmidons"));
    }

    [Fact]
    public void Unknown_units_keep_known_rules_and_other_lines_stay_plain()
    {
        Assert.Equal(["Fury→fury"], Terms("100 - Something Else, Fury"));
        Assert.Empty(Terms("Characters"));
        Assert.Empty(Terms("4000"));
    }

    private static readonly ForeignNames French = ForeignNames.From(
    [
        ("Spear", "Lance"), ("Lance", "Lance de cavalerie"), ("Standard Bearer", "Porte-étendard"),
        ("Banner of Unity", "Bannière d’unité"), ("Myrmidons", "Myrmidons"), ("Myrmidon", "Mirmidon"),
        ("General", "Général"), ("Insects", "Insectes"), ("Fury", "Fureur"),
    ]);

    private static string[] FrenchTerms(string list)
    {
        var annotated = ListRules.Annotate(Army, list, French);
        var lines = list.Split('\n');
        return annotated.Lines
            .SelectMany(l => l.Terms.Select(t => $"{lines[l.Index].Substring(t.Start, t.Length)}→{t.Card}"))
            .ToArray();
    }

    [Fact]
    public void A_french_list_is_read_in_french_with_or_without_accents_and_in_plural()
    {
        Assert.Equal(
            ["Mirmidons→@0", "Lance→spear", "Porte-etendard→standard bearer", "Bannière d'unité→banner of unity"],
            FrenchTerms("295 - 15 Mirmidons, Lance, Porte-etendard (Bannière d'unité)"));
        Assert.Equal(["Knight→@0", "Général→general"], FrenchTerms("200 - Knight, Général et Porte-bonheur\n100 - Fureur, Lance"));
    }

    [Fact]
    public void The_unit_card_keeps_the_french_names_as_written()
    {
        var list = ListRules.Annotate(Army, "295 - Myrmidons, Lance, Porte-étendard", French);

        Assert.Equal([new RuleRef("Lance", "spear", true), new RuleRef("Porte-étendard", "standard bearer", true)],
            Rules(list.Cards["@0"]).Where(r => r.Upgrade).OrderBy(r => r.Name, StringComparer.Ordinal));
        Assert.Equal("Spear", list.Cards["spear"].Name);
    }

    [Fact]
    public void An_english_list_never_uses_the_translation()
    {
        // one French looking word is not enough: "Lance" stays unknown here instead of opening the spear
        Assert.Equal(["Myrmidons→@0", "Spear→spear"], FrenchTerms("295 - Myrmidons, Spear, Lance"));
        Assert.Equal(["Myrmidons→@0"], FrenchTerms("295 - Myrmidons, Lance"));
    }

    [Fact]
    public void Lines_are_numbered_like_the_list_and_broken_lines_do_no_harm()
    {
        var list = ListRules.Annotate(Army, "Core\r\n295 - 15 Myrmidons, Spear\r\n200 - Knight (,\n100 - , )(");

        Assert.Equal([1, 2], list.Lines.Select(l => l.Index));
    }

    [Fact]
    public void What_stands_in_the_bracket_of_first_strike_is_no_rule_of_its_own()
    {
        var rules = Rules(ListRules.Annotate(Army, "295 - 15 Myrmidons, First Strike (Fury)").Cards["@0"])
            .Where(r => r.Upgrade).Select(r => r.Name);

        Assert.Equal(["First Strike (Fury)"], rules);
    }

    [Fact]
    public void An_upgrade_named_without_the_bracket_of_its_option_still_finds_it()
    {
        var army = Army with
        {
            Units = [new UnitRules("Bastion", [Model("Bastion")], [Option("Exclusive (Infernal Warrior)", "fury")])],
        };
        var list = ListRules.Annotate(army, "310 - Bastion, Exclusive");

        Assert.Contains("fury", list.Lines.SelectMany(l => l.Terms).Select(t => t.Card));
    }
}
