using Microsoft.Win32;

namespace Paddock.App.Desktop;

/// <summary>Reads Explorer's own desktop view settings so Paddock can match them.</summary>
internal static class ExplorerSettings
{
    private const string DesktopBag = @"Software\Microsoft\Windows\Shell\Bags\1\Desktop";
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    /// <summary>The user switched off "Show desktop icons" (desktop menu → View) in Explorer itself.</summary>
    public static bool DesktopIconsSwitchedOff()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Advanced);
        return key?.GetValue("HideIcons") is int and not 0;
    }

    /// <summary>Desktop icon size (View → small/medium/large, Ctrl+wheel) in 96-DPI units; 48 if unknown.</summary>
    public static int DesktopIconSize()
    {
        using var key = Registry.CurrentUser.OpenSubKey(DesktopBag);
        return key?.GetValue("IconSize") is int size && size is >= 16 and <= 256 ? size : 48;
    }
}
