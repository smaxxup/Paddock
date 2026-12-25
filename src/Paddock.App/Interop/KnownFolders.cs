using System.Runtime.InteropServices;
using Paddock.Core;

namespace Paddock.App.Interop;

/// <summary>Registers the real locations of user folders as {Token}s (they may be redirected to other drives).</summary>
internal static class KnownFolders
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    private static readonly (string Token, Guid Id)[] Folders =
    [
        ("Downloads", new Guid("374DE290-123F-4565-9164-39C4925E467B")),
        ("Desktop", new Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641")),
        ("Documents", new Guid("FDD39AD0-238F-46AF-ADB4-6C85480369C7")),
        ("Pictures", new Guid("33E28130-4E1E-4676-835A-98395C3BC3BB")),
        ("Music", new Guid("4BD8D571-6D19-48D3-BE97-422220080E43")),
        ("Videos", new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC")),
        ("Screenshots", new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F")),
    ];

    public static void RegisterAll()
    {
        foreach (var (token, id) in Folders)
        {
            if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var ptr) != 0) continue;
            try { PathExpander.Register(token, Marshal.PtrToStringUni(ptr) ?? ""); }
            finally { Marshal.FreeCoTaskMem(ptr); }
        }
    }
}
