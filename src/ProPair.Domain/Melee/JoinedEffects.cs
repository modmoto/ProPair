namespace ProPair.Domain.Melee;

public static class JoinedEffects
{
    private sealed record Part(MeleeAttackRow Row, List<RuleToken> Add, int Str = 0, int Off = 0, int AP = 0);

    private sealed class Model(MeleeUnit unit, bool charging)
    {
        public bool Charging => charging;
        public List<Part> Parts { get; } = unit.Attacks.Select(a => new Part(a, [])).ToList();
        public List<RuleToken> Add { get; } = [];
        public int Def { get; set; }
        public int Arm { get; set; }

        public void Rule(string name, string args = "") => Add.Add(new RuleToken(name, args));

        public void ForParts(Func<MeleeAttackRow, bool> which, Func<Part, Part> change)
        {
            for (var i = 0; i < Parts.Count; i++)
                if (which(Parts[i].Row))
                    Parts[i] = change(Parts[i]);
        }

        public void Attacks(Func<MeleeAttackRow, bool> which, string name, string args = "") =>
            ForParts(which, p => p with { Add = [.. p.Add, new RuleToken(name, args)] });
    }

    private sealed record Source(Action<Model, MeleeUnit> Give, bool Bearer = true, bool Characters = true);

    private static bool Any(MeleeAttackRow _) => true;
    private static bool OnFoot(MeleeAttackRow row) => !row.Tagged("Mount");

    private static Source RankAndFile(Action<Model, MeleeUnit> give) => new(give, Bearer: false, Characters: false);

    private static Source WithBearer(Action<Model, MeleeUnit> give) => new(give, Characters: false);

    private static Source Unit(Action<Model, MeleeUnit> give) => new(give);

    private static readonly Dictionary<string, Source> Sources = new(StringComparer.OrdinalIgnoreCase)
    {
        // Weapon Master: a charging model keeps its lance and takes the Bastard Sword afterwards
        ["Generosity"] = RankAndFile((m, u) =>
        {
            // "Rank-and-File model parts without mount"
            if (!u.Has("Nobility") || u.Mounted) return;
            m.ForParts(r => OnFoot(r) && !r.Rules.Any(x => x.Is("Bastard Sword") || x.Is("Great Weapon")
                    || (m.Charging && (x.Is("Lance") || x.Is("Light Lance")))),
                p => p with { Str = p.Str + 1, Add = [.. p.Add, new RuleToken("Bastard Sword", "")] });
        }),
        ["Sacred Relic"] = Unit((m, _) => m.Attacks(Any, "Fight in Extra Rank")),
        ["Forest Guide"] = Unit((m, _) => m.Attacks(Any, "Magical Attacks")),
        ["Herald of Sura"] = Unit((m, _) => m.Attacks(Any, "Magical Attacks")),
        ["Great Protector"] = RankAndFile((m, _) => m.Rule("Parry")),
        ["Headbashers"] = RankAndFile((m, _) => m.Attacks(r => r.Tagged("Orc"), "Lethal Strike")),
        ["Ghoul Lord"] = WithBearer((m, _) => m.Attacks(Any, "Poison Attacks")),
        ["Hypnotic Pendant"] = WithBearer((m, u) =>
        {
            if (u.Has("Hypnotic Pendant") || u.Height is >= 1 and <= 2) m.Rule("Parry");
        }),
        ["Undying Will"] = RankAndFile((m, u) =>
        {
            if (!u.Attacks.Any(r => r.Tagged("Skeleton") && OnFoot(r))) return;
            m.Def += 2;
            m.ForParts(r => r.Tagged("Skeleton") && OnFoot(r), p => p with
            {
                Off = p.Off + 2,
                Add = [.. p.Add, new RuleToken("Lethal Strike", ""), new RuleToken("Magical Attacks", "")],
            });
        }),
        ["Venomous Fortress"] = RankAndFile((m, _) =>
        {
            m.Attacks(r => r.Tagged("Skink"), "First Strike", "Hatred");
            m.Attacks(r => r.Tagged("Skink"), "Poison Attacks");
        }),
        ["Forest Guardian"] = WithBearer((m, u) =>
            m.Attacks(r => u.Character || r.Tagged("Elf"), "First Strike", "Hatred")),
        ["Skorchit Alchemist"] = RankAndFile((m, u) =>
        {
            if (u.Height == 1) m.Attacks(Any, "First Strike", "Flaming Attacks, Zeal");
        }),
        ["Pestilent Pulpit"] = Unit((m, _) => m.Attacks(Any, "Poison Attacks")),
        ["The Aleward Crew"] = RankAndFile((m, _) =>
        {
            m.Arm += 1;
            m.Rule("Aegis", "3+, against Flaming Attacks");
        }),
        ["Academy Commander"] = Unit((m, _) => m.Attacks(r => r.Tagged("Academy"), "Artistry of Death")),
        ["War Banner of Rymâ"] = RankAndFile((m, _) =>
            m.Attacks(r => r.Tagged("Elf") && OnFoot(r), "Devastating Charge", "+1 Str")),
        ["Banner of Urlain"] = RankAndFile((m, _) =>
            m.Attacks(r => r.Tagged("Elf") && OnFoot(r), "Devastating Charge", "+1 Att")),
        ["Banner of Shamut"] = Unit((m, _) => m.ForParts(Any, p => p with { Off = p.Off + 1 })),
        ["Black Standard of Zagvozd"] = Unit((m, _) =>
            m.Attacks(r => r.Tagged("Skeleton") && OnFoot(r), "Hit Bonus")),
        ["Sacred Aquila"] = WithBearer((m, _) => m.Attacks(Any, "Fury")),
        ["Navigator's Banner"] = Unit((m, _) => m.Rule("First Strike", "Aegis (5+)")),
        ["Banner of the Gyengget"] = Unit((m, _) => m.Attacks(Any, "First Strike", "Reroll Ones")),
        ["Wasteland Torch"] = Unit((m, _) => m.Attacks(Any, "First Strike", "Flaming Attacks")),
        ["Zealots' Banner"] = Unit((m, _) => m.Attacks(Any, "Extra Support", "2")),
        ["Predator Pennant"] = Unit((m, _) => m.Rule("Devastating Charge", "Distracting")),
        ["Rune Craft Mastery"] = Unit((m, _) => m.ForParts(Any, p => p with { AP = p.AP + 1 })),
        ["Blessings"] = Unit((m, _) => m.Attacks(OnFoot, "First Strike", "Hatred")),
        ["Scarred Bark"] = Unit((m, _) => m.Attacks(r => r.Tagged("Sylvan Spirit"), "First Strike", "Hatred")),
        ["Sheltering Standard"] = Unit((m, _) => m.Rule("Sheltering Standard")),
        ["In Your Name"] = Unit((_, _) => { }),
        ["Koru Stone"] = Unit((m, _) => m.Rule("Beacon of Courage")),
        ["Cohort Coordination"] = RankAndFile((m, u) =>
        {
            if (u.Has("Standard Bearer")) m.Attacks(Any, "Fight in Extra Rank");
        }),
        ["Godspeaker"] = Unit((m, _) => m.Rule("Unstable")),
        ["Tome of the Ratking"] = Unit((m, _) => m.Rule("Unstable")),
        ["Hunt Leader"] = Unit((m, _) => m.Attacks(r => r.Tagged("Magnasaur"), "Fury")),
        ["Grandmaster of the Sword"] = Unit((_, _) => { }),
        ["Tomb Harbinger"] = Unit((_, _) => { }),
    };

