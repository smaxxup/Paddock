namespace Paddock.App.Interop;

/// <summary>
/// Small builder for native Win32 popup menus. Used for the paddock menu so it looks exactly like the
/// shell context menu next to it (same font, spacing and dark mode).
/// </summary>
internal sealed class NativeMenu
{
    private sealed record Entry(string? Text, Action? Run, bool Checked, bool Enabled, NativeMenu? Sub);

    private readonly List<Entry> _entries = [];

    public NativeMenu Add(string text, Action run, bool isChecked = false, bool enabled = true)
    {
        _entries.Add(new Entry(text, run, isChecked, enabled, null));
        return this;
    }

    public NativeMenu Separator()
    {
        if (_entries.Count > 0 && _entries[^1].Text is not null) _entries.Add(new Entry(null, null, false, true, null));
        return this;
    }

    public NativeMenu Submenu(string text, Action<NativeMenu> build)
    {
        var sub = new NativeMenu();
        build(sub);
        _entries.Add(new Entry(text, null, false, true, sub));
        return this;
    }

    public void Show(IntPtr owner, int screenX, int screenY)
    {
        var actions = new Dictionary<uint, Action>();
        var nextId = 1u;
        var root = Build(this, actions, ref nextId);
        try
        {
            // No SetForegroundWindow: activating a paddock would lift it above the user's windows.
            var chosen = (uint)Native.TrackPopupMenuEx(root, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON, screenX, screenY, owner, IntPtr.Zero);
            if (chosen != 0 && actions.TryGetValue(chosen, out var run)) run();
        }
        finally
        {
            Native.DestroyMenu(root); // destroys submenus too
        }
    }

    private static IntPtr Build(NativeMenu menu, Dictionary<uint, Action> actions, ref uint nextId)
    {
        var h = Native.CreatePopupMenu();
        foreach (var e in menu._entries)
        {
            if (e.Text is null) { Native.AppendMenu(h, Native.MF_SEPARATOR, UIntPtr.Zero, null); continue; }
            if (e.Sub is not null)
            {
                var subHandle = Build(e.Sub, actions, ref nextId);
                Native.AppendMenu(h, Native.MF_POPUP, (UIntPtr)(ulong)subHandle, e.Text);
                continue;
            }
            var flags = Native.MF_STRING | (e.Checked ? Native.MF_CHECKED : 0) | (e.Enabled ? 0 : Native.MF_GRAYED);
            actions[nextId] = e.Run!;
            Native.AppendMenu(h, flags, (UIntPtr)nextId, e.Text);
            nextId++;
        }
        return h;
    }
}
