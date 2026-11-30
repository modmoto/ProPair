using System.Text.RegularExpressions;

namespace ProPair.Domain.Rules;

/// <summary>An army list with everything that can be opened in it.</summary>
/// <param name="Lines">Only lines with something to tap.</param>
/// <param name="Cards">Every card a term names, and every card reachable from those.</param>
public sealed record AnnotatedList(IReadOnlyList<AnnotatedLine> Lines, IReadOnlyDictionary<string, ListCard> Cards)
{
    public static readonly AnnotatedList Empty = new([], new Dictionary<string, ListCard>());
}

public sealed record AnnotatedLine(int Index, IReadOnlyList<ListTerm> Terms);

/// <summary>A part of a line that opens a card.</summary>
public sealed record ListTerm(int Start, int Length, string Card);

/// <param name="Upgrades">Only on a unit: what the line gives it, as written.</param>
public sealed record ListCard(string Name, IReadOnlyList<RuleSection> Sections, IReadOnlyList<ModelProfile> Models,
    IReadOnlyList<RuleRef> Upgrades);

/// <summary>
/// Finds units and upgrades of a list in the rules of its army. Lines read "480 - 10 Unit, Option, Option (Sub, Sub)".
/// What is not found stays plain text. In a list written in another language the names are translated first.
/// </summary>
public static partial class ListRules
{
    /// <summary>Words that join two names, or add something to one: "General and The Dead Arise".</summary>
    private static readonly string[] Joints = [" and ", " with ", " - ", " et ", " avec "];

    /// <summary>A unit name may contain commas: this many parts are tried together.</summary>
    private const int MaxNameParts = 3;

    /// <summary>With this many different names only the translation knows, a list is written in that language.</summary>
    private const int ForeignNamesToBeSure = 2;

    public static AnnotatedList Annotate(ArmyRules rules, string listText, ForeignNames? foreign = null)
    {
        var units = new Dictionary<string, UnitRules>();
        foreach (var unit in rules.Units) units.TryAdd(RuleName.Of(unit.Name), unit);
        // army books name units in singular or plural, lists too
        foreach (var unit in rules.Units)
            foreach (var form in RuleName.Forms(unit.Name))
                units.TryAdd(form, unit);

        var entries = Entries(listText).ToList();
        // only a list that is written in it: a foreign name can mean something else in English (French "Lance": Spear)
        var translation = foreign is not null && IsWrittenIn(foreign, rules, entries) ? foreign : ForeignNames.None;

        var lines = new List<AnnotatedLine>();
        var used = new Dictionary<string, ListCard>();
        foreach (var (line, index, parts) in entries)
        {
            var terms = new Line(rules, translation).Read(line, index, parts, units, used);
            if (terms.Count > 0) lines.Add(new AnnotatedLine(index, terms));
        }

        return new AnnotatedList(lines, Reachable(rules, used));
    }

    /// <summary>The lines that name a unit, split into their parts.</summary>
    private static IEnumerable<(string Line, int Index, List<Segment> Parts)> Entries(string listText)
    {
        foreach (var (line, index) in listText.Split('\n').Select((l, i) => (l.TrimEnd('\r'), i)))
        {
            if (Entry().Match(line) is not { Success: true } entry) continue;
            var parts = Split(line, entry.Length, line.Length);
            if (parts.Count > 0) yield return (line, index, parts);
        }
    }

    private static bool IsWrittenIn(ForeignNames foreign, ArmyRules rules,
        IReadOnlyList<(string Line, int Index, List<Segment> Parts)> entries)
    {
        if (foreign.English.Count == 0) return false;
        var english = EnglishNames(rules);
        return entries
            .SelectMany(e => Flatten(e.Parts).Where(s => s.NameEnd > s.NameStart).Select(s => s.Name(e.Line)))
            .Select(ForeignNames.Key)
            .Distinct()
            .Where(name => !RuleName.Forms(name).Any(english.Contains) && foreign.Find(name).Count > 0)
            .Take(ForeignNamesToBeSure)
            .Count() == ForeignNamesToBeSure;
    }

