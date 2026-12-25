using System.Globalization;
using System.Xml.Linq;
using Paddock.Core.Layout;
using Paddock.Core.Model;

namespace Paddock.Core.Import;

/// <summary>One box as the other organizer stores it. Rectangles are in physical pixels of the virtual screen.</summary>
public sealed record OrganizerBox(int Id, string Title, PixelRect Rect, PixelRect MonitorRect, string? FolderPath);

/// <summary>A desktop item and the box it sits in, with its position inside the box (for the order).</summary>
public sealed record OrganizerIcon(string Path, int BoxId, int X, int Y);

public sealed record OrganizerLayout(IReadOnlyList<OrganizerBox> Boxes, IReadOnlyList<OrganizerIcon> Icons);

/// <summary>A paddock created from a box, with its rectangle on the current monitors.</summary>
public sealed record ImportedPaddock(PaddockConfig Config, PixelRect Rect, int SkippedItems);

/// <summary>
/// Reads the layout of another desktop organizer: its lists of groups and icons from the registry, or the same data in its
/// snapshot files (*.xml).
/// </summary>
/// <remarks>
/// A box is "id|x|y|width|height|?|title|monitor|monX|monY|monW|monH|…|folder|…|guid|…" where a backtick stands for a
/// space and text fields end in "` ". An icon is keyed by its path: "boxId|absX|absY|x|y|…" (x/y inside the box).
/// Shell objects such as the recycle bin ("::{CLSID}") are not desktop files and are left out.
/// </remarks>
public static class OrganizerImport
{
    public static OrganizerBox? ParseBox(string value)
    {
        var f = value.Split('|');
        if (f.Length < 17) return null;
        if (!TryInts(f, [0, 1, 2, 3, 4, 8, 9, 10, 11], out var n)) return null;
        var title = Text(f[6]).Replace("$DEFAULT$", "", StringComparison.Ordinal).Trim();
        var folder = Text(f[16]);
        return new OrganizerBox(n[0], title.Length > 0 ? title : "Paddock",
            new PixelRect(n[1], n[2], Math.Max(1, n[3]), Math.Max(1, n[4])),
            new PixelRect(n[5], n[6], Math.Max(1, n[7]), Math.Max(1, n[8])),
            folder.Length > 0 ? folder : null);
    }

