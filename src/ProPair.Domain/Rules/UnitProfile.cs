using System.Globalization;

namespace ProPair.Domain.Rules;

/// <summary>One block of a profile, as army builders show it: Global, Defensive or Offensive.</summary>
/// <param name="Rules">Rules of the whole block; offensive ones sit at their row.</param>
public sealed record ProfileSection(string Kind, IReadOnlyList<ProfileRow> Rows, IReadOnlyList<RuleRef> Rules);

/// <param name="Mount">Set when this row comes from a mount.</param>
public sealed record ProfileRow(string Name, MountRef? Mount, IReadOnlyList<ProfileCell> Cells,
    IReadOnlyList<RuleRef> Rules, string Tags);

/// <param name="Upgrade">The mount was chosen; otherwise the unit always has it.</param>
public sealed record MountRef(string Name, string? Card, bool Upgrade);

/// <param name="Value">As printed for the model.</param>
/// <param name="Now">With its equipment, upgrades and mount – only where that differs.</param>
public sealed record ProfileCell(string Label, string Value, string? Now = null);

/// <summary>A mount and what was taken for it.</summary>
public sealed record Mounted(MountRef Ref, IReadOnlyList<ModelProfile> Models);

/// <summary>Something a line of an army list gives a unit.</summary>
/// <param name="Rider">False: it was taken for the mount named here.</param>
public sealed record Taken(RuleRef Written, UnitOption? Option, string? CardKind, string? Mount, int Count);

/// <summary>
/// Puts a unit together: the printed profiles of its models, changed by equipment and upgrades, and combined with
/// the mount the way the game does it – the mount's global and defensive values replace the rider's, except where it
/// says "C" (as the rider). Conditions of the army books that depend on the rest of the army are not evaluated.
/// </summary>
/// <remarks>Characteristics of attack and defence end at 10.</remarks>
public static class UnitProfile
{
    private static readonly string[] Global = ["Adv", "Mar", "Dis", "Rsr"];
    private static readonly string[] Defensive = ["HP", "Def", "Res", "Arm", "Aeg"];

    private static readonly string[] Capped = ["Off", "Str", "AP", "Agi", "Def", "Res", "Dis"];
    private const int Highest = 10;

    /// <summary>The height belongs to the size block of the army books, builders show it with the global values.</summary>
    private const string Height = "Height";

    /// <summary>The army books still use old column names; builders show those of the current rules.</summary>
    private static string Label(string stat) => stat switch
    {
        "Adv" => "Cha", // charge speed
        "Mar" => "Mob", // mobility
        Height => "Hgt",
        _ => stat,
    };

    /// <summary>Charge speed and mobility are distances in inches.</summary>
    private static string Shown(string stat, string value) =>
        stat is "Adv" or "Mar" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? value + "\""
            : value;

    public static IReadOnlyList<ProfileSection> Build(IReadOnlyList<ModelProfile> riders,
        IReadOnlyList<Mounted> mounts, IReadOnlyList<Taken> taken)
    {
        var parts = riders.Select(m => new Part(m, null))
            .Concat(mounts.SelectMany(mount => mount.Models.Select(m => new Part(m, mount.Ref))))
            .ToList();
        foreach (var part in parts) part.Changes = ChangesOf(part, parts, taken);

        var upgrades = Upgrades(parts, taken);
        return new[]
            {
                Combined("Global", [.. Global, Height], parts, upgrades),
                Combined("Defensive", Defensive, parts, upgrades),
                Offensive(parts, upgrades),
            }
            .Where(s => s.Rows.Count > 0 || s.Rules.Count > 0)
            .ToList();
    }

    private sealed class Part(ModelProfile model, MountRef? mount)
    {
        public ModelProfile Model => model;
        public MountRef? Mount => mount;
        public IReadOnlyList<StatChange> Changes { get; set; } = [];

        public StatLine? Line(string kind) => model.Lines.FirstOrDefault(l => l.Kind == kind);

        /// <summary>The printed value; the height comes from the size.</summary>
        public string Printed(string kind, string stat) =>
            Line(stat == Height ? "Size" : kind)?.Stats.FirstOrDefault(s => s.Label == stat)?.Value ?? "";

