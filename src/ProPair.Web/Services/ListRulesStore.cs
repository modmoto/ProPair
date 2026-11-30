using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.JSInterop;
using ProPair.Contracts;

namespace ProPair.Web.Services;

/// <summary>
/// The rules of army lists: asked from the server once per visit (they are updated daily) and kept on the device,
/// so they open without network too.
/// </summary>
public sealed class ListRulesStore(ProPairApi api, IJSRuntime js)
{
    private const int BatchSize = 40;
    private const int Shape = 2; // raise it when the answer changes: what devices stored before is then ignored
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, ListRulesDto> _known = [];
    private readonly HashSet<string> _current = [];            // answered by the server during this visit
    private readonly Dictionary<string, Task> _loading = [];

    /// <summary>What is known without asking the server: from this visit or from the device.</summary>
    public async Task<ListRulesDto?> StoredAsync(PlayerDto player)
    {
        if (player.ListText.Length == 0) return null;
        var key = Key(player);
        if (_known.TryGetValue(key, out var known)) return known;
        try
        {
            var text = await js.InvokeAsync<string?>("proPair.rules.get", key);
            if (text is null || JsonSerializer.Deserialize<ListRulesDto>(text, Json) is not { } stored) return null;
            _known.TryAdd(key, stored);
            return _known[key];
        }
        catch (Exception e) when (e is JSException or JsonException) { return null; }
    }

    /// <summary>The current rules; without network the stored ones.</summary>
    public async Task<ListRulesDto?> GetAsync(PlayerDto player)
    {
        if (player.ListText.Length == 0) return null;
        await LoadAsync([player]);
        return await StoredAsync(player);
    }

    /// <summary>Asks for all lists at once that were not asked for yet – also to have them offline later.</summary>
    public async Task LoadAsync(IEnumerable<PlayerDto> players)
    {
        var wanted = players.Where(p => p.ListText.Length > 0).DistinctBy(Key).ToList();
        foreach (var batch in wanted.Where(p => !_current.Contains(Key(p)) && !_loading.ContainsKey(Key(p))).Chunk(BatchSize))
        {
            var request = FetchAsync(batch);
            foreach (var player in batch) _loading[Key(player)] = request;
        }

        await Task.WhenAll(wanted.Select(p => _loading.GetValueOrDefault(Key(p))).OfType<Task>().Distinct().ToList());
    }

    private async Task FetchAsync(IReadOnlyList<PlayerDto> players)
    {
        await Task.Yield(); // the caller notes the request as running first
        try
        {
            var answers = await api.GetListRulesAsync(
                players.Select(p => new ListToReadDto(p.ArmyId, p.ListText)).ToList());
            foreach (var (player, rules) in players.Zip(answers))
            {
                // nothing at all: the server has no rules for this army (yet) – keep what the device has
                if (rules.Cards.Count == 0) continue;
                var key = Key(player);
                _known[key] = rules;
                _current.Add(key);
                await js.InvokeVoidAsync("proPair.rules.set", key, JsonSerializer.Serialize(rules, Json));
            }
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or JSException or TaskCanceledException)
        {
            // offline or no room on the device: the lists simply stay as they are
        }
        finally
        {
            foreach (var player in players) _loading.Remove(Key(player));
        }
    }

    private static string Key(PlayerDto player) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Shape}\n{player.ArmyId}\n{player.ListText}")));
}
