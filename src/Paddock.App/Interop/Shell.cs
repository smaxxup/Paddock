using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Paddock.App.Interop;

/// <summary>Shell helpers: display names, icons/thumbnails and launching.</summary>
internal static class Shell
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx, cy; }

    private const int SIIGBF_RESIZETOFIT = 0x0, SIIGBF_BIGGERSIZEOK = 0x1, SIIGBF_ICONONLY = 0x4;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindCtx, [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    private const uint SHGFI_DISPLAYNAME = 0x200;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);

    /// <summary>Name as Explorer shows it (honors "hide extensions", localized folder names, .lnk without suffix).</summary>
    public static string DisplayName(string path)
    {
        var info = new SHFILEINFO();
        if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_DISPLAYNAME) != IntPtr.Zero
            && !string.IsNullOrEmpty(info.szDisplayName))
            return info.szDisplayName;
        return Path.GetFileName(path);
    }

    /// <summary>Icon (or thumbnail when <paramref name="thumbnail"/>) with correct per-pixel alpha.</summary>
    public static BitmapSource? Image(string path, int sizePx, bool thumbnail = false)
    {
        try
        {
            SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
            try
            {
                var size = new SIZE { cx = sizePx, cy = sizePx };
                var flags = thumbnail ? SIIGBF_RESIZETOFIT | SIIGBF_BIGGERSIZEOK : SIIGBF_ICONONLY | SIIGBF_BIGGERSIZEOK;
                if (factory.GetImage(size, flags, out var hbmp) != 0 || hbmp == IntPtr.Zero)
                {
                    // Some handlers refuse ICONONLY; let the shell pick (icon or thumbnail).
                    if (factory.GetImage(size, SIIGBF_RESIZETOFIT, out hbmp) != 0 || hbmp == IntPtr.Zero) return null;
                }
                try { return FromHBitmap(hbmp); }
                finally { Native.DeleteObject(hbmp); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch (COMException) { return null; }
        catch (FileNotFoundException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Imaging.CreateBitmapSourceFromHBitmap drops the alpha channel of 32-bit DIB sections,
    /// which makes icons render on black. Copy the premultiplied pixels ourselves instead.
    /// </summary>
    private static BitmapSource? FromHBitmap(IntPtr hbmp)
    {
        if (Native.GetObject(hbmp, Marshal.SizeOf<Native.BITMAP>(), out var bm) == 0 || bm.bmBits == IntPtr.Zero || bm.bmBitsPixel != 32)
            return System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

        var height = Math.Abs(bm.bmHeight);
        var stride = bm.bmWidthBytes;
        var pixels = new byte[stride * height];
        Marshal.Copy(bm.bmBits, pixels, 0, pixels.Length);
        if (bm.bmHeight > 0) FlipRows(pixels, stride, height); // bottom-up DIB

        // Icons without an alpha channel arrive as 32-bit with alpha = 0 everywhere; they'd be invisible.
        var hasAlpha = false;
        for (var i = 3; i < pixels.Length && !hasAlpha; i += 4) hasAlpha = pixels[i] != 0;
        if (!hasAlpha) for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 0xFF;

        // The shell returns premultiplied or straight alpha depending on the icon handler. In premultiplied data no
        // colour channel can exceed alpha; if one does, the data is straight alpha. Using the wrong format produces
        // bright, frayed edges around every icon.
        var straight = false;
        for (var i = 0; i < pixels.Length && !straight; i += 4)
        {
            var a = pixels[i + 3];
            straight = pixels[i] > a || pixels[i + 1] > a || pixels[i + 2] > a;
        }

        var format = straight ? PixelFormats.Bgra32 : PixelFormats.Pbgra32;
        var source = BitmapSource.Create(bm.bmWidth, height, 96, 96, format, null, pixels, stride);
        source.Freeze();
        return source;
    }

    private static void FlipRows(byte[] pixels, int stride, int height)
    {
        var row = new byte[stride];
        for (int top = 0, bottom = height - 1; top < bottom; top++, bottom--)
        {
            Buffer.BlockCopy(pixels, top * stride, row, 0, stride);
            Buffer.BlockCopy(pixels, bottom * stride, pixels, top * stride, stride);
            Buffer.BlockCopy(row, 0, pixels, bottom * stride, stride);
        }
    }

    public static void Open(string path, string? verb = null)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
            {
                UseShellExecute = true,
                Verb = verb ?? "",
                ErrorDialog = true, // Windows' own message, e.g. for a shortcut whose target is gone
                WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            const int Cancelled = 1223; // the user said no (UAC prompt, "Open with")
            if (ex.NativeErrorCode != Cancelled) Infrastructure.Log.Warn(L.T($"{path} lässt sich nicht öffnen: {ex.Message}", $"Cannot open {path}: {ex.Message}"));
        }
    }

    public static void RevealInExplorer(string path) =>
        System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
}