        public string Now(string kind, string stat, string printed) =>
            Apply(printed, Changes.Where(c => c.Stat == stat && c.Line == (stat == Height ? "Size" : kind)));
    }

    /// <summary>What changes this part: its own equipment, what was taken for it, and mounts that change their rider.</summary>
    private static List<StatChange> ChangesOf(Part part, List<Part> parts, IReadOnlyList<Taken> taken)
    {
        // upgrades of the rider apply to the rider, those taken for a mount to that mount
        var own = taken.Where(t => t.Mount == part.Mount?.Name)
            .SelectMany(t => (t.Option?.Changes ?? []).Where(c => !c.ToRider && t.Count >= c.Needs))
            .ToList();
        var always = (part.Model.Changes ?? []).Where(c => !c.ToRider && c.Needs <= 1).ToList();

        // a chosen weapon replaces what the model carries anyway; with several to choose from none is assumed
        var chosen = own.Where(c => c.Weapon).Select(c => c.Source).Distinct().ToList();
        var carried = always.Where(c => c.Weapon).Select(c => c.Source).Distinct().ToList();
        var weapon = chosen.Count == 1 ? chosen[0] : chosen.Count == 0 && carried.Count == 1 ? carried[0] : null;

        var changes = always.Concat(own).Where(c => !c.Weapon || c.Source == weapon).ToList();
        if (part.Mount is null)
        {
            changes.AddRange(parts.Where(p => p.Mount is not null)
                .SelectMany(p => p.Model.Changes ?? []).Where(c => c.ToRider));
            changes.AddRange(taken.SelectMany(t => t.Option?.Changes ?? []).Where(c => c.ToRider));
        }

        return changes.Distinct().ToList();
    }

    private static string Apply(string value, IEnumerable<StatChange> changes)
    {
        // "always" values (at most and at least the same) win over additions
        foreach (var change in changes.OrderBy(c => c.Kind))
        {
            if (change.Kind == ChangeKind.Set)
            {
                value = change.Value;
                continue;
            }

            // dice, "-" or "C" cannot be calculated with
            if (Number(value, out var number, out var suffix) && Number(change.Value, out var by, out _))
                value = (change.Kind switch
                {
                    ChangeKind.Add when Capped.Contains(change.Stat) => Math.Min(number + by, Math.Max(number, Highest)),
                    ChangeKind.Add => number + by,
                    ChangeKind.AtMost => Math.Min(number, by),
                    _ => Math.Max(number, by),
                }).ToString(CultureInfo.InvariantCulture) + suffix;
        }

        return value;
    }

    /// <summary>"4", also with a unit behind it such as 5".</summary>
    private static bool Number(string text, out int number, out string suffix)
    {
        suffix = text.EndsWith('"') ? "\"" : "";
        return int.TryParse(text.AsSpan(0, text.Length - suffix.Length), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out number);
    }

    /// <summary>One row per rider model (usually one), with the mount worked into its values.</summary>
    private static ProfileSection Combined(string kind, IReadOnlyList<string> stats, List<Part> parts,
        List<Upgrade> upgrades)
    {
        bool Has(Part p) => p.Line(kind) is not null;
        var riders = parts.Where(p => p.Mount is null && Has(p)).ToList();
        var mounts = parts.Where(p => p.Mount is not null).ToList();
        // a chariot's crew has no values of its own: the row is the mount's
        var bases = riders.Count > 0 ? riders : mounts.Where(Has).Take(1).ToList();

        var rows = bases.Select(row => new ProfileRow(bases.Count > 1 ? row.Model.Name : "",
                riders.Count > 0 ? null : row.Mount,
                stats.Select(stat => Cell(kind, stat, row, mounts)).Where(c => c.Value.Length > 0 || c.Now is not null)
                    .ToList(),
                [], ""))
            .Where(r => r.Cells.Count > 0)
            .ToList();

        var rules = parts.SelectMany(p => (p.Line(kind)?.Rules ?? [])
                .Select(r => r with { Upgrade = p.Mount?.Upgrade == true }))
            .Concat(upgrades.Where(u => u.Section == kind).Select(u => u.Ref));
        return new ProfileSection(kind, rows, Unique(rules));
    }

