using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using ProPair.Adapters.NewRecruit.Acl;
using ProPair.Application.Ports;
using ProPair.Domain.Rules;

namespace ProPair.Adapters.NewRecruit.Api;

public sealed class RulesOptions
{
    /// <summary>The public GitHub repository New Recruit builds "The 9th Age 3rd Edition" from.</summary>
    public string Repository { get; set; } = "vflam/t9a";

    public string Branch { get; set; } = "master";

    /// <summary>Interface of the New Recruit website (not the API with login): the only source of the translation.</summary>
    public string WebsiteUrl { get; set; } = "https://www.newrecruit.eu/api/rpc";

    /// <summary>"The 9th Age 3rd Edition" there, and its book with the French translation.</summary>
    public long GameSystemId { get; set; } = 736602462;

    public long FrenchBookId { get; set; } = 4294130048;
}

/// <summary>
/// The army books on GitHub; no login. Asking whether anything changed is one request, so a daily run without
/// changes costs nothing.
/// </summary>
public sealed class RulesRepositoryClient(HttpClient http, RulesOptions options) : IRulesSource
{
    private const string Api = "https://api.github.com/repos/";
    private const string Raw = "https://raw.githubusercontent.com/";

    public async Task<string> GetRevisionAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Api}{options.Repository}/commits/{options.Branch}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.sha"));
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var commit = (await response.Content.ReadAsStringAsync(ct)).Trim();
        return $"{RulesTranslator.Version}:{commit}";
    }

    public async Task<IReadOnlyList<ArmyRules>> GetAsync(string revision, CancellationToken ct = default)
    {
        var commit = revision[(revision.IndexOf(':') + 1)..];
        var tree = await http.GetFromJsonAsync<Tree>($"{Api}{options.Repository}/git/trees/{commit}", ct);
        var files = new Dictionary<string, string>();
        foreach (var path in (tree?.Files ?? []).Select(f => f.Path).Where(p => p.EndsWith(".json", StringComparison.Ordinal)))
            files[path] = await http.GetStringAsync(
                $"{Raw}{options.Repository}/{commit}/{Uri.EscapeDataString(path)}", ct);
        return RulesTranslator.Translate(files);
    }

    private sealed record Tree([property: JsonPropertyName("tree")] List<TreeFile>? Files);

    private sealed record TreeFile([property: JsonPropertyName("path")] string Path);
}