    private static HashSet<string> EnglishNames(ArmyRules rules)
    {
        var names = new HashSet<string>(rules.Names.Keys);

        void Add(IEnumerable<UnitOption> options)
        {
            foreach (var option in options)
            {
                names.Add(RuleName.Of(option.Name));
                Add(option.Options);
            }
        }

        foreach (var unit in rules.Units)
        {
            names.UnionWith(RuleName.Forms(unit.Name));
            Add(unit.Options);
        }

        return names;
    }

    private static IEnumerable<Segment> Flatten(IEnumerable<Segment> segments) =>
        segments.SelectMany(s => Flatten(s.Children).Prepend(s));

    /// <summary>One line while it is read.</summary>
    private sealed class Line(ArmyRules rules, ForeignNames translation)
    {
        private readonly List<ListTerm> _terms = [];
        private readonly List<RuleRef> _upgrades = [];
        private readonly List<ModelProfile> _mounts = [];
        private UnitRules? _unit;

        public List<ListTerm> Read(string line, int index, List<Segment> parts, Dictionary<string, UnitRules> units,
            Dictionary<string, ListCard> used)
        {
            var nameParts = 1;
            for (var n = Math.Min(MaxNameParts, parts.Count); n > 0 && _unit is null; n--)
            {
                var name = n == 1 ? parts[0].Name(line) : line[parts[0].Start..parts[n - 1].End];
                _unit = Forms(name).Select(units.GetValueOrDefault).FirstOrDefault(u => u is not null);
                if (_unit is not null) nameParts = n;
            }

            var first = parts[0];
            var unitName = nameParts == 1 ? (first.NameStart, first.NameEnd) : (first.NameStart, parts[nameParts - 1].End);
            // "Unit (Option, Option)": what is in brackets behind the unit belongs to it
            if (nameParts == 1) Options(line, first.Children, null);
            Options(line, parts.Skip(nameParts), null);

            if (_unit is null) return _terms.OrderBy(t => t.Start).ToList();

            var key = $"@{index}";
            var models = _unit.Models.Concat(_mounts).DistinctBy(m => m.Name).ToList();
            used[key] = new ListCard(_unit.Name, [], models, _upgrades);
            _terms.Add(new ListTerm(unitName.Item1, unitName.Item2 - unitName.Item1, key));
            return _terms.OrderBy(t => t.Start).ToList();
        }

        private void Options(string line, IEnumerable<Segment> segments, UnitOption? parent)
        {
            foreach (var segment in segments)
            {
                if (segment.NameEnd <= segment.NameStart) continue;
                var option = Term(line, segment.NameStart, segment.NameEnd, parent, segment.Start);
                Options(line, segment.Children, option ?? parent);
            }
        }

        /// <param name="written">Where the upgrade starts as written, with its count ("2x Rune of Might").</param>
        private UnitOption? Term(string line, int start, int end, UnitOption? parent, int written)
        {
            var name = line[start..end];
            var found = Find(name, parent);
            if (found is null)
                foreach (var joint in Joints)
                {
                    var at = name.IndexOf(joint, StringComparison.OrdinalIgnoreCase);
                    if (at <= 0) continue;
                    var left = (Start: start, End: start + at);
                    var right = (Start: start + at + joint.Length, End: end);
                    if (Find(line[left.Start..left.End], parent) is null && Find(line[right.Start..right.End], parent) is null)
                        continue;
                    var first = Term(line, left.Start, left.End, parent, written);
                    var second = Term(line, right.Start, right.End, parent, right.Start);
                    return first ?? second;
                }

            var card = found?.Card;
            _upgrades.Add(new RuleRef(line[written..end], card));
            if (card is not null) _terms.Add(new ListTerm(start, end - start, card));
            if (found?.Option is not { } option) return null;
            _mounts.AddRange(option.Models);
            return option;
        }

        /// <summary>Closest first: below the parent option, in the unit, in its special rules, in the army.</summary>
        private Found? Find(string name, UnitOption? parent)
        {
            var forms = Forms(name);
            var option = Search(parent?.Options, forms) ?? Search(_unit?.Options, forms);
            if (option is not null) return new Found(option, option.Card ?? InArmy(forms));

            var own = _unit?.Models.Concat(_mounts).SelectMany(m => m.Rules)
                .FirstOrDefault(r => r.Card is not null && forms.Contains(RuleName.Of(RuleName.Base(r.Name))));
            var card = own?.Card ?? InArmy(forms);
            return card is null ? null : new Found(null, card);
        }