    private static ProfileCell Cell(string kind, string stat, Part row, List<Part> mounts)
    {
        var printed = row.Printed(kind, stat);
        var now = row.Now(kind, stat, printed);
        MountRef? from = null;
        if (row.Mount is null)
            foreach (var mount in mounts)
            {
                var value = mount.Now(kind, stat, mount.Printed(kind, stat));
                if (value.Length == 0 || value is "C" or "Mount") continue;
                (now, from) = (value, mount.Mount);
            }

        var label = Label(stat);
        // "Mount" or nothing: the model has no value of its own
        if (printed is "" or "Mount")
        {
            if (now is "" or "Mount") return new ProfileCell(label, printed.Length == 0 ? "" : "–");
            // from a mount it always has: that simply is the value
            return from is { Upgrade: false }
                ? new ProfileCell(label, Shown(stat, now))
                : new ProfileCell(label, "–", Shown(stat, now));
        }

        return new ProfileCell(label, Shown(stat, printed), now == printed ? null : Shown(stat, now));
    }

    /// <summary>One row per attacking part, riders first.</summary>
    private static ProfileSection Offensive(List<Part> parts, List<Upgrade> upgrades)
    {
        var rows = new List<ProfileRow>();
        var placed = new HashSet<Upgrade>();
        foreach (var part in parts)
        {
            var first = true;
            foreach (var line in part.Model.Lines.Where(l => l.Kind == "Offensive"))
            {
                // what was taken goes to the first attacking part of the rider, or of the mount it was taken for
                var added = first
                    ? upgrades.Where(u => u.Section == "Offensive" && u.Mount == part.Mount?.Name && placed.Add(u))
                        .Select(u => u.Ref).ToList()
                    : [];
                first = false;
                var cells = line.Stats.Select(s =>
                {
                    var now = part.Now("Offensive", s.Label, s.Value);
                    return new ProfileCell(s.Label, s.Value, now == s.Value ? null : now);
                }).ToList();
                var rules = line.Rules.Select(r => r with { Upgrade = part.Mount?.Upgrade == true }).Concat(added);
                rows.Add(new ProfileRow(line.Name, part.Mount, cells, Unique(rules), line.Tags));
            }
        }

        // nothing to put them on, e.g. a mount without attacks
        return new ProfileSection("Offensive", rows,
            Unique(upgrades.Where(u => u.Section == "Offensive" && !placed.Contains(u)).Select(u => u.Ref)));
    }

    private sealed record Upgrade(RuleRef Ref, string Section, string? Mount);

    /// <summary>Where each upgrade is listed: by what it changes, else by what it is.</summary>
    private static List<Upgrade> Upgrades(List<Part> parts, IReadOnlyList<Taken> taken)
    {
        var mounts = parts.Where(p => p.Mount is not null).Select(p => p.Mount!.Name).ToHashSet();
        return taken
            // the mount itself is shown by its rows
            .Where(t => t.Option is not { Models.Count: > 0 })
            .Select(t =>
            {
                var lines = (t.Option?.Changes ?? []).Select(c => c.Line).Distinct().ToList();
                var section = lines is [var only] && only is "Offensive" or "Defensive" ? only
                    : t.CardKind is "Melee Weapon" or "Ranged Weapon" or "Attack Attribute" or "Weapon Enchant"
                        ? "Offensive"
                    : t.CardKind is "Armour" or "Armour Enchant" ? "Defensive"
                    // as army builders do: what was taken for a mount stands with its attacks
                    : t.Mount is not null && mounts.Contains(t.Mount) ? "Offensive"
                    : "Global";
                return new Upgrade(t.Written with { Upgrade = true }, section, t.Mount);
            })
            .ToList();
    }

    /// <summary>Each name once; what the unit always has wins over the same taken as an upgrade.</summary>
    private static List<RuleRef> Unique(IEnumerable<RuleRef> rules) => rules
        .GroupBy(r => RuleName.Of(r.Name))
        .Select(g => g.OrderBy(r => r.Upgrade).First())
        .ToList();
}