    public static OrganizerIcon? ParseIcon(string path, string value)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith("::", StringComparison.Ordinal)) return null;
        var f = value.Split('|');
        if (f.Length < 5 || !TryInts(f, [0, 3, 4], out var n) || n[0] < 0) return null;
        return new OrganizerIcon(path, n[0], n[1], n[2]);
    }

    public static OrganizerLayout Parse(IEnumerable<string> boxValues, IEnumerable<KeyValuePair<string, string>> iconValues) =>
        new(boxValues.Select(ParseBox).OfType<OrganizerBox>().ToList(),
            iconValues.Select(i => ParseIcon(i.Key, i.Value)).OfType<OrganizerIcon>().ToList());

    /// <summary>A snapshot file (&lt;SnapshotInfo&gt; with &lt;Groups&gt; and &lt;Icons&gt;).</summary>
    public static OrganizerLayout ParseSnapshot(string xml)
    {
        var doc = XDocument.Parse(xml);
        IEnumerable<string[]> Pairs(string section) =>
            doc.Root?.Element(section)?.Elements("ArrayOfString").Select(a => a.Elements("string").Select(s => s.Value).ToArray()) ?? [];
        return Parse(
            Pairs("Groups").Where(p => p.Length >= 2).Select(p => p[1]),
            Pairs("Icons").Where(p => p.Length >= 2).Select(p => KeyValuePair.Create(p[0], p[1])));
    }

    /// <summary>
    /// Paddocks for the selected boxes. Items keep their order (row by row); <paramref name="itemExists"/> drops
    /// shortcuts that were deleted since. With a different monitor setup the rectangle is scaled to the matching monitor.
    /// </summary>
    public static List<ImportedPaddock> ToPaddocks(OrganizerLayout layout, IEnumerable<int> boxIds, IReadOnlyList<MonitorInfo> monitors, Func<string, bool> itemExists)
    {
        var wanted = boxIds.ToHashSet();
        var result = new List<ImportedPaddock>();
        foreach (var box in layout.Boxes.Where(f => wanted.Contains(f.Id)))
        {
            var config = new PaddockConfig { Title = box.Title };
            var skipped = 0;
            if (box.FolderPath is { } folder)
            {
                config.Kind = PaddockKind.Folder; // a folder paddock shows the folder itself, no own items
                // The stored path is from when the box was made; a token follows the folder if it was moved since.
                config.FolderPath = PathExpander.Tokenize(folder);
            }
            else
            {
                foreach (var icon in layout.Icons.Where(i => i.BoxId == box.Id).OrderBy(i => i.Y).ThenBy(i => i.X))
                {
                    if (itemExists(icon.Path) && !config.Items.Contains(icon.Path, StringComparer.OrdinalIgnoreCase)) config.Items.Add(icon.Path);
                    else skipped++;
                }
            }
            result.Add(new ImportedPaddock(config, MapRect(box, monitors), skipped));
        }
        return result;
    }

    public static int ItemCount(OrganizerLayout layout, OrganizerBox box) =>
        box.FolderPath is null ? layout.Icons.Count(i => i.BoxId == box.Id) : 0;

    /// <summary>Same monitor as when it was saved → same pixels; otherwise the same relative spot on the closest monitor.</summary>
    public static PixelRect MapRect(OrganizerBox box, IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Any(m => m.Bounds == box.MonitorRect)) return box.Rect;
        var source = box.MonitorRect;
        var target = monitors.FirstOrDefault(m => m.Bounds.X == source.X && m.Bounds.Y == source.Y)
                     ?? monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        var b = target.Bounds;
        double sx = b.Width / (double)source.Width, sy = b.Height / (double)source.Height;
        return new PixelRect(
            b.X + (int)Math.Round((box.Rect.X - source.X) * sx),
            b.Y + (int)Math.Round((box.Rect.Y - source.Y) * sy),
            (int)Math.Round(box.Rect.Width * sx),
            (int)Math.Round(box.Rect.Height * sy));
    }

    /// <summary>
    /// The other organizer can lay the title over the icons and hide labels, so its boxes are flatter than a paddock needs.
    /// Grows the height until all items fit with labels (never shrinks; at most 60 % of the monitor height, then it scrolls).
    /// </summary>
    public static PixelRect FitHeight(PixelRect rect, int itemCount, int iconSizeDip, double dpiScale, int monitorHeight)
    {
        const double title = 30, padding = 10, scrollBar = 18;
        double tileWidth = Math.Max(68, iconSizeDip + 32) + 4, tileHeight = iconSizeDip + 54;
        var widthDip = rect.Width / dpiScale;
        var columns = Math.Max(1, (int)((widthDip - padding - scrollBar) / tileWidth));
        var rows = Math.Max(1, (int)Math.Ceiling(itemCount / (double)columns));
        var needed = (int)Math.Ceiling((title + padding + rows * tileHeight) * dpiScale);
        var limit = (int)(monitorHeight * 0.6);
        return rect.Height >= needed ? rect : rect with { Height = Math.Max(rect.Height, Math.Min(needed, limit)) };
    }

    /// <summary>
    /// After <see cref="FitHeight"/> a box can reach into the one below it; boxes further down move down by the overlap,
    /// top to bottom, so stacked columns stay stacked.
    /// </summary>
    public static PixelRect[] Separate(IReadOnlyList<PixelRect> rects, int gap)
    {
        var result = rects.ToArray();
        var order = Enumerable.Range(0, result.Length).OrderBy(i => result[i].Y).ToList();
        for (var a = 0; a < order.Count; a++)
        {
            for (var b = a + 1; b < order.Count; b++)
            {
                var upper = result[order[a]];
                var lower = result[order[b]];
                var sideBySide = lower.X >= upper.Right || lower.Right <= upper.X;
                if (sideBySide || lower.Y < upper.Y || lower.Y >= upper.Bottom + gap) continue;
                result[order[b]] = lower with { Y = upper.Bottom + gap };
            }
        }
        return result;
    }

    private static string Text(string field) => field.Replace('`', ' ').Trim();

    private static bool TryInts(string[] fields, int[] indexes, out int[] values)
    {
        values = new int[indexes.Length];
        for (var i = 0; i < indexes.Length; i++)
            if (indexes[i] >= fields.Length || !int.TryParse(fields[indexes[i]].Trim('`', ' '), NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]))
                return false;
        return true;
    }
}
