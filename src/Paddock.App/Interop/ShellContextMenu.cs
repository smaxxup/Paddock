using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Paddock.App.Interop;

/// <summary>
/// Shows Explorer's real context menu for files (Open with, Send to, 7-Zip, rename, delete, properties ...)
/// via IContextMenu, plus Paddock's own commands appended at the end.
/// </summary>
internal sealed class ShellContextMenu
{
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr bc, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr eaten, out IntPtr pidl, IntPtr attrs);
        void EnumObjects(IntPtr hwnd, int flags, out IntPtr enumIdList);
        void BindToObject(IntPtr pidl, IntPtr bc, ref Guid riid, out IntPtr ppv);
        void BindToStorage(IntPtr pidl, IntPtr bc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        void CreateViewObject(IntPtr hwnd, ref Guid riid, out IntPtr ppv);
        void GetAttributesOf(uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls, ref uint attrs);
        void GetUIObjectOf(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls, ref Guid riid, IntPtr reserved, out IntPtr ppv);
        void GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr name);
        void SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr pidlOut);
    }

    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr cmd, uint type, IntPtr reserved, IntPtr name, uint max);
    }

    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr cmd, uint type, IntPtr reserved, IntPtr name, uint max);
        [PreserveSig] int HandleMenuMsg(int msg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr cmd, uint type, IntPtr reserved, IntPtr name, uint max);
        [PreserveSig] int HandleMenuMsg(int msg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(int msg, IntPtr wParam, IntPtr lParam, out IntPtr result);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        [MarshalAs(UnmanagedType.LPStr)] public string? lpParameters;
        [MarshalAs(UnmanagedType.LPStr)] public string? lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.LPStr)] public string? lpTitle;
        public IntPtr lpVerbW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpParametersW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpDirectoryW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpTitleW;
        public Native.POINT ptInvoke;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv, out IntPtr pidlLast);

    private const uint CMF_NORMAL = 0, CMF_EXPLORE = 0x4, CMF_CANRENAME = 0x10;
    private const uint CMIC_MASK_UNICODE = 0x4000, CMIC_MASK_PTINVOKE = 0x20000000;
    private const uint FirstShellId = 1, LastShellId = 0x7000, FirstCustomId = 0x7001;

    private IContextMenu2? _menu2;
    private IContextMenu3? _menu3;

    /// <summary>Custom command appended below the shell entries.</summary>
    public sealed record Command(string Text, Action Run);

    /// <summary>Shows the menu for <paramref name="paths"/> (all in the same folder) at screen coordinates.</summary>
    public void Show(IntPtr ownerHwnd, IReadOnlyList<string> paths, int screenX, int screenY, IReadOnlyList<Command?> extra)
    {
        if (paths.Count == 0) return;
        var pidls = new List<IntPtr>();
        IntPtr folderPtr = IntPtr.Zero, menuPtr = IntPtr.Zero, hmenu = IntPtr.Zero;
        HwndSource? source = HwndSource.FromHwnd(ownerHwnd);
        HwndSourceHook hook = MenuMessageHook;
        try
        {
            var children = new IntPtr[paths.Count];
            for (var i = 0; i < paths.Count; i++)
            {
                if (SHParseDisplayName(paths[i], IntPtr.Zero, out var pidl, 0, out _) != 0) return;
                pidls.Add(pidl);
                if (SHBindToParent(pidl, typeof(IShellFolder).GUID, out var parentPtr, out var last) != 0) return;
                children[i] = last; // points into pidl, freed with it
                if (i == 0) folderPtr = parentPtr;
                else Marshal.Release(parentPtr);
            }

            var folder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPtr);
            var iid = typeof(IContextMenu).GUID;
            folder.GetUIObjectOf(ownerHwnd, (uint)children.Length, children, ref iid, IntPtr.Zero, out menuPtr);
            var menu = (IContextMenu)Marshal.GetObjectForIUnknown(menuPtr);
            _menu2 = menu as IContextMenu2;
            _menu3 = menu as IContextMenu3;

            hmenu = Native.CreatePopupMenu();
            menu.QueryContextMenu(hmenu, 0, FirstShellId, LastShellId, CMF_NORMAL | CMF_EXPLORE | CMF_CANRENAME);

            var commands = new Dictionary<uint, Command>();
            var nextId = FirstCustomId;
            if (extra.Count > 0) Native.AppendMenu(hmenu, Native.MF_SEPARATOR, UIntPtr.Zero, null);
            foreach (var cmd in extra)
            {
                if (cmd is null) { Native.AppendMenu(hmenu, Native.MF_SEPARATOR, UIntPtr.Zero, null); continue; }
                commands[nextId] = cmd;
                Native.AppendMenu(hmenu, Native.MF_STRING, (UIntPtr)nextId, cmd.Text);
                nextId++;
            }

            // "Open with" / "Send to" populate lazily via menu messages; forward them to the shell.
            source?.AddHook(hook);
            var chosen = (uint)Native.TrackPopupMenuEx(hmenu, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON, screenX, screenY, ownerHwnd, IntPtr.Zero);
            source?.RemoveHook(hook);

            if (chosen == 0) return;
            if (commands.TryGetValue(chosen, out var custom)) { custom.Run(); return; }

            var info = new CMINVOKECOMMANDINFOEX
            {
                cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE,
                hwnd = ownerHwnd,
                lpVerb = (IntPtr)(chosen - FirstShellId),
                lpVerbW = (IntPtr)(chosen - FirstShellId),
                lpDirectoryW = Path.GetDirectoryName(paths[0]),
                nShow = 1,
                ptInvoke = new Native.POINT { X = screenX, Y = screenY },
            };
            menu.InvokeCommand(ref info);
        }
        catch (COMException) { /* shell extension failure: nothing sensible to show */ }
        catch (ArgumentException) { }
        finally
        {
            source?.RemoveHook(hook);
            _menu2 = null;
            _menu3 = null;
            if (hmenu != IntPtr.Zero) Native.DestroyMenu(hmenu);
            if (menuPtr != IntPtr.Zero) Marshal.Release(menuPtr);
            if (folderPtr != IntPtr.Zero) Marshal.Release(folderPtr);
            foreach (var p in pidls) Marshal.FreeCoTaskMem(p);
        }
    }

    private IntPtr MenuMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is Native.WM_INITMENUPOPUP or Native.WM_DRAWITEM or Native.WM_MEASUREITEM or Native.WM_MENUCHAR)
        {
            if (_menu3 is not null && _menu3.HandleMenuMsg2(msg, wParam, lParam, out var result) == 0)
            {
                handled = true;
                return result;
            }
            if (_menu2 is not null && _menu2.HandleMenuMsg(msg, wParam, lParam) == 0)
            {
                handled = true;
                return IntPtr.Zero;
            }
        }
        return IntPtr.Zero;
    }
}
