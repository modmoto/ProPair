using System.Text.Json;
using ProPair.Adapters.NewRecruit.Acl;
using ProPair.Domain.Rules;

namespace ProPair.Application.Tests;

public class RulesTranslatorTests
{
    // the shape of the army books, cut down: a shared file with texts, an army with one unit, an upgrade and a mount
    private const string GameSystem = """
        { "gameSystem": { "id": "gs",
          "profileTypes": [ { "name": "Offensive", "characteristicTypes": [ { "id": "t-ap", "name": "AP" }, { "id": "t-mar", "name": "Mar" } ] } ],
          "sharedProfiles": [
            { "id": "r-fury", "name": "Fury", "typeName": "Attack Attribute",
              "characteristics": [ { "name": "Attack Attribute", "$text": "One more hit on a <b>6</b>." } ] },
            { "id": "r-reach", "name": "Fight in Extra Rank", "typeName": "Rule",
              "characteristics": [ { "name": "Rule", "$text": "One rank more." } ] }
        ] } }
        """;

    private const string Daemons = """
        { "catalogue": { "id": "cat",
          "entryLinks": [ { "id": "l1", "name": "Myrmidons", "type": "selectionEntry", "targetId": "unit" } ],
          "sharedSelectionEntries": [
            { "id": "unit", "name": "Myrmidons", "type": "unit",
              "selectionEntries": [ { "id": "model", "name": "Myrmidon", "type": "model",
                "profiles": [
                  { "id": "p1", "name": "Myrmidons (Global)", "typeName": "Global", "characteristics": [
                      { "name": "Adv", "$text": "5" }, { "name": "Rsr", "$text": "" },
                      { "name": "Rules", "$text": "Stomp Attack (1), Swift" } ] },
                  { "id": "p2", "name": "Myrmidon", "typeName": "Offensive", "characteristics": [
                      { "name": "Att", "$text": "1" }, { "name": "Rules", "$text": "Fury" } ] } ],
                "selectionEntryGroups": [ { "id": "g", "name": "Weapons", "selectionEntries": [
                  { "id": "o-spear", "name": "Spear", "type": "upgrade",
                    "infoLinks": [ { "id": "i1", "name": "Spear", "targetId": "w-spear" } ] },
                  { "id": "o-banner", "name": "Banner", "type": "upgrade",
                    "infoLinks": [ { "id": "i2", "name": "Banner", "targetId": "banner" } ] } ] } ],
                "entryLinks": [ { "id": "l2", "name": "Steed", "type": "selectionEntry", "targetId": "steed" } ]
              } ] },
            { "id": "steed", "name": "Steed", "type": "mount", "profiles": [
                { "id": "p3", "name": "Steed", "typeName": "Offensive", "characteristics": [ { "name": "Att", "$text": "2" } ] } ] }
          ],
          "sharedProfiles": [ { "id": "w-spear", "name": "Spear", "typeName": "Melee Weapon", "characteristics": [
              { "name": "Melee Weapon", "$text": "+1 AP. <b>Fight in Extra Rank</b>." } ],
            "modifiers": [
              { "field": "t-ap", "type": "increment", "value": 1, "affects": "self.profiles.Offensive" },
              { "field": "t-ap", "type": "increment", "value": 1, "affects": "entries.recursive.profiles.Offensive" },
              { "field": "t-ap", "type": "increment", "value": 2, "affects": "self.profiles.Offensive",
                "comment": "<conditional> Charging" },
              { "field": "t-ap", "type": "increment", "value": 5, "affects": "self.profiles.Offensive",
                "conditions": [ { "type": "atLeast", "childId": "unit", "scope": "roster", "value": 1 } ] } ] },
            { "id": "banner", "name": "Banner", "typeName": "Banner Enchant", "characteristics": [
              { "name": "Banner Enchant", "$text": "<b>One use only.</b> +1 AP." } ],
            "modifiers": [ { "field": "t-ap", "type": "increment", "value": 1, "affects": "self.profiles.Offensive" } ] } ]
        } }
        """;

    private static readonly ArmyRules Army = Assert.Single(RulesTranslator.Translate(new Dictionary<string, string>
    {
        ["_t9a.gamesystem.json"] = GameSystem,
        ["daemon_legions.cat.json"] = Daemons,
    }));

    [Fact]
    public void Army_and_unit_come_with_the_profile_of_the_model()
    {
        Assert.Equal("daemon-legions", Army.ArmyId);
        var unit = Assert.Single(Army.Units, u => u.Name == "Myrmidons");
        var model = Assert.Single(unit.Models);
        Assert.Equal([new Stat("Adv", "5")], model.Lines[0].Stats);
        Assert.Equal(["fury"], model.Lines[1].Carries!);
        // rules stay with the characteristics they are written under
        Assert.Equal(["Stomp Attack (1)", "Swift"], model.Lines[0].Rules.Select(r => r.Name));
        var fury = Assert.Single(model.Lines[1].Rules);
        Assert.Equal("Fury", Army.Cards[fury.Card!].Name);
        Assert.Null(model.Lines[0].Rules[1].Card);
    }

