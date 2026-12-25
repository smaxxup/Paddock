using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Paddock.App.Interop;

/// <summary>
/// Makes Win32 popup menus (shell context menu, paddock menu) follow the system dark mode like Explorer's do.
/// Uses the uxtheme exports Explorer, Notepad++, Windows Terminal etc. rely on (by ordinal, available since
/// Windows 10 1903). If anything is missing the menus simply stay light.
/// </summary>
internal static class DarkMode
{
    private enum PreferredAppMode { Default = 0, AllowDark = 1 }

    [DllImport("uxtheme.dll", EntryPoint = "#133")] private static extern bool AllowDarkModeForWindow(IntPtr hwnd, bool allow);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern PreferredAppMode SetPreferredAppMode(PreferredAppMode mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();

    private static bool _available;

    public static bool SystemUsesDark
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
    }

    public static void Init()
    {
        if (Environment.OSVersion.Version.Build < 18362) return; // 1903
        try
        {
            SetPreferredAppMode(PreferredAppMode.AllowDark); // "AllowDark" = follow the system setting
            FlushMenuThemes();
            _available = true;
        }
        catch (EntryPointNotFoundException) { }
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _available) FlushMenuThemes();
        };
    }

    /// <summary>Menus owned by this window are drawn dark when the system is dark.</summary>
    public static void Allow(IntPtr hwnd)
    {
        if (!_available || hwnd == IntPtr.Zero) return;
        try { AllowDarkModeForWindow(hwnd, true); }
        catch (EntryPointNotFoundException) { _available = false; }
    }
}
