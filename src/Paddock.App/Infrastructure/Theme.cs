using System.Windows.Media;

namespace Paddock.App.Infrastructure;

internal static class Theme
{
    public static SolidColorBrush Brush(string? hex, string fallback)
    {
        var brush = new SolidColorBrush(ParseColor(hex) ?? ParseColor(fallback) ?? Colors.Gray);
        brush.Freeze();
        return brush;
    }

    public static Color? ParseColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        try { return (Color)ColorConverter.ConvertFromString(hex.Trim()); }
        catch (FormatException) { return null; }
    }

    /// <summary>Quick presets in the paddock menu: background, title bar and a readable text colour (null = theme default).</summary>
    public static (string Name, string? Color, string? Title, string? Text)[] Presets =>
    [
        (L.T("Standard", "Default"), null, null, null),
        (L.T("Graphit", "Graphite"), "#B0202020", "#D0181818", "#FFF2F2F2"),
        (L.T("Blau", "Blue"), "#B0153A5B", "#D00F2A42", "#FFF2F2F2"),
        (L.T("Grün", "Green"), "#B01E4D2B", "#D0163A20", "#FFF2F2F2"),
        (L.T("Violett", "Purple"), "#B03F2560", "#D02E1B47", "#FFF2F2F2"),
        (L.T("Rot", "Red"), "#B05C1F1F", "#D0451717", "#FFF2F2F2"),
        (L.T("Hell", "Light"), "#C0EDEDED", "#E0DADADA", "#FF1B1B1B"),
        (L.T("Unsichtbar", "Invisible"), "#01000000", "#01000000", null),
    ];
}
