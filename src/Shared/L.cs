using System.Globalization;

namespace Paddock;

/// <summary>
/// UI texts in both languages, side by side at the place where they are used: <c>L.T("Einstellungen", "Settings")</c>.
/// The language is .NET's own UI culture of the process, so plugins see it without an API of their own. This file is
/// compiled into every assembly that shows texts.
/// </summary>
internal static class L
{
    /// <summary>German only if Windows (or the setting) says so; every other language gets English.</summary>
    public static bool IsGerman => (CultureInfo.DefaultThreadCurrentUICulture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName == "de";

    public static string T(string german, string english) => IsGerman ? german : english;

    /// <summary>For weekday and month names. Numbers and short dates follow the region set in Windows (CurrentCulture).</summary>
    public static CultureInfo Names
    {
        get
        {
            var language = IsGerman ? "de" : "en";
            return CultureInfo.CurrentCulture.TwoLetterISOLanguageName == language ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(language);
        }
    }
}