        /// <summary>
        /// What a name of the list can be called in the army book. A translated name means only its translation, so a
        /// foreign word that also exists in English never opens the wrong rule.
        /// </summary>
        private List<string> Forms(string name) => translation.Find(name) is { Count: > 0 } english
            ? english.SelectMany(RuleName.Forms).Distinct().ToList()
            : RuleName.Forms(name).ToList();

        private string? InArmy(List<string> forms) =>
            forms.Select(rules.Names.GetValueOrDefault).FirstOrDefault(k => k is not null);

        /// <summary>Level by level, so the nearest option of that name wins.</summary>
        private static UnitOption? Search(IReadOnlyList<UnitOption>? options, List<string> forms)
        {
            var level = options ?? [];
            while (level.Count > 0)
            {
                foreach (var form in forms)
                    if (level.FirstOrDefault(o => RuleName.Of(o.Name) == form) is { } hit)
                        return hit;
                level = level.SelectMany(o => o.Options).ToList();
            }

            return null;
        }

        private sealed record Found(UnitOption? Option, string? Card);
    }

    /// <summary>The cards the lines use plus all cards those name, so everything opens without another request.</summary>
    private static Dictionary<string, ListCard> Reachable(ArmyRules rules, Dictionary<string, ListCard> units)
    {
        var cards = new Dictionary<string, ListCard>(units);
        var open = new Queue<string>(units.Values.SelectMany(Named));

        void Add(string key)
        {
            if (cards.ContainsKey(key) || !rules.Cards.TryGetValue(key, out var card)) return;
            var listCard = new ListCard(card.Name, card.Sections, card.Models, []);
            cards[key] = listCard;
            foreach (var next in Named(listCard)) open.Enqueue(next);
        }

        while (open.TryDequeue(out var key)) Add(key);
        return cards;
    }

    private static IEnumerable<string> Named(ListCard card) =>
        card.Models.SelectMany(m => m.Rules).Concat(card.Upgrades).Select(r => r.Card)
            .Concat(card.Sections.SelectMany(s => s.Fields).SelectMany(f => f.Text).Select(t => t.Card))
            .OfType<string>();

    /// <summary>One comma-separated part of a line: "2x Name (Sub, Sub)".</summary>
    private sealed record Segment(int Start, int End, int NameStart, int NameEnd, List<Segment> Children)
    {
        public string Name(string line) => line[NameStart..NameEnd];
    }

    /// <summary>Splits at commas outside brackets.</summary>
    private static List<Segment> Split(string line, int from, int to)
    {
        var parts = new List<Segment>();
        var depth = 0;
        var start = from;
        for (var i = from; i <= to; i++)
        {
            if (i < to && line[i] == '(') depth++;
            if (i < to && line[i] == ')') depth--;
            if (i < to && (line[i] != ',' || depth > 0)) continue;
            if (Read(line, start, i) is { } part) parts.Add(part);
            start = i + 1;
        }

        return parts;
    }

    private static Segment? Read(string line, int start, int end)
    {
        (start, end) = Trim(line, start, end);
        if (start >= end) return null;
        var nameStart = start + Count().Match(line[start..end]).Length;
        var open = line.IndexOf('(', nameStart, end - nameStart);
        if (open < 0) return new Segment(start, end, nameStart, end, []);
        var close = line.LastIndexOf(')', end - 1, end - open);
        var children = Split(line, open + 1, close < 0 ? end : close);
        return new Segment(start, end, nameStart, Trim(line, nameStart, open).End, children);
    }

    private static (int Start, int End) Trim(string line, int start, int end)
    {
        while (start < end && char.IsWhiteSpace(line[start])) start++;
        while (end > start && char.IsWhiteSpace(line[end - 1])) end--;
        return (start, end);
    }

    /// <summary>The start of a unit line: its points, and the number of models if there is one.</summary>
    [GeneratedRegex(@"^\s*\d{2,4}(\s*[-–—]\s*|\s+)(\d{1,3}x?\s+)?")]
    private static partial Regex Entry();

    [GeneratedRegex(@"^\d{1,3}x?\s+")]
    private static partial Regex Count();
}
