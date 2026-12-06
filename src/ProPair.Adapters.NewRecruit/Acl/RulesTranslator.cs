using System.Text.Json;
using System.Text.RegularExpressions;
using ProPair.Domain.GameSystems;
using ProPair.Domain.Rules;

namespace ProPair.Adapters.NewRecruit.Acl;

/// <summary>
/// Anti-corruption layer for the army books New Recruit builds its lists from (BattleScribe JSON): one catalogue per
/// army plus shared files (game system, common items, spells), everything tied together by ids. Out comes one
/// self-contained <see cref="ArmyRules"/> per army of the game system.
/// <list type="bullet">
/// <item>A profile is either a block of characteristics ("Global", "Defensive", "Offensive", "Size") or a text.</item>
/// <item>A unit's own profiles are those of its models (and of a mount it must have); chosen mounts come with
///   their option.</item>
/// <item>Groups of options are only structure of the army builder and are dissolved.</item>
/// <item>Changes of characteristics ("modifiers" with "affects") are kept per upgrade and per model; those the army
///   books mark "&lt;conditional&gt;" (charge, duel, shield …) are kept as such. Left out: those with conditions on
///   the rest of the army, changes of rule names, and unmarked bonuses of items used once or activated.</item>
/// <item>A text of a weapon or item shows it as the list takes it: what a link sets on it (e.g. the aim of a
///   ranged weapon) counts.</item>
/// <item>Rules named in a text can be opened: every name written in bold, and the special rules a model, weapon or
///   item can have wherever they are written.</item>
/// </list>
/// </summary>
public static partial class RulesTranslator
{
    /// <summary>Raise it when the translation changes: stored rules are then built again.</summary>
    public const int Version = 6;

    private const int MaxDepth = 8;

    private static readonly string[] StatKinds = ["Global", "Defensive", "Offensive", "Size"];

    /// <param name="files">File name and content.</param>
    public static IReadOnlyList<ArmyRules> Translate(IReadOnlyDictionary<string, string> files)
    {
        var documents = files.ToDictionary(f => f.Key, f => JsonDocument.Parse(f.Value));
        try
        {
            var roots = documents.ToDictionary(d => d.Key, d => Root(d.Value));
            var byId = new Dictionary<string, JsonElement>();
            foreach (var root in roots.Values) Index(root, byId);
            // shared files start with "_"
            var shared = roots.Where(r => r.Key.StartsWith('_')).OrderBy(r => r.Key, StringComparer.Ordinal)
                .Select(r => r.Value).ToList();

            return GameSystem.NinthAge.Armies
                .Select(army => (army.Id, File: $"{army.Id.Replace('-', '_')}.cat.json"))
                .Where(a => roots.ContainsKey(a.File))
                .Select(a => new Army(byId).Translate(a.Id, roots[a.File], shared))
                .ToList();
        }
        finally
        {
            foreach (var document in documents.Values) document.Dispose();
        }
    }

    /// <summary>One army while it is built.</summary>
    private sealed class Army(Dictionary<string, JsonElement> byId)
    {
        private readonly Dictionary<string, RuleCard> _cards = [];
        private readonly Dictionary<string, string> _keys = [];   // content of a card → its key
        private readonly Dictionary<string, string> _names = [];
        private readonly Dictionary<string, string> _characteristics = []; // type id → name, e.g. "Str"

        public ArmyRules Translate(string armyId, JsonElement catalogue, IReadOnlyList<JsonElement> shared)
        {
            foreach (var type in shared.SelectMany(r => Items(r, "profileTypes")))
                foreach (var characteristic in Items(type, "characteristicTypes"))
                    _characteristics[Text(characteristic, "id")] = Text(characteristic, "name");

            // all texts by name, the army's own first
            AddTexts(catalogue);
            foreach (var root in shared) AddTexts(root);

            var units = UnitEntries(catalogue).Select(Unit).ToList();
            LinkNamedRules(units);
            return new ArmyRules(armyId, units, _cards, _names, ArmyRules.CurrentFormat);
        }

        private void AddTexts(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in node.EnumerateArray()) AddTexts(item);
                return;
            }

