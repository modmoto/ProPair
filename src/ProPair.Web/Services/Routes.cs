namespace ProPair.Web.Services;

/// <summary>Where a preparation is, and the link token that opens it (null: not known on this device).</summary>
public sealed record PrepAddress(string Tournament, string Team, string? Key);

/// <summary>
/// Page URLs, named after what they show. Relative to the base href. Links inside a preparation keep ?k=,
/// so a copied address works for whoever receives it.
/// </summary>
public static class Routes
{
    public const string Tournaments = "";
    public const string Profile = "me";
    public const string Admin = "admin";
    public const string RandomPractice = "practice";
    public static string Practice(string tournament, string team, string opponent) => $"practice/{tournament}/{team}/{opponent}";
    public static string Tournament(string slug) => $"tournaments/{slug}";
    public static string Preparation(PrepAddress at) => Page(at, "");
    public static string Matrix(PrepAddress at, string opponent) => Page(at, $"/{opponent}");
    public static string Pairing(PrepAddress at, string opponent) => Page(at, $"/{opponent}/pairing");
    public static string PairingLists(PrepAddress at, string opponent) => Page(at, $"/{opponent}/pairing/lists");

    /// <summary>Not a page: the file download from the API. No opponents = all of them.</summary>
    public static string PdfExport(PrepAddress at, IEnumerable<Guid> opponents) =>
        ProPairApi.Url(at, "/export.pdf", opponents.Select(id => ("opponent", (string?)id.ToString())).ToArray());

    private static string Page(PrepAddress at, string path) =>
        $"{Tournament(at.Tournament)}/{at.Team}{path}{(at.Key is null ? "" : $"?k={Uri.EscapeDataString(at.Key)}")}";
}