    [Fact]
    public void An_upgrade_keeps_what_it_changes_unless_that_depends_on_something()
    {
        var model = Army.Units.Single(u => u.Name == "Myrmidons").Options.Single(o => o.Name == "Myrmidon");

        // the one marked as conditional is kept as such; the one depending on the army is left out
        Assert.Equal(
        [
            new StatChange("spear", "Offensive", "AP", ChangeKind.Add, "1", Weapon: true),
            new StatChange("spear", "Offensive", "AP", ChangeKind.Add, "2", Weapon: true, Conditional: true),
        ], model.Options.Single(o => o.Name == "Spear").Changes!);
        // once per game and not marked: not part of the profile
        Assert.Null(model.Options.Single(o => o.Name == "Banner").Changes);
    }

    [Fact]
    public void Groups_are_dissolved_and_upgrades_carry_their_text_with_named_rules_linked()
    {
        var model = Army.Units.Single(u => u.Name == "Myrmidons").Options.Single(o => o.Name == "Myrmidon");
        var spear = Assert.Single(model.Options, o => o.Name == "Spear");

        var text = Assert.Single(Assert.Single(Army.Cards[spear.Card!].Sections).Fields).Text;
        Assert.Equal("Fight in Extra Rank", Army.Cards[Assert.Single(text, r => r.Card is not null).Card!].Name);
    }

    [Fact]
    public void A_mount_is_an_option_with_a_profile_not_part_of_the_unit()
    {
        var unit = Army.Units.Single(u => u.Name == "Myrmidons");
        var steed = unit.Options.Single(o => o.Name == "Myrmidon").Options.Single(o => o.Name == "Steed");

        Assert.DoesNotContain(unit.Models, m => m.Name == "Steed");
        Assert.Equal("Steed", Assert.Single(steed.Models).Mount);
        Assert.Equal("Steed", Assert.Single(Army.Cards[steed.Card!].Models).Name);
    }

    [Fact]
    public void Mobility_set_as_the_old_march_distance_is_halved()
    {
        const string army = """
            { "catalogue": { "id": "cat", "sharedSelectionEntries": [ { "id": "unit", "name": "Guard", "type": "unit",
              "selectionEntries": [ { "id": "o", "name": "Wings", "type": "upgrade", "modifiers": [
                { "field": "t-mar", "type": "set", "value": 16, "affects": "self.profiles.Global" } ] } ] } ] } }
            """;

        var rules = Assert.Single(RulesTranslator.Translate(new Dictionary<string, string>
        {
            ["_t9a.gamesystem.json"] = GameSystem, ["daemon_legions.cat.json"] = army,
        }));

        Assert.Equal("8", Assert.Single(Assert.Single(Assert.Single(rules.Units).Options).Changes!).Value);
    }

    // texts of a weapon and a banner that name rules without marking them
    private const string Archers = """
        { "catalogue": { "id": "cat",
          "sharedProfiles": [
            { "id": "quick", "name": "Quick to Fire", "typeName": "Attack Attribute",
              "characteristics": [ { "name": "Attack Attribute", "$text": "Shoots on the march." } ] },
            { "id": "dice", "name": "Dice", "typeName": "Rule",
              "characteristics": [ { "name": "Rule", "$text": "Six sided." } ] },
            { "id": "bow", "name": "Long Bow", "typeName": "Ranged Weapon", "characteristics": [
              { "name": "Aim", "typeId": "t-aim", "$text": "" }, { "name": "Range", "typeId": "t-range", "$text": "30\"" },
              { "name": "Attack Attributes", "typeId": "t-attr",
                "$text": "Quick to Fire<br><table><tr><td>Long Bow</td><td>X</td></tr></table>" } ] },
            { "id": "flag", "name": "War Flag", "typeName": "Banner Enchant", "characteristics": [
              { "name": "Banner Enchant", "$text": "Roll Dice: the unit gains Fury and Quick to Fire. Furyless units do not." } ] } ],
          "sharedSelectionEntries": [ { "id": "unit", "name": "Archers", "type": "unit",
            "profiles": [ { "id": "p", "name": "Archer", "typeName": "Offensive", "characteristics": [
              { "name": "Rules", "$text": "Fury, Multiple Wounds (2, towards Height (4-5)), Long Bow" } ] } ],
            "selectionEntries": [
              { "id": "o-bow", "name": "Long Bow", "type": "upgrade", "infoLinks": [
                { "id": "l-bow", "name": "Long Bow", "targetId": "bow",
                  "modifiers": [ { "field": "t-aim", "type": "set", "value": "3+" } ] } ] },
              { "id": "o-flag", "name": "War Flag", "type": "upgrade",
                "infoLinks": [ { "id": "l-flag", "name": "War Flag", "targetId": "flag" } ] } ] } ]
        } }
        """;

