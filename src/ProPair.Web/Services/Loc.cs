using System.Globalization;

namespace ProPair.Web;

/// <summary>
/// The UI languages of the app and the choice of the current one. The texts live in the RESX files next to each
/// page or component (Pages/Home.resx, Pages/Home.de.resx, …); the members in Texts/Home.cs read them.
/// </summary>
public static class Loc
{
    /// <summary>Languages the app has texts for; the first is the base (English).</summary>
    public static readonly string[] Languages = ["en", "de", "fr", "it", "es", "pl"];

    /// <summary>Sets the UI language for the whole app (before the first page is rendered).</summary>
    public static void Use(string? language)
    {
        if (language is null || Array.IndexOf(Languages, language) < 0) return;
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    /// <summary>The language the app uses now: the stored choice, else the browser's, else English.</summary>
    public static string Current
    {
        get
        {
            var code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return Array.IndexOf(Languages, code) < 0 ? "en" : code;
        }
    }
}
