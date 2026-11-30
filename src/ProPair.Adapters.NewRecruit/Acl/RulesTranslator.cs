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
/// <item>Changes of characteristics ("modifiers" with "affects") are kept per upgrade and per model. Left out:
///   those with conditions on the rest of the army, changes of rule names, and bonuses that do not always apply –
///   marked "&lt;conditional&gt;" by the army books (charge, duel …), or items used once or activated. The shield is
///   marked too (not with a two-handed weapon in close combat) but counts, as it applies nearly always.</item>
/// </list>
/// </summary>
public static partial class RulesTranslator
{
    /// <summary>Raise it when the translation changes: stored rules are then built again.</summary>
    public const int Version = 2;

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
            LinkNamedRules();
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
            return new UnitRules(Text(entry, "name"), models, Options(entry, []));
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
                .Select(l => (Name: LinkName(l), Section: Section(Resolve(l))))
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
                    string.Join(", ", SplitRules(Characteristic(p, "Tags")))))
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
                    if (weapon || !Temporary(profile)) Add(profile, RuleName.Of(Text(profile, "name")), weapon);
                }
                foreach (var link in Items(node, "infoLinks").Where(Shown))
                {
                    var target = Resolve(link);
                    var name = RuleName.Of(Name(link));
                    var weapon = Text(target, "typeName") == "Melee Weapon";
                    if (!weapon && Temporary(target)) continue;
                    Add(link, name, weapon);
                    Add(target, name, weapon);
                }
            }

            return changes.Distinct().ToList();

            void Add(JsonElement node, string from, bool weapon)
            {
                var modifiers = Items(node, "modifiers")
                    .Concat(Items(node, "modifierGroups").Where(g => !Conditional(g)).SelectMany(g => Items(g, "modifiers")));
                foreach (var modifier in modifiers)
                    if (Change(modifier, from, weapon) is { } change)
                        changes.Add(change);
            }
        }

        private static bool Temporary(JsonElement profile) =>
            Items(profile, "characteristics").Any(c => ShortLived().IsMatch(Plain(Text(c, "$text"))));

        private StatChange? Change(JsonElement modifier, string source, bool weapon)
        {
            if (source != "shield"
                && Text(modifier, "comment").StartsWith("<conditional>", StringComparison.OrdinalIgnoreCase))
                return null;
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
                Text(modifier, "scope") == "parent", needs);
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
                .Concat(Items(n, "infoLinks").Where(Shown).Select(Resolve)))
            .Select(Section)
            .OfType<RuleSection>()
            .DistinctBy(s => (s.Title, s.Kind))
            .ToList();

        /// <summary>A profile with a text, or a rule with a description; null for everything else.</summary>
        private static RuleSection? Section(JsonElement node)
        {
            var name = Text(node, "name");
            if (Text(node, "description") is { Length: > 0 } description)
                return new RuleSection(name, "Rule", [new RuleField("", RuleMarkup.Parse(description))]);

            var kind = Text(node, "typeName");
            if (kind.Length == 0 || StatKinds.Contains(kind)) return null;
            var fields = Items(node, "characteristics")
                // "Bound: false" only says that a spell is an ordinary one
                .Where(c => Text(c, "$text").Trim() is { Length: > 0 } and not "false")
                .Select(c => new RuleField(Text(c, "name") is var label && (label == kind || label == "Description") ? "" : label,
                    RuleMarkup.Parse(Text(c, "$text"))))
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

        /// <summary>Rules named in bold inside a text can be opened from there.</summary>
        private void LinkNamedRules()
        {
            foreach (var (key, card) in _cards.ToList())
                _cards[key] = card with
                {
                    Sections = card.Sections.Select(s => s with
                    {
                        Fields = s.Fields.Select(f => f with
                        {
                            Text = f.Text.Select(run => Named(run, card.Name) is { } named
                                ? run with { Card = named }
                                : run).ToList(),
                        }).ToList(),
                    }).ToList(),
                };
        }

        private string? Named(TextRun run, string self)
        {
            if (!run.Bold) return null;
            var name = RuleName.Of(RuleName.Base(run.Text.Trim().TrimEnd('.', ',', ':', ';')));
            return name == RuleName.Of(self) ? null : _names.GetValueOrDefault(name);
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
    private static IEnumerable<string> SplitRules(string text) =>
        Comma().Split(Plain(text.Replace("<br>", ","))).Select(r => r.Trim()).Where(r => r.Length > 0);

    /// <summary>Items whose bonus lasts only a while; the army books do not mark all of them.</summary>
    [GeneratedRegex(@"one use only|\b(can|may) be activated|can choose to|while another friendly", RegexOptions.IgnoreCase)]
    private static partial Regex ShortLived();

    /// <summary>The attacks of a mount are often named "Horse (mount)".</summary>
    [GeneratedRegex(@"\s*\(mount\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex MountSuffix();

    /// <summary>A comma outside brackets.</summary>
    [GeneratedRegex(@",(?![^()]*\))")]
    private static partial Regex Comma();
}
