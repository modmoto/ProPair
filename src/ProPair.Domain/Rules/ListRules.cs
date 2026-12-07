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

/// <param name="Profile">Of a unit or mount: its characteristics, rules and upgrades.</param>
/// <param name="Unit">Only for the unit of a list line: what the melee comparison needs besides the profile.</param>
public sealed record ListCard(string Name, IReadOnlyList<RuleSection> Sections, IReadOnlyList<ProfileSection> Profile,
    UnitFacts? Unit = null);

/// <param name="Character">An attachable model: it joins another unit.</param>
/// <param name="Models">Number of models as the list line writes it (1 if it names none).</param>
/// <param name="Base">Base of the rank-and-file model, as printed ("25×25", front width × side length), or empty.</param>
public sealed record UnitFacts(bool Character, int Models, string Base);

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

    private static readonly string[] Grants = ["first strike", "devastating charge"];

    private static readonly string[] Valued =
        ["first strike", "devastating charge", "impact hits", "stomp attack", "grind attack", "multiple wounds"];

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
        private readonly List<Taken> _taken = [];
        private readonly List<Mounted> _mounts = [];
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
            if (nameParts == 1) Options(line, first.Children, null, null);
            Options(line, parts.Skip(nameParts), null, null);

            if (_unit is null) return _terms.OrderBy(t => t.Start).ToList();

            var key = $"@{index}";
            var riders = _unit.Models.Where(m => m.Mount is null).ToList();
            // mounts the unit always has, then the chosen ones
            var mounts = _unit.Models.Where(m => m.Mount is not null).GroupBy(m => m.Mount!)
                .Select(g => new Mounted(new MountRef(g.Key, InArmy([RuleName.Of(g.Key)]), false), g.ToList()))
                .Concat(_mounts)
                .DistinctBy(m => m.Ref.Name)
                .ToList();
            var written = Entry().Match(line).Groups["count"].Value.Trim().TrimEnd('x');
            var count = int.TryParse(written, out var models) ? models : 1;
            // the base of a mounted model is the mount's
            var bases = mounts.SelectMany(m => m.Models).Concat(riders).SelectMany(m => m.Lines).Where(l => l.Kind == "Size")
                .Select(l => l.Stats.FirstOrDefault(s => s.Label == "Base")?.Value).FirstOrDefault(v => !string.IsNullOrEmpty(v));
            used[key] = new ListCard(_unit.Name, [], UnitProfile.Build(riders, mounts, _taken),
                new UnitFacts(_unit.Character, count, bases ?? ""));
            _terms.Add(new ListTerm(unitName.Item1, unitName.Item2 - unitName.Item1, key));
            return _terms.OrderBy(t => t.Start).ToList();
        }

        /// <param name="mount">The mount these options are taken for, if one.</param>
        private void Options(string line, IEnumerable<Segment> segments, UnitOption? parent, string? mount)
        {
            foreach (var segment in segments)
            {
                if (segment.NameEnd <= segment.NameStart) continue;
                var granting = segment.Children.Count > 0 && Grants.Contains(RuleName.Of(segment.Name(line)));
                var option = Term(line, segment, segment.NameStart, segment.NameEnd, parent, mount, segment.Start);
                var below = option is { Models.Count: > 0 } ? option.Name : mount;
                var taken = _taken.Count;
                Options(line, segment.Children, option ?? parent, below);
                if (!granting || taken == 0) continue;
                // what stands in its bracket only counts with the rule: not something the unit has on its own
                _taken.RemoveRange(taken, _taken.Count - taken);
                var written = _taken[taken - 1];
                _taken[taken - 1] = written with
                {
                    Written = written.Written with { Name = line[segment.Start..segment.End] },
                };
            }
        }

        /// <param name="written">Where the upgrade starts as written, with its count ("2x Rune of Might").</param>
        private UnitOption? Term(string line, Segment segment, int start, int end, UnitOption? parent, string? mount,
            int written)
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
                    var first = Term(line, segment, left.Start, left.End, parent, mount, written);
                    var second = Term(line, segment, right.Start, right.End, parent, mount, right.Start);
                    return first ?? second;
                }

            var card = found?.Card;
            if (card is not null) _terms.Add(new ListTerm(start, end - start, card));
            // an option below a mount in the army book belongs to it, however the list writes it
            var owner = found?.Option is { } o ? _mounts.FirstOrDefault(m => Holds(m.Ref.Name, o))?.Ref.Name ?? mount : mount;
            var count = Count().Match(line[segment.Start..end]) is { Success: true } c
                ? int.Parse(c.Value.TrimEnd().TrimEnd('x'))
                : 1;
            var kind = card is not null && rules.Cards.TryGetValue(card, out var text)
                ? text.Sections.FirstOrDefault()?.Kind
                : null;
            // "First Strike" for the option "First Strike (Fury)": the value is the army book's
            var taken = found?.Option is { } named && !name.Contains('(') && named.Name.TrimEnd().EndsWith(')')
                && RuleName.Of(RuleName.Base(named.Name)) == RuleName.Of(name) && Valued.Contains(RuleName.Of(name))
                    ? line[written..start] + named.Name
                    : line[written..end];
            _taken.Add(new Taken(new RuleRef(taken, card), found?.Option, kind, owner, count));
            if (found?.Option is not { } option) return null;
            if (option.Models.Count > 0) _mounts.Add(new Mounted(new MountRef(option.Name, card, true), option.Models));
            return option;
        }

        private bool Holds(string mount, UnitOption option) => Search(_unit?.Options, [RuleName.Of(mount)]) is { } owner
            && Descendants(owner).Any(d => ReferenceEquals(d, option));

        private static IEnumerable<UnitOption> Descendants(UnitOption option) =>
            option.Options.SelectMany(o => Descendants(o).Prepend(o));

        /// <summary>Closest first: below the parent option, in the unit, in its special rules, in the army.</summary>
        private Found? Find(string name, UnitOption? parent)
        {
            var forms = Forms(name);
            var option = Search(parent?.Options, forms) ?? Search(_unit?.Options, forms)
                // some options carry their restriction in the name: "Great Weapon and Exclusive (Infernal Warrior)"
                ?? Search(parent?.Options, forms, withoutBracket: true) ?? Search(_unit?.Options, forms, withoutBracket: true);
            if (option is not null) return new Found(option, option.Card ?? InArmy(forms));

            var own = _unit?.Models.Concat(_mounts.SelectMany(m => m.Models)).SelectMany(m => m.AllRules())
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
        private static UnitOption? Search(IReadOnlyList<UnitOption>? options, List<string> forms, bool withoutBracket = false)
        {
            var level = options ?? [];
            while (level.Count > 0)
            {
                foreach (var form in forms)
                    if (level.FirstOrDefault(o => RuleName.Of(withoutBracket ? RuleName.Base(o.Name) : o.Name) == form) is { } hit)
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
            var profile = card.Models.Count == 0
                ? []
                : UnitProfile.Build([], [new Mounted(new MountRef(card.Name, null, false), card.Models)], []);
            var listCard = new ListCard(card.Name, card.Sections, profile);
            cards[key] = listCard;
            foreach (var next in Named(listCard)) open.Enqueue(next);
        }

        while (open.TryDequeue(out var key)) Add(key);
        return cards;
    }

    private static IEnumerable<string> Named(ListCard card) =>
        card.Profile.SelectMany(s => s.Rules.Concat(s.Rows.SelectMany(r => r.Rules))).Select(r => r.Card)
            .Concat(card.Profile.SelectMany(s => s.Rows).Select(r => r.Mount?.Card))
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
    [GeneratedRegex(@"^\s*\d{2,4}(\s*[-–—]\s*|\s+)(?<count>\d{1,3}x?\s+)?")]
    private static partial Regex Entry();

    [GeneratedRegex(@"^\d{1,3}x?\s+")]
    private static partial Regex Count();
}
