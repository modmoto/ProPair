using System.Net.Http.Json;
using System.Text.Json;
using ProPair.Contracts;

namespace ProPair.Web.Services.Auth;

/// <summary>
/// Which identity provider to use is a setting of the server. The device keeps the last answer, so the app
/// starts without waiting for it – and without network.
/// </summary>
public static class AuthConfig
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string StorageKey = "authConfig";
    private static readonly AuthConfigDto None = new("", "", []);

    public static async Task<AuthConfigDto> LoadAsync(string baseAddress, Preferences store)
    {
        if (Read(await store.GetStringAsync(StorageKey)) is { } cached)
        {
            _ = FetchAsync(baseAddress, store); // a changed setting applies from the next start
            return cached;
        }
        return await FetchAsync(baseAddress, store) ?? None; // signing in fails, everything else works
    }

    private static async Task<AuthConfigDto?> FetchAsync(string baseAddress, Preferences store)
    {
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri(baseAddress), Timeout = TimeSpan.FromSeconds(8) };
            var config = await http.GetFromJsonAsync<AuthConfigDto>("api/auth-config");
            if (config is not null) await store.SetStringAsync(StorageKey, JsonSerializer.Serialize(config, Json));
            return config;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    private static AuthConfigDto? Read(string? json)
    {
        try { return json is null ? null : JsonSerializer.Deserialize<AuthConfigDto>(json, Json); }
        catch (JsonException) { return null; }
    }
}
