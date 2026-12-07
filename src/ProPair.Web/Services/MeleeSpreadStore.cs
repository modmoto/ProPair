using System.Text.Json;
using Microsoft.JSInterop;
using ProPair.Domain.Melee;

namespace ProPair.Web.Services;

public sealed class MeleeSpreadStore(ProPairApi api, IJSRuntime js)
{
    private const int OfflineRolls = 500;
    private const int OfflineBatch = 20;

    private readonly Dictionary<string, ResultSpread> _known = [];

    public async Task<ResultSpread?> GetAsync(MeleeSide mine, MeleeSide theirs, Func<bool> wanted)
    {
        var combat = MeleeCombat.Of(mine, theirs);
        var key = combat.Key();
        if (_known.TryGetValue(key, out var known)) return known;
        try
        {
            if (await js.InvokeAsync<string?>("proPair.rules.get", "spread-" + key) is { } text
                && JsonSerializer.Deserialize<ResultSpread>(text) is { } stored)
                return _known[key] = stored;
        }
        catch (Exception e) when (e is JSException or JsonException) { }

        try
        {
            var spread = await api.GetMeleeSpreadAsync(combat);
            _known[key] = spread;
            await js.InvokeVoidAsync("proPair.rules.set", "spread-" + key, JsonSerializer.Serialize(spread));
            return spread;
        }
        catch (Exception e) when (e is HttpRequestException or ApiException or JSException or TaskCanceledException)
        {
            if (_known.TryGetValue(key, out var answered)) return answered;
        }

        var sampler = combat.Spread();
        while (wanted() && sampler.Samples < OfflineRolls)
        {
            sampler.Add(OfflineBatch);
            await Task.Delay(1);
        }

        return wanted() ? sampler.Result() : null;
    }
}
