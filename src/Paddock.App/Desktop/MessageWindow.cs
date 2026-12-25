using System.Windows.Input;
using System.Windows.Interop;
using Paddock.App.Interop;

namespace Paddock.App.Desktop;

/// <summary>
/// Hidden top-level window that receives broadcasts (TaskbarCreated = Explorer restarted,
/// display changes) and global hotkeys. Message-only windows don't get broadcasts, hence top-level.
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _source;
    private readonly uint _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    private readonly Dictionary<int, Action> _hotkeys = [];
    private int _nextHotkeyId = 1;

    public IntPtr Handle => _source.Handle;
    public event Action? ExplorerRestarted;
    public event Action? DisplayChanged;

    public MessageWindow()
    {
        var p = new HwndSourceParameters("PaddockMessageWindow")
        {
            Width = 0, Height = 0, PositionX = -32000, PositionY = -32000,
            WindowStyle = unchecked((int)Native.WS_POPUP),
            ExtendedWindowStyle = (int)Native.WS_EX_TOOLWINDOW,
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    /// <summary>Registers e.g. "Ctrl+Alt+Space". Returns an error text if the combo is invalid or taken.</summary>
    public string? RegisterHotkey(string combo, Action action)
    {
        if (string.IsNullOrWhiteSpace(combo)) return null;
        if (!TryParse(combo, out var mods, out var vk)) return L.T($"Hotkey \"{combo}\" ist ungültig.", $"Hotkey \"{combo}\" is invalid.");
        var id = _nextHotkeyId++;
        if (!Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, vk))
            return L.T($"Hotkey \"{combo}\" ist bereits von einem anderen Programm belegt.", $"Hotkey \"{combo}\" is already used by another program.");
        _hotkeys[id] = action;
        return null;
    }

    public void UnregisterAllHotkeys()
    {
        foreach (var id in _hotkeys.Keys) Native.UnregisterHotKey(Handle, id);
        _hotkeys.Clear();
    }

    private static bool TryParse(string combo, out uint mods, out uint vk)
    {
        mods = 0;
        vk = 0;
        foreach (var raw in combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "strg" or "control": mods |= Native.MOD_CONTROL; break;
                case "alt": mods |= Native.MOD_ALT; break;
                case "shift" or "umschalt": mods |= Native.MOD_SHIFT; break;
                case "win": mods |= Native.MOD_WIN; break;
                default:
                    var name = raw.Length == 1 && char.IsDigit(raw[0]) ? "D" + raw : raw;
                    if (!Enum.TryParse<Key>(name, ignoreCase: true, out var key)) return false;
                    vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                    break;
            }
        }
        return vk != 0 && mods != 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == _taskbarCreated) ExplorerRestarted?.Invoke();
        else if (msg == Native.WM_DISPLAYCHANGE) DisplayChanged?.Invoke();
        else if (msg == Native.WM_HOTKEY && _hotkeys.TryGetValue(wParam.ToInt32(), out var action))
        {
            action();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAllHotkeys();
        _source.Dispose();
    }
}
