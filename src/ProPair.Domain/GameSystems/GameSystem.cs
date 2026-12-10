namespace ProPair.Domain.GameSystems;

/// <summary>Reference data: a game system and its armies.</summary>
public sealed class GameSystem(string id, string name, string shortName, IReadOnlyList<Army> armies)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string ShortName { get; } = shortName;
    public IReadOnlyList<Army> Armies { get; } = armies;

    /// <summary>Army that could not be recognised in a list text.</summary>
    public static readonly Army UnknownArmy = new(ArmyDetector.Unknown, "Unknown army", "?");

    public Army? FindArmy(string idOrName) => idOrName == ArmyDetector.Unknown ? UnknownArmy :
        Armies.FirstOrDefault(a =>
            string.Equals(a.Id, idOrName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a.Name, idOrName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a.Short, idOrName, StringComparison.OrdinalIgnoreCase));

    public static readonly GameSystem NinthAge = new("t9a", "The 9th Age", "9th Age",
    [
        T9a("beast-herds", "Beast Herds", "BH"),
        T9a("daemon-legions", "Daemon Legions", "DL"),
        T9a("dread-elves", "Dread Elves", "DE"),
        T9a("dwarven-holds", "Dwarven Holds", "DH"),
        T9a("empire-of-sonnstahl", "Empire of Sonnstahl", "EoS"),
        T9a("highborn-elves", "Highborn Elves", "HbE"),
        T9a("infernal-dwarves", "Infernal Dwarves", "ID"),
        T9a("kingdom-of-equitaine", "Kingdom of Equitaine", "KoE"),
        T9a("ogre-khans", "Ogre Khans", "OK"),
        T9a("orcs-and-goblins", "Orcs and Goblins", "O&G"),
        T9a("saurian-ancients", "Saurian Ancients", "SA"),
        T9a("sylvan-elves", "Sylvan Elves", "SE"),
        T9a("undying-dynasties", "Undying Dynasties", "UD"),
        T9a("vampire-covenant", "Vampire Covenant", "VC"),
        T9a("vermin-swarm", "Vermin Swarm", "VS"),
        T9a("warriors-of-the-dark-gods", "Warriors of the Dark Gods", "WDG"),
    ]);

    public static readonly GameSystem Warhammer40k = new("wh40k", "Warhammer 40,000", "40k",
    [
        new("adepta-sororitas", "Adepta Sororitas", "AS"),
        new("adeptus-custodes", "Adeptus Custodes", "AC"),
        new("adeptus-mechanicus", "Adeptus Mechanicus", "AdM"),
        new("aeldari", "Aeldari", "Ael"),
        new("agents-of-the-imperium", "Agents of the Imperium", "AoI"),
        new("astra-militarum", "Astra Militarum", "AM"),
        new("black-templars", "Black Templars", "BT"),
        new("blood-angels", "Blood Angels", "BA"),
        new("chaos-daemons", "Chaos Daemons", "CD"),
        new("chaos-knights", "Chaos Knights", "CK"),
        new("chaos-space-marines", "Chaos Space Marines", "CSM"),
        new("dark-angels", "Dark Angels", "DA"),
        new("death-guard", "Death Guard", "DG"),
        new("deathwatch", "Deathwatch", "DW"),
        new("drukhari", "Drukhari", "Dru"),
        new("emperors-children", "Emperor's Children", "EC"),
        new("genestealer-cults", "Genestealer Cults", "GSC"),
        new("grey-knights", "Grey Knights", "GK"),
        new("imperial-knights", "Imperial Knights", "IK"),
        new("leagues-of-votann", "Leagues of Votann", "LoV"),
        new("necrons", "Necrons", "Nec"),
        new("orks", "Orks", "Ork"),
        new("space-marines", "Space Marines", "SM"),
        new("space-wolves", "Space Wolves", "SW"),
        new("tau-empire", "T'au Empire", "Tau"),
        new("thousand-sons", "Thousand Sons", "TS"),
        new("tyranids", "Tyranids", "Tyr"),
        new("world-eaters", "World Eaters", "WE"),
    ]);

    public static IReadOnlyList<GameSystem> All => [NinthAge, Warhammer40k];

    public static GameSystem Of(string id) => All.FirstOrDefault(s => s.Id == id) ?? NinthAge;

    /// <summary>Army rules and the melee comparison exist for T9A only.</summary>
    public static bool HasRules(string armyId) => Warhammer40k.Armies.All(a => a.Id != armyId);

    /// <summary>Army ids are unique across the game systems.</summary>
    public static Army? FindAnyArmy(string id) => All.Select(s => s.FindArmy(id)).FirstOrDefault(a => a is not null);

    /// <summary>The 9th Age has an icon for every army, named like the army.</summary>
    private static Army T9a(string id, string name, string shortName) => new(id, name, shortName, $"t9a/{id}.png");
}
