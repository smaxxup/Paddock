namespace Paddock.Core.Model;

public enum ItemKind { File, Folder, Shortcut }

/// <summary>A file system entry shown in a paddock. Facts only; no UI state.</summary>
public sealed record DesktopItem(
    string Path,
    string DisplayName,
    ItemKind Kind,
    long SizeBytes,
    DateTime ModifiedUtc,
    DateTime CreatedUtc)
{
    public string Extension => Kind == ItemKind.Folder ? "" : System.IO.Path.GetExtension(Path).ToLowerInvariant();

    public string FileName => System.IO.Path.GetFileName(Path);

    public static ItemKind KindOf(string path, bool isDirectory)
    {
        if (isDirectory) return ItemKind.Folder;
        var ext = System.IO.Path.GetExtension(path);
        return ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase)
            ? ItemKind.Shortcut
            : ItemKind.File;
    }

    public static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;
}
