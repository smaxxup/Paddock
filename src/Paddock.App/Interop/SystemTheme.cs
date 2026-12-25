using Microsoft.Win32;
using Paddock.Core.Theming;

namespace Paddock.App.Interop;

/// <summary>Windows' app mode (light/dark) and accent colour, plus a change notification.</summary>
internal static class SystemTheme
{
    public static bool IsDark => DarkMode.SystemUsesDark;

    /// <summary>The accent colour Windows uses for Start/taskbar highlights, or null if not available.</summary>
    public static string? AccentColor
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            return key?.GetValue("AccentColor") is int abgr ? ThemeResolver.FromAbgr(unchecked((uint)abgr)) : null;
        }
    }

    /// <summary>Raised (on a background thread) when mode or accent may have changed.</summary>
    public static event Action? Changed;

    static SystemTheme()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
                Changed?.Invoke();
        };
    }
}
