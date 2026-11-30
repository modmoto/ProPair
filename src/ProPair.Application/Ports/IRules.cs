using ProPair.Domain.Rules;

namespace ProPair.Application.Ports;

/// <summary>Where the army rules come from. The adapter translates their format (anti-corruption layer).</summary>
public interface IRulesSource
{
    /// <summary>Changes whenever the rules there, or our translation of them, change.</summary>
    Task<string> GetRevisionAsync(CancellationToken ct = default);

    /// <summary>All armies at that revision.</summary>
    Task<IReadOnlyList<ArmyRules>> GetAsync(string revision, CancellationToken ct = default);
}

/// <summary>Where the French names of units and upgrades come from.</summary>
public interface IForeignNamesSource
{
    Task<ForeignNames> GetAsync(CancellationToken ct = default);
}

/// <summary>Our copy of the army rules.</summary>
public interface IRulesRepository
{
    Task<ArmyRules?> GetAsync(string armyId, CancellationToken ct = default);

    /// <summary>Revision of the stored rules; null while there are none or not all of them are of the same one.</summary>
    Task<string?> GetRevisionAsync(CancellationToken ct = default);

    Task SaveAsync(IReadOnlyList<ArmyRules> armies, string revision, CancellationToken ct = default);

    /// <summary><see cref="ForeignNames.None"/> while there are none.</summary>
    Task<ForeignNames> GetForeignNamesAsync(CancellationToken ct = default);

    Task SaveForeignNamesAsync(ForeignNames names, CancellationToken ct = default);
}