    // lists write apostrophes either way
    private static string Key(string name) => name.Replace('’', '\'');

    public static bool IsSource(string name) => Sources.ContainsKey(Key(name));

    public static MeleeUnit Apply(MeleeUnit unit, bool rankAndFile, IReadOnlyList<MeleeUnit> members, bool charging,
        bool firstRound)
    {
        var model = new Model(unit, charging);
        foreach (var member in members)
            foreach (var rule in member.Rules.DistinctBy(r => r.Name.ToLowerInvariant()))
            {
                if (!Sources.TryGetValue(Key(rule.Name), out var source)) continue;
                var own = ReferenceEquals(member, unit);
                // "it counts as a Rank-and-File model for the purposes of Undying Will"
                var counts = rankAndFile || (own ? source.Bearer : source.Characters)
                    || (rule.Is("Undying Will") && unit.Has("Tomb Harbinger"));
                if (counts) source.Give(model, unit);
            }

        // "While joined to a unit containing Sword Masters, the model's unit benefits from +1 Agi."
        var swordMasters = members.Any(m => m.Name.StartsWith("Sword Master", StringComparison.OrdinalIgnoreCase))
            && members.Any(m => m.Has("Grandmaster of the Sword"));
        if (unit.Has("Tomb Harbinger"))
            model.ForParts(r => OnFoot(r), p => p with
            {
                Add = [.. p.Add, new RuleToken("Fury", ""), new RuleToken("Lethal Strike", "")],
            });

        // "Fury while a Pharaoh or Nomarch is joined to its unit"
        if (unit.Has("In Your Name") && members.Any(m => m.Name is "Pharaoh" or "Nomarch"))
            model.Attacks(Any, "Fury");

        var agility = swordMasters ? 1 : 0;
        var attacks = model.Parts.Select(p => p.Row with
        {
            Str = Math.Min(10, p.Row.Str + p.Str),
            PrintedStr = p.Row.PrintedStr + p.Str,
            Off = Math.Min(10, p.Row.Off + p.Off),
            AP = Math.Min(10, p.Row.AP + p.AP),
            PrintedAP = p.Row.PrintedAP + p.AP,
            Agi = p.Row.Agi + agility,
            PrintedAgi = p.Row.PrintedAgi + agility,
            Rules = [.. p.Row.Rules, .. p.Add],
        }).ToList();

        // what First Strike and Devastating Charge give the whole model while they count
        var granted = new List<RuleToken>();
        var def = model.Def;
        foreach (var token in unit.ModelRules.Concat(model.Add).Concat(attacks.SelectMany(a => a.Rules)))
        {
            if (!(firstRound && token.Is("First Strike")) && !(charging && token.Is("Devastating Charge"))) continue;
            var (changes, rules) = RuleEffects.Granted(token);
            def += changes.Where(c => c.Stat == "Def").Sum(c => c.By);
            granted.AddRange(rules.Where(r => r.Is("Stubborn") || r.Is("Aegis") || r.Is("Distracting")));
        }

        var modelRules = unit.ModelRules.Concat(model.Add).ToList();
        return unit with
        {
            Def = Math.Min(10, unit.Def + def),
            Arm = unit.Arm + model.Arm,
            Attacks = attacks,
            ModelRules = modelRules,
            Rules = unit.Rules.Concat(model.Add).Concat(model.Parts.SelectMany(p => p.Add)).Concat(granted).ToList(),
        };
    }
}
