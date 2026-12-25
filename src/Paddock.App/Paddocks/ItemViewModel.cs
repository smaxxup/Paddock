using System.Windows.Media.Imaging;
using Paddock.App.Infrastructure;
using Paddock.Core.Model;

namespace Paddock.App.Paddocks;

public sealed class ItemViewModel : Observable
{
    private BitmapSource? _icon;
    private bool _iconRequested;
    private readonly int _iconSize;

    public DesktopItem Item { get; }
    public int IconPixelSize => _iconSize;
    public string Path => Item.Path;
    public string Name => Item.DisplayName;
    public string SizeText => Item.Kind == ItemKind.Folder ? "" : FormatSize(Item.SizeBytes);
    public string ModifiedText => Item.ModifiedUtc.ToLocalTime().ToString("d");
    public string ToolTip => Item.Kind == ItemKind.Folder ? Item.Path : $"{Item.Path}\n{FormatSize(Item.SizeBytes)} · {Item.ModifiedUtc.ToLocalTime():g}";

    public ItemViewModel(DesktopItem item, int iconSize)
    {
        Item = item;
        _iconSize = iconSize;
    }

    /// <summary>Requested on first binding access so off-screen/collapsed paddocks cost nothing.</summary>
    public BitmapSource? Icon
    {
        get
        {
            if (!_iconRequested)
            {
                _iconRequested = true;
                IconCache.Request(Item.Path, _iconSize, Item.ModifiedUtc, img => { _icon = img; Raise(nameof(Icon)); });
            }
            return _icon;
        }
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024d:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024d / 1024:0.#} MB",
        _ => $"{bytes / 1024d / 1024 / 1024:0.##} GB",
    };
}
