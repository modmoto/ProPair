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
    public const string AdminQuiz = "admin/quiz";

    /// <summary>The captain quiz of one link (see Admin).</summary>
    public static string Quiz(string token) => $"quiz/{token}";
    public const string RandomPractice = "practice";
    public static string Practice(string tournament, string team, string opponent) => $"practice/{tournament}/{team}/{opponent}";
    public static string Tournament(string slug) => $"tournaments/{slug}";
    public static string Preparation(PrepAddress at) => Page(at, "");
    public static string Accuracy(PrepAddress at) => $"accuracy/{at.Tournament}/{at.Team}{(at.Key is null ? "" : $"?k={Uri.EscapeDataString(at.Key)}")}";
    public static string Matrix(PrepAddress at, string opponent) => Page(at, $"/{opponent}");
    public static string Pairing(PrepAddress at, string opponent) => Page(at, $"/{opponent}/pairing");
    public static string PairingLists(PrepAddress at, string opponent) => Page(at, $"/{opponent}/pairing/lists");

    /// <summary>The inviting team's side of an online pairing.</summary>
    public static string Online(PrepAddress at, string opponent) => Page(at, $"/{opponent}/online");

    /// <summary>The team's invite link: accept it, or go on as a guest.</summary>
    public static string TeamInvite(string token) => $"invite/{Uri.EscapeDataString(token)}";

    /// <summary>The invited team's side: the link the other team gets.</summary>
    public static string Invite(string code) => $"online/{code}";

    /// <summary>Where the device keeps the code it joined a matchup with, as the invited team.</summary>
    public static string JoinedKey(string tournament, string team, string opponent) =>
        $"online.at.{tournament}.{team}.{opponent}";

    /// <summary>Where the device keeps which team of its own it saw the pairing behind a link with.</summary>
    public static string OwnSideKey(string code) => $"online.{code}.team";

    /// <summary>Not a page: the file download from the API. No opponents = all of them.</summary>
    public static string PdfExport(PrepAddress at, IEnumerable<Guid> opponents, bool summaryOnly = false) =>
        ProPairApi.Url(at, "/export.pdf", opponents.Select(id => ("opponent", (string?)id.ToString()))
            .Append(("summary", summaryOnly ? "true" : null)).ToArray());

    private static string Page(PrepAddress at, string path) =>
        $"{Tournament(at.Tournament)}/{at.Team}{path}{(at.Key is null ? "" : $"?k={Uri.EscapeDataString(at.Key)}")}";
}