    private static ArmyRules Translated(string army) => Assert.Single(RulesTranslator.Translate(
        new Dictionary<string, string> { ["_t9a.gamesystem.json"] = GameSystem, ["daemon_legions.cat.json"] = army }));

    private static RuleSection Section(ArmyRules rules, string upgrade) => Assert.Single(rules.Cards[
        Assert.Single(Assert.Single(rules.Units).Options, o => o.Name == upgrade).Card!].Sections);

    /// <summary>"text→rule" for every part of a field that opens a rule.</summary>
    private static string[] Links(ArmyRules rules, RuleField field) => field.Text.Where(r => r.Card is not null)
        .Select(r => $"{r.Text}→{rules.Cards[r.Card!].Name}").ToArray();

    [Fact]
    public void Special_rules_open_wherever_a_text_names_them_but_not_words_the_rulebook_merely_explains()
    {
        var rules = Translated(Archers);

        var banner = Assert.Single(Section(rules, "War Flag").Fields);

        Assert.Equal(["Fury→Fury", "Quick to Fire→Quick to Fire"], Links(rules, banner));
        Assert.Equal("Roll Dice: the unit gains Fury and Quick to Fire. Furyless units do not.",
            string.Concat(banner.Text.Select(r => r.Text)));
    }

    [Fact]
    public void A_ranged_weapon_has_the_values_of_the_unit_and_no_second_table_in_its_attributes()
    {
        var rules = Translated(Archers);

        var fields = Section(rules, "Long Bow").Fields;

        Assert.Equal(["Aim", "Range", "Attack Attributes"], fields.Select(f => f.Label));
        Assert.Equal("3+", Assert.Single(fields[0].Text).Text);
        Assert.Equal("Quick to Fire", string.Concat(fields[2].Text.Select(r => r.Text)));
        Assert.Equal(["Quick to Fire→Quick to Fire"], Links(rules, fields[2]));
    }

    [Fact]
    public void A_value_with_brackets_of_its_own_stays_one_rule()
    {
        var model = Assert.Single(Assert.Single(Translated(Archers).Units).Models);

        Assert.Equal(["Fury", "Multiple Wounds (2, towards Height (4-5))", "Long Bow"],
            Assert.Single(model.Lines).Rules.Select(r => r.Name));
    }

    [Theory]
    [InlineData("A <b>bold</b> and <i>quiet</i> word.", "A |*bold*| and |_quiet_| word.")]
    [InlineData("One.<br> <br> <br> Two.<br>", "One.|\n|\n|Two.")]
    [InlineData("Roll 1--3:\n&bull; <span class=\"x\">always</span>", "Roll 1–3:|\n|• always")]
    [InlineData("<table><tr><th>Aim</th><th>Str</th></tr><tr><td>3+</td><td>4</td></tr></table>", "Aim · Str|\n|3+ · 4")]
    [InlineData("<script>alert(1)</script> Height < 3", "alert(1) Height < 3")]
    public void Markup_becomes_plain_runs(string markup, string expected) =>
        Assert.Equal(expected, string.Join('|', RuleMarkup.Parse(markup)
            .Select(r => r.Bold ? $"*{r.Text}*" : r.Italic ? $"_{r.Text}_" : r.Text)));
}

public class TranslationTranslatorTests
{
    [Fact]
    public void Names_are_kept_whole_rules_are_not()
    {
        // the shape of New Recruit: the dictionary travels as text inside the answer
        var content = JsonSerializer.Serialize(new
        {
            data = new Dictionary<string, string>
            {
                ["Spear"] = "Lance",
                ["Lance"] = "Lance de cavalerie",
                ["Standard Bearer"] = "Porte-étendard",
                ["A rule text with <b>markup</b>."] = "Un texte.",
                [new string('a', 80)] = "Trop long",
                ["10"] = "10",
            },
        });

        var names = TranslationTranslator.Translate(JsonSerializer.Serialize(new { name = "FR", content }));

        Assert.Equal(3, names.English.Count);
        Assert.Equal(["Spear"], names.Find("Lance"));
        Assert.Equal(["Standard Bearer"], names.Find("porte-etendard"));
    }

    [Theory]
    [InlineData("""{ "error": 1, "message": "No method provided" }""")]
    [InlineData("""{ "content": "{ \"id\": 1 }" }""")]
    [InlineData("[]")]
    public void Anything_else_gives_no_names(string answer) =>
        Assert.Empty(TranslationTranslator.Translate(answer).English);
}
