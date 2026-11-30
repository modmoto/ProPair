using ProPair.Application.Ports;
using ProPair.Domain.Common;
using ProPair.Domain.Rules;

namespace ProPair.Application.UseCases;

/// <param name="Updated">False: our copy was already current.</param>
public sealed record RulesSyncReport(string Revision, bool Updated, int Armies);

/// <summary>Copies the army rules into our database, only when they changed. A failure keeps the last copy.</summary>
public sealed class SyncRules(IRulesSource source, IRulesRepository rules)
{
    public async Task<RulesSyncReport> ExecuteAsync(CancellationToken ct = default)
    {
        var revision = await source.GetRevisionAsync(ct);
        if (revision == await rules.GetRevisionAsync(ct)) return new RulesSyncReport(revision, false, 0);

        var armies = await source.GetAsync(revision, ct);
        if (armies.Count == 0 || armies.Any(a => a.Units.Count == 0))
            throw new DomainException("The rules source delivered no units – keeping the stored rules.");
        await rules.SaveAsync(armies, revision, ct);
        return new RulesSyncReport(revision, true, armies.Count);
    }
}

/// <summary>
/// Copies the French names. On its own: their source is a different one, and English lists never depend on it.
/// </summary>
public sealed class SyncForeignNames(IForeignNamesSource source, IRulesRepository rules)
{
    /// <returns>How many names were stored.</returns>
    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        var names = await source.GetAsync(ct);
        if (names.English.Count == 0)
            throw new DomainException("The translation source delivered no names – keeping the stored ones.");
        await rules.SaveForeignNamesAsync(names, ct);
        return names.English.Count;
    }
}

/// <summary>Entry points for the background jobs (Hangfire calls these in the sync process).</summary>
public sealed class RulesSyncJob(SyncRules sync, SyncForeignNames names)
{
    public Task<RulesSyncReport> SyncAsync() => sync.ExecuteAsync();

    public Task<int> SyncForeignNamesAsync() => names.ExecuteAsync();
}

public sealed record ListRequest(string ArmyId, string ListText);

/// <summary>What can be opened in army lists, in the order asked. Unknown armies come back without anything.</summary>
public sealed class AnnotateLists(IRulesRepository rules)
{
    private const int MaxLists = 40;
    private const int MaxListLength = 20_000;

    public async Task<IReadOnlyList<AnnotatedList>> ExecuteAsync(IReadOnlyList<ListRequest> lists,
        CancellationToken ct = default)
    {
        if (lists.Count > MaxLists || lists.Any(l => l.ListText.Length > MaxListLength))
            throw new DomainException("Too many or too long army lists.");

        var french = await rules.GetForeignNamesAsync(ct);
        var armies = new Dictionary<string, ArmyRules?>();
        var result = new List<AnnotatedList>(lists.Count);
        foreach (var list in lists)
        {
            if (!armies.TryGetValue(list.ArmyId, out var army))
                armies[list.ArmyId] = army = await rules.GetAsync(list.ArmyId, ct);
            result.Add(army is null ? AnnotatedList.Empty : ListRules.Annotate(army, list.ListText, french));
        }

        return result;
    }
}