            if (node.ValueKind != JsonValueKind.Object) return;
            if (Section(node) is { } section)
            {
                var key = Card(new RuleCard(section.Title, [section], []));
                _names.TryAdd(RuleName.Of(section.Title), key);
                return;
            }

            foreach (var property in node.EnumerateObject()) AddTexts(property.Value);
        }

        /// <summary>What the army builder offers as units first, then entries only used inside others.</summary>
        private IEnumerable<JsonElement> UnitEntries(JsonElement catalogue)
        {
            var offered = Items(catalogue, "entryLinks").Select(Resolve)
                .Concat(Items(catalogue, "selectionEntries"))
                .Concat(Items(catalogue, "sharedSelectionEntries"));
            var seen = new HashSet<string>();
            return offered.Where(e => Text(e, "type") is "unit" or "model" && seen.Add(Text(e, "id"))).ToList();
        }

        private UnitRules Unit(JsonElement entry)
        {
            var models = Models(entry, [], null);
            return new UnitRules(Text(entry, "name"), models, Options(entry, []),
                Items(Resolve(entry), "categoryLinks").Any(l => Text(l, "name") == "⟨Character⟩"));
        }

        private List<UnitOption> Options(JsonElement entry, HashSet<string> path)
        {
            var options = new List<UnitOption>();
            if (path.Count >= MaxDepth) return options;
            foreach (var node in WithTarget(entry))
            {
                foreach (var group in Items(node, "selectionEntryGroups")) AddGroup(group);
                foreach (var child in Items(node, "selectionEntries")) AddEntry(child);
                foreach (var link in Items(node, "entryLinks"))
                    if (Text(link, "type") == "selectionEntryGroup") AddGroup(link);
                    else AddEntry(link);
            }

            return options;

            void AddGroup(JsonElement group)
            {
                var id = Text(Resolve(group), "id");
                if (!path.Add(id)) return;
                options.AddRange(Options(group, path));
                path.Remove(id);
            }

            void AddEntry(JsonElement child)
            {
                var id = Text(Resolve(child), "id");
                if (!path.Add(id)) return;
                var name = Name(child);
                var models = Models(child, [], Text(Resolve(child), "type") == "mount" ? name : null);
                // what a mount's profile already lists as its rules is not repeated as text
                var listed = models.SelectMany(m => m.AllRules()).Select(r => RuleName.Of(RuleName.Base(r.Name))).ToHashSet();
                var sections = Sections(child).Where(s => !listed.Contains(RuleName.Of(s.Title))).ToList();
                var card = sections.Count + models.Count == 0 ? null : Card(new RuleCard(name, sections, models));
                // a mount's changes sit on its profiles already
                var changes = models.Count == 0 ? Changes(child) : Changes(child).Where(c => c.ToRider).ToList();
                options.Add(new UnitOption(name, card, models, Options(child, path), changes.Count == 0 ? null : changes));
                path.Remove(id);
            }
        }

        /// <param name="mount">The mount the entry belongs to; null for a rider.</param>
        private List<ModelProfile> Models(JsonElement entry, HashSet<string> seen, string? mount)
        {
            var result = new List<ModelProfile>();
            if (!seen.Add(Text(Resolve(entry), "id"))) return result;

            var profiles = WithTarget(entry).SelectMany(n => Items(n, "profiles")
                .Concat(Items(n, "infoLinks").Where(Shown).Select(Resolve))).ToList();
            var stats = profiles.Where(p => StatKinds.Contains(Text(p, "typeName"))).ToList();
            if (stats.Count > 0)
            {
                var changes = Changes(entry);
                result.Add(new ModelProfile(Name(entry), Lines(entry, stats), mount,
                    changes.Count == 0 ? null : changes));
            }

            foreach (var node in WithTarget(entry))
                foreach (var child in Items(node, "selectionEntries").Concat(Items(node, "entryLinks")))
                {
                    var type = Text(Resolve(child), "type");
                    if (type != "model" && !(type == "mount" && Required(child))) continue;
                    // a part of a mount belongs to that mount, e.g. the chassis of a platform
                    result.AddRange(Models(child, seen, mount ?? (type == "mount" ? Name(child) : null)));
                }

            return result;
        }

        /// <summary>The blocks of characteristics, each with the rules, weapons and equipment that belong to it.</summary>
        private List<StatLine> Lines(JsonElement entry, List<JsonElement> stats)
        {
            var ordered = stats.OrderBy(p => Array.IndexOf(StatKinds, Text(p, "typeName"))).ToList();
            var linked = WithTarget(entry).SelectMany(n => Items(n, "infoLinks")).Where(Shown)
                .Select(l => (Name: LinkName(l), Section: Section(Resolve(l), l)))
                .Where(l => l.Section is not null)
                .Select(l => (l.Name, l.Section!.Kind, Card: Card(new RuleCard(l.Section.Title, [l.Section], []))))
                .ToList();

            var refs = ordered.Select(_ => new List<RuleRef>()).ToList();
            var listed = new HashSet<string>();
            for (var i = 0; i < ordered.Count; i++)
                foreach (var name in SplitRules(Characteristic(ordered[i], "Rules")))
                {
                    var key = RuleName.Of(RuleName.Base(name));
                    var card = linked.FirstOrDefault(l => RuleName.Of(RuleName.Base(l.Name)) == key).Card
                               ?? _names.GetValueOrDefault(key);
                    listed.Add(key);
                    refs[i].Add(new RuleRef(name, card));
                }

            // linked but not written in a block: weapons to the attacks, armour to the defence, the rest to the model
            foreach (var (name, kind, card) in linked)
            {
                if (!listed.Add(RuleName.Of(RuleName.Base(name)))) continue;
                var block = kind is "Melee Weapon" or "Ranged Weapon" or "Attack Attribute" ? "Offensive"
                    : kind is "Armour" ? "Defensive"
                    : "Global";
                var at = Math.Max(0, ordered.FindIndex(p => Text(p, "typeName") == block));
                refs[at].Add(new RuleRef(name, card));
            }

            return ordered.Select((p, i) => new StatLine(Text(p, "typeName"),
                    MountSuffix().Replace(Text(p, "name"), ""),
                    Items(p, "characteristics")
                        .Where(c => Text(c, "name") is not ("Rules" or "Tags"))
                        .Select(c => new Stat(Text(c, "name"), Value(Text(c, "$text"))))
                        .Where(s => s.Value.Length > 0)
                        .ToList(),
                    refs[i],
                    string.Join(", ", SplitRules(Characteristic(p, "Tags"))),
                    SplitRules(Characteristic(p, "Rules")).Select(r => RuleName.Of(RuleName.Base(r))).ToList()))
                .ToList();
        }

        /// <summary>A link may rename what it points at, e.g. "Aegis" to "Aegis (5+)".</summary>
        private string LinkName(JsonElement link) => Items(link, "modifiers")
            .Where(m => Text(m, "field") == "name" && Text(m, "type") == "set" && !Conditional(m))
            .Select(m => Text(m, "value"))
            .LastOrDefault() ?? Name(link);

        private static string Characteristic(JsonElement profile, string name) => Items(profile, "characteristics")
            .Where(c => Text(c, "name") == name).Select(c => Text(c, "$text")).FirstOrDefault() ?? "";

        private static bool Conditional(JsonElement modifier) =>
            Items(modifier, "conditions").Any() || Items(modifier, "conditionGroups").Any();

        /// <summary>
        /// What an entry does to characteristics: its own changes and those of the weapons and items linked to it.
        /// </summary>
        private List<StatChange> Changes(JsonElement entry)
        {
            var changes = new List<StatChange>();
            var source = RuleName.Of(Name(entry));
            foreach (var node in WithTarget(entry))
            {
                Add(node, source, false);
                foreach (var profile in Items(node, "profiles"))
                {
                    var weapon = Text(profile, "typeName") == "Melee Weapon";
                    Add(profile, RuleName.Of(Text(profile, "name")), weapon, !weapon && Temporary(profile));
                }
                foreach (var link in Items(node, "infoLinks").Where(Shown))
                {
                    var target = Resolve(link);
                    var name = RuleName.Of(Name(link));
                    var weapon = Text(target, "typeName") == "Melee Weapon";
                    var temporary = !weapon && Temporary(target);
                    Add(link, name, weapon, temporary);
                    Add(target, name, weapon, temporary);
                }
            }

            return changes.Distinct().ToList();

            // a bonus that only lasts a while counts only if the army book marks it, then as conditional
            void Add(JsonElement node, string from, bool weapon, bool temporary = false)
            {
                var modifiers = Items(node, "modifiers")
                    .Concat(Items(node, "modifierGroups").Where(g => !Conditional(g)).SelectMany(g => Items(g, "modifiers")));
                foreach (var modifier in modifiers)
                    if (Change(modifier, from, weapon) is { } change && (!temporary || change.Conditional))
                        changes.Add(change);
            }
        }

        private static bool Temporary(JsonElement profile) =>
            Items(profile, "characteristics").Any(c => ShortLived().IsMatch(Plain(Text(c, "$text"))));

        private StatChange? Change(JsonElement modifier, string source, bool weapon)
        {
            var conditional = Text(modifier, "comment").StartsWith("<conditional>", StringComparison.OrdinalIgnoreCase);
            // "self.profiles.Offensive"; the "entries.recursive" twins repeat it for upgrades of whole units
            const string Own = "self.profiles.";
            var affects = Text(modifier, "affects");
            if (!affects.StartsWith(Own, StringComparison.Ordinal)) return null;
            if (!_characteristics.TryGetValue(Text(modifier, "field"), out var stat) || stat is "Rules" or "Tags") return null;

            var kind = Text(modifier, "type") switch
            {
                "set" => ChangeKind.Set,
                "increment" or "decrement" => ChangeKind.Add,
                "ceil" => ChangeKind.AtMost,
                "floor" => ChangeKind.AtLeast,
                _ => (ChangeKind?)null,
            };
            if (kind is null) return null;
            var value = Text(modifier, "value");
            if (Text(modifier, "type") == "decrement") value = "-" + value;
            // a few army books still set mobility as the old march distance, twice as far as their text says
            if (stat == "Mar" && kind == ChangeKind.Set && int.TryParse(value, out var march) && march > 10)
                value = $"{march / 2}";

            // the only condition we know: "the model has this item at least n times" (runes add up)
            var needs = 1;
            if (Items(modifier, "conditionGroups").Any() || Items(modifier, "repeats").Any()) return null;
            foreach (var condition in Items(modifier, "conditions"))
            {
                if (Text(condition, "type") != "atLeast" || Text(condition, "scope") != "non-upgrade-entry-self"
                    || !byId.TryGetValue(Text(condition, "childId"), out var child)
                    || RuleName.Of(Text(child, "name")) != source
                    || !int.TryParse(Text(condition, "value"), out needs))
                    return null;
                // each step is a change of its own
                value = Text(modifier, "value");
            }

            return new StatChange(source, affects[Own.Length..], stat, kind.Value, value, weapon,
                Text(modifier, "scope") == "parent", needs, conditional);
        }

        private static string Value(string text)
        {
            var value = Plain(text);
            if (value.Contains("undefined", StringComparison.Ordinal)) return "";
            return value == "seeMount" ? "Mount" : value;
        }

        /// <summary>The texts of an option: its own and those linked to it.</summary>
        private List<RuleSection> Sections(JsonElement entry) => WithTarget(entry)
            .SelectMany(n => Items(n, "profiles")
                .Concat(Items(n, "rules"))
                .Select(p => Section(p))
                .Concat(Items(n, "infoLinks").Where(Shown).Select(l => Section(Resolve(l), l))))
            .OfType<RuleSection>()
            .DistinctBy(s => (s.Title, s.Kind))
            .ToList();

        /// <summary>A profile with a text, or a rule with a description; null for everything else.</summary>
        /// <param name="link">The link it is taken through, which may set values of its own.</param>
        private static RuleSection? Section(JsonElement node, JsonElement? link = null)
        {
            var name = Text(node, "name");
            if (Text(node, "description") is { Length: > 0 } description)
                return new RuleSection(name, "Rule", [new RuleField("", RuleMarkup.Parse(description))]);

            var kind = Text(node, "typeName");
            if (kind.Length == 0 || StatKinds.Contains(kind)) return null;
            var set = link is { } through
                ? Items(through, "modifiers")
                    .Where(m => Text(m, "type") == "set" && Text(m, "affects").Length == 0 && !Conditional(m))
                    .GroupBy(m => Text(m, "field"))
                    .ToDictionary(g => g.Key, g => Text(g.Last(), "value"))
                : [];
            var fields = Items(node, "characteristics")
                .Select(c => (Label: Text(c, "name"),
                    Text: set.GetValueOrDefault(Text(c, "typeId")) ?? Text(c, "$text")))
                // some ranged weapons repeat their own values as a table inside their attributes
                .Select(c => kind == "Ranged Weapon" ? c with { Text = Table().Replace(c.Text, "") } : c)
                // "Bound: false" only says that a spell is an ordinary one
                .Where(c => c.Text.Trim() is { Length: > 0 } and not "false")
                .Select(c => new RuleField(c.Label == kind || c.Label == "Description" ? "" : c.Label,
                    RuleMarkup.Parse(c.Text)))
                .ToList();
            return fields.Count == 0 ? null : new RuleSection(name, kind, fields);
        }

        /// <summary>Equal cards are stored once; different ones of the same name get a number.</summary>
        private string Card(RuleCard card)
        {
            var content = JsonSerializer.Serialize(card);
            if (_keys.TryGetValue(content, out var known)) return known;

            var name = RuleName.Of(card.Name);
            var key = name;
            for (var i = 2; _cards.ContainsKey(key); i++) key = $"{name}#{i}";
            _cards[key] = card;
            _keys[content] = key;
            return key;
        }

        /// <summary>Rules named inside a text can be opened from there.</summary>
        private void LinkNamedRules(IReadOnlyList<UnitRules> units)
        {
            var abilities = Abilities(units);
            // the longest first: "Light Lance" is not the "Lance" inside it
            var written = abilities.Count == 0
                ? null
                : new Regex($@"(?<![\w'’])({string.Join('|', abilities.OrderByDescending(a => a.Length).Select(Regex.Escape))})(?![\w'’-])");

            foreach (var (key, card) in _cards.ToList())
                _cards[key] = card with
                {
                    Sections = card.Sections.Select(s => s with
                    {
                        Fields = s.Fields.Select(f => f with
                        {
                            Text = f.Text.SelectMany(run => Link(run, card.Name, written)).ToList(),
                        }).ToList(),
                    }).ToList(),
                };
        }

        /// <summary>
        /// Special rules as they are written: those a model or an option can have, and the attack attributes. Words the
        /// rulebook merely explains ("Dice", "Duration") are not among them.
        /// </summary>
        private List<string> Abilities(IReadOnlyList<UnitRules> units)
        {
            var keys = new HashSet<string>();

            void Take(IEnumerable<ModelProfile> models) =>
                keys.UnionWith(models.SelectMany(m => m.AllRules()).Select(r => r.Card).OfType<string>());

            void Walk(UnitOption option)
            {
                if (option.Card is { } card && _cards[card].Sections.Any(s => s.Kind is "Rule" or "Attack Attribute"))
                    keys.Add(card);
                Take(option.Models);
                foreach (var below in option.Options) Walk(below);
            }

            foreach (var unit in units)
            {
                Take(unit.Models);
                foreach (var option in unit.Options) Walk(option);
            }

            keys.UnionWith(_cards.Where(c => c.Value.Sections.Any(s => s.Kind == "Attack Attribute")).Select(c => c.Key));
            return keys.Select(k => _cards[k].Name).Where(n => _names.ContainsKey(RuleName.Of(n))).Distinct().ToList();
        }

        /// <summary>A bold name as a whole, otherwise the special rules inside the run.</summary>
        private IEnumerable<TextRun> Link(TextRun run, string self, Regex? written)
        {
            if (run.Text == "\n") return [run];
            var own = RuleName.Of(self);
            if (run.Bold)
            {
                var whole = RuleName.Of(RuleName.Base(run.Text.Trim().TrimEnd('.', ',', ':', ';')));
                if (whole == own) return [run];
                if (_names.TryGetValue(whole, out var named)) return [run with { Card = named }];
            }

            var parts = new List<TextRun>();
            var at = 0;
            foreach (Match match in written?.Matches(run.Text) ?? Enumerable.Empty<Match>())
            {
                var name = RuleName.Of(match.Value);
                if (name == own || !_names.TryGetValue(name, out var card)) continue;
                if (match.Index > at) parts.Add(run with { Text = run.Text[at..match.Index] });
                parts.Add(run with { Text = match.Value, Card = card });
                at = match.Index + match.Length;
            }

            if (parts.Count == 0) return [run];
            if (at < run.Text.Length) parts.Add(run with { Text = run.Text[at..] });
            return parts;
        }

        private JsonElement Resolve(JsonElement node) =>
            Text(node, "targetId") is { Length: > 0 } id && byId.TryGetValue(id, out var target) ? target : node;

        /// <summary>A link may add to what it points at, so both count.</summary>
        private IEnumerable<JsonElement> WithTarget(JsonElement node)
        {
            yield return node;
            if (Text(node, "targetId").Length > 0 && Resolve(node) is var target && Text(target, "id") != Text(node, "id"))
                yield return target;
        }

        private string Name(JsonElement node) =>
            Text(node, "name") is { Length: > 0 } name ? name : Text(Resolve(node), "name");

        /// <summary>At least one has to be taken.</summary>
        private bool Required(JsonElement entry) => WithTarget(entry)
            .SelectMany(n => Items(n, "constraints"))
            .Any(c => Text(c, "type") == "min" && c.TryGetProperty("value", out var v) && v.GetDouble() > 0);
    }

    /// <summary>Hidden links only show up under conditions we do not evaluate.</summary>
    private static bool Shown(JsonElement link) =>
        !(link.TryGetProperty("hidden", out var hidden) && hidden.ValueKind == JsonValueKind.True);

    private static JsonElement Root(JsonDocument document) =>
        document.RootElement.TryGetProperty("catalogue", out var catalogue) ? catalogue
            : document.RootElement.GetProperty("gameSystem");

    /// <summary>Everything others can point at, by id.</summary>
    private static void Index(JsonElement node, Dictionary<string, JsonElement> byId)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray()) Index(item, byId);
        }
        else if (node.ValueKind == JsonValueKind.Object)
        {
            if (Text(node, "id") is { Length: > 0 } id && !node.TryGetProperty("targetId", out _)) byId.TryAdd(id, node);
            foreach (var property in node.EnumerateObject()) Index(property.Value, byId);
        }
    }

    private static IEnumerable<JsonElement> Items(JsonElement node, string name) =>
        node.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];

    private static string Text(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.Number => value.GetRawText(),
                _ => "",
            }
            : "";

    private static string Plain(string markup) => string.Concat(RuleMarkup.Parse(markup).Select(r => r.Text))
        .Replace('\n', ' ').Trim();

    /// <summary>"Fearless, Devastating Charge (1 St, 1 AP)" → two rules.</summary>
    private static IEnumerable<string> SplitRules(string text)
    {
        var plain = Plain(text.Replace("<br>", ","));
        var depth = 0;
        var start = 0;
        for (var i = 0; i <= plain.Length; i++)
        {
            if (i < plain.Length && plain[i] == '(') depth++;
            if (i < plain.Length && plain[i] == ')') depth--;
            if (i < plain.Length && (plain[i] != ',' || depth > 0)) continue;
            if (plain[start..i].Trim() is { Length: > 0 } rule) yield return rule;
            start = i + 1;
        }
    }

    [GeneratedRegex(@"<table.*?</table>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Table();

    /// <summary>Items whose bonus lasts only a while; the army books do not mark all of them.</summary>
    [GeneratedRegex(@"one use only|\b(can|may) be activated|can choose to|while another friendly", RegexOptions.IgnoreCase)]
    private static partial Regex ShortLived();

    /// <summary>The attacks of a mount are often named "Horse (mount)".</summary>
    [GeneratedRegex(@"\s*\(mount\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex MountSuffix();

}
