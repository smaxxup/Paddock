using System.Collections.Specialized;
using System.Windows;

namespace Paddock.App.Infrastructure;

/// <summary>
/// File copy/cut/paste compatible with Explorer: a file drop list plus "Preferred DropEffect"
/// (5 = copy, 2 = move), so Ctrl+X in a paddock and Ctrl+V in Explorer moves the file, and vice versa.
/// </summary>
internal static class FileClipboard
{
    private const string DropEffect = "Preferred DropEffect";

    public sealed record Content(IReadOnlyList<string> Paths, bool Cut);

    public static void Put(IEnumerable<string> paths, bool cut)
    {
        var list = new StringCollection();
        list.AddRange(paths.ToArray());
        var data = new DataObject();
        data.SetFileDropList(list);
        data.SetData(DropEffect, new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
        Clipboard.SetDataObject(data, copy: true);
    }

    public static Content? Get()
    {
        try
        {
            if (!Clipboard.ContainsFileDropList()) return null;
            var paths = Clipboard.GetFileDropList().Cast<string>().ToList();
            var cut = Clipboard.GetData(DropEffect) is MemoryStream ms && ms.Length >= 4 && (BitConverter.ToInt32(ms.ToArray(), 0) & 2) != 0;
            return paths.Count == 0 ? null : new Content(paths, cut);
        }
        catch (System.Runtime.InteropServices.COMException) { return null; } // clipboard busy
    }
}
