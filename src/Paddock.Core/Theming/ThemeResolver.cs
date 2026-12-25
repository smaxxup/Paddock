using System.Globalization;
using Paddock.Core.Model;

namespace Paddock.Core.Theming;

/// <summary>Colours actually used for one paddock, as #AARRGGBB.</summary>
public sealed record ResolvedTheme(
    string Background,
    string TitleBackground,
    string Foreground,
    string Accent,
    double CornerRadius,
    bool IsDark);

public static class ThemeResolver
{
    /// <param name="systemDark">Windows apps use dark mode.</param>
    /// <param name="windowsAccent">Current Windows accent colour (#AARRGGBB) or null if unknown.</param>
    public static ResolvedTheme Resolve(ThemeConfig theme, bool systemDark, string? windowsAccent)
    {
        var dark = !theme.FollowSystemMode || systemDark;
        var accent = theme.UseWindowsAccent && IsColor(windowsAccent) ? windowsAccent! : theme.Accent;
        return dark
            ? new ResolvedTheme(theme.Background, theme.TitleBackground, theme.Foreground, accent, theme.CornerRadius, true)
            : new ResolvedTheme(theme.LightBackground, theme.LightTitleBackground, theme.LightForeground, accent, theme.CornerRadius, false);
    }

    /// <summary>Per-paddock overrides on top of the global theme.</summary>
    public static ResolvedTheme ForPaddock(ResolvedTheme global, PaddockConfig paddock) => global with
    {
        Background = IsColor(paddock.Color) ? paddock.Color! : global.Background,
        TitleBackground = IsColor(paddock.TitleColor) ? paddock.TitleColor! : global.TitleBackground,
        Foreground = IsColor(paddock.TextColor) ? paddock.TextColor! : global.Foreground,
    };

    /// <summary>Windows stores the accent as ABGR DWORD (HKCU\Software\Microsoft\Windows\DWM\AccentColor).</summary>
    public static string FromAbgr(uint abgr)
    {
        var r = abgr & 0xFF;
        var g = (abgr >> 8) & 0xFF;
        var b = (abgr >> 16) & 0xFF;
        return $"#FF{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>Same colour with another alpha, e.g. for hover/selection tints derived from the text colour.</summary>
    public static string WithAlpha(string color, byte alpha) =>
        TryParse(color, out _, out var r, out var g, out var b) ? $"#{alpha:X2}{r:X2}{g:X2}{b:X2}" : color;

    /// <summary>
    /// Fully transparent pixels of a layered window let clicks fall through to the window below, so a paddock with a
    /// 0-alpha background would only react on its text and icons. Alpha 1/255 is invisible but catches the mouse.
    /// </summary>
    public static string Clickable(string color) =>
        TryParse(color, out var a, out _, out _, out _) && a == 0 ? WithAlpha(color, 1) : color;

    public static bool IsColor(string? value) => value is not null && TryParse(value, out _, out _, out _, out _);

    /// <summary>#RGB, #RRGGBB or #AARRGGBB.</summary>
    public static bool TryParse(string value, out byte a, out byte r, out byte g, out byte b)
    {
        a = 255; r = g = b = 0;
        var hex = value.Trim().TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}"));
        if (hex.Length == 6) hex = "FF" + hex;
        if (hex.Length != 8 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var argb)) return false;
        (a, r, g, b) = ((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        return true;
    }
}
