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

        var change = Assert.Single(model.Options.Single(o => o.Name == "Spear").Changes!);
        Assert.Equal(new StatChange("spear", "Offensive", "AP", ChangeKind.Add, "1", Weapon: true), change);
        // once per game: not part of the profile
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
    public void The_shield_counts_although_it_is_marked_as_conditional()
    {
        const string army = """
            { "catalogue": { "id": "cat", "sharedSelectionEntries": [ { "id": "unit", "name": "Guard", "type": "unit",
              "selectionEntries": [ { "id": "o", "name": "Shield", "type": "upgrade", "modifiers": [
                { "field": "t-ap", "type": "increment", "value": 1, "affects": "self.profiles.Defensive",
                  "comment": "<conditional> see rule" } ] } ] } ] } }
            """;

        var rules = Assert.Single(RulesTranslator.Translate(new Dictionary<string, string>
        {
            ["_t9a.gamesystem.json"] = GameSystem, ["daemon_legions.cat.json"] = army,
        }));

        Assert.Single(Assert.Single(Assert.Single(rules.Units).Options).Changes!);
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
