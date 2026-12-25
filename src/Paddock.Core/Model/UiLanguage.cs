using System.Globalization;

namespace Paddock.Core.Model;

public enum UiLanguage
{
    /// <summary>German on a German Windows, English on any other.</summary>
    Auto,
    German,
    English,
}

public static class UiLanguages
{
    /// <summary>Display language of Windows, read before anything is changed.</summary>
    private static readonly CultureInfo Windows = CultureInfo.CurrentUICulture;

    /// <summary>Switches the language of all texts created from now on, including those of plugins.</summary>
    public static void Apply(UiLanguage language)
    {
        var culture = Resolve(language, Windows);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>Keeps the Windows variant (de-AT, en-GB) where it fits.</summary>
    public static CultureInfo Resolve(UiLanguage language, CultureInfo windows)
    {
        var wanted = language switch
        {
            UiLanguage.German => "de",
            UiLanguage.English => "en",
            _ => windows.TwoLetterISOLanguageName == "de" ? "de" : "en",
        };
        return windows.TwoLetterISOLanguageName == wanted ? windows : CultureInfo.GetCultureInfo(wanted);
    }

    /// <summary>"de", "german" ... for the command line; null if unknown.</summary>
    public static UiLanguage? Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "auto" => UiLanguage.Auto,
        "de" or "german" or "deutsch" => UiLanguage.German,
        "en" or "english" or "englisch" => UiLanguage.English,
        _ => null,
    };
}
