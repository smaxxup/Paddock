using System.Globalization;
using Paddock.Core.Model;

namespace Paddock.Core.Layout;

/// <summary>Integer rectangle in physical screen pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Contains(int px, int py) => px >= X && px < Right && py >= Y && py < Bottom;
    public int CenterX => X + Width / 2;
    public int CenterY => Y + Height / 2;
}

public sealed record MonitorInfo(string DeviceName, PixelRect Bounds, PixelRect WorkArea, double DpiScale, bool IsPrimary);

public static class MonitorSignature
{
    /// <summary>Stable key for a monitor arrangement: device, resolution, position and scale of every monitor.</summary>
    public static string Compute(IEnumerable<MonitorInfo> monitors) =>
        string.Join(";", monitors
            .OrderBy(m => m.DeviceName, StringComparer.OrdinalIgnoreCase)
            .Select(m => string.Create(CultureInfo.InvariantCulture,
                $"{m.DeviceName}={m.Bounds.Width}x{m.Bounds.Height}@{m.Bounds.X},{m.Bounds.Y}*{m.DpiScale:0.##}")));

    public static string Describe(IReadOnlyCollection<MonitorInfo> monitors) =>
        monitors.Count == 1
            ? $"1 Monitor ({monitors.First().Bounds.Width}x{monitors.First().Bounds.Height})"
            : L.T($"{monitors.Count} Monitore", $"{monitors.Count} monitors");
}

public static class LayoutResolver
{
    public const int MinWidth = 120, MinHeight = 60;

    /// <summary>
    /// Returns pixel rectangles for every paddock for the current monitor setup.
    /// Exact profile first, otherwise the most similar profile (most shared monitors, then most recent),
    /// otherwise the paddock's default placement. Placements are relative, so resolution changes scale naturally.
    /// </summary>
    public static Dictionary<string, PixelRect> Resolve(AppConfig config, IReadOnlyList<MonitorInfo> monitors, out string signature)
    {
        var current = MonitorSignature.Compute(monitors);
        signature = current;
        config.LayoutProfiles.TryGetValue(current, out var exact);
        var fallbacks = config.LayoutProfiles
            .Where(p => p.Key != current)
            .OrderByDescending(p => SharedMonitors(p.Key, monitors))
            .ThenByDescending(p => p.Value.LastUsedUtc)
            .Select(p => p.Value)
            .ToList();

        var result = new Dictionary<string, PixelRect>();
        var index = 0;
        foreach (var paddock in config.Paddocks)
        {
            PaddockPlacement? placement = null;
            if (exact?.Placements.TryGetValue(paddock.Id, out var p) == true) placement = p;
            placement ??= fallbacks.Select(f => f.Placements.GetValueOrDefault(paddock.Id)).FirstOrDefault(x => x is not null);
            placement ??= paddock.DefaultPlacement ?? Cascade(index);
            result[paddock.Id] = ToPixels(placement, monitors);
            index++;
        }
        return result;
    }

    public static PixelRect ToPixels(PaddockPlacement placement, IReadOnlyList<MonitorInfo> monitors)
    {
        var monitor = monitors.FirstOrDefault(m => m.DeviceName.Equals(placement.Monitor, StringComparison.OrdinalIgnoreCase))
                      ?? monitors.FirstOrDefault(m => m.IsPrimary)
                      ?? monitors[0];
        var wa = monitor.WorkArea;
        var rect = new PixelRect(
            wa.X + (int)Math.Round(placement.X * wa.Width),
            wa.Y + (int)Math.Round(placement.Y * wa.Height),
            (int)Math.Round(placement.Width * wa.Width),
            (int)Math.Round(placement.Height * wa.Height));
        return ClampInto(rect, wa, monitor.DpiScale);
    }

    /// <summary>Converts a pixel rectangle back into a placement relative to the monitor containing its center.</summary>
    public static PaddockPlacement FromPixels(PixelRect rect, IReadOnlyList<MonitorInfo> monitors)
    {
        var monitor = MonitorAt(rect.CenterX, rect.CenterY, monitors);
        var wa = monitor.WorkArea;
        return new PaddockPlacement(
            monitor.DeviceName,
            (rect.X - wa.X) / (double)wa.Width,
            (rect.Y - wa.Y) / (double)wa.Height,
            rect.Width / (double)wa.Width,
            rect.Height / (double)wa.Height);
    }

    public static MonitorInfo MonitorAt(int x, int y, IReadOnlyList<MonitorInfo> monitors) =>
        monitors.FirstOrDefault(m => m.Bounds.Contains(x, y))
        ?? monitors.MinBy(m => Distance(m.Bounds, x, y))!;

    public static void Store(AppConfig config, string signature, string paddockId, PaddockPlacement placement, string profileName)
    {
        if (!config.LayoutProfiles.TryGetValue(signature, out var profile))
            config.LayoutProfiles[signature] = profile = new LayoutProfile { Name = profileName };
        profile.Placements[paddockId] = placement;
        profile.LastUsedUtc = DateTime.UtcNow;
    }

    /// <summary>Keeps a rectangle fully on its monitor's work area and at least the minimum size.</summary>
    public static PixelRect ClampInto(PixelRect rect, PixelRect area, double dpiScale = 1)
    {
        var minW = (int)(MinWidth * dpiScale);
        var minH = (int)(MinHeight * dpiScale);
        var w = Math.Clamp(rect.Width, Math.Min(minW, area.Width), area.Width);
        var h = Math.Clamp(rect.Height, Math.Min(minH, area.Height), area.Height);
        var x = Math.Clamp(rect.X, area.X, area.Right - w);
        var y = Math.Clamp(rect.Y, area.Y, area.Bottom - h);
        return new PixelRect(x, y, w, h);
    }

    /// <summary>Like <see cref="ClampInto"/> for a paddock being resized: its top-left corner stays where it is.</summary>
    public static PixelRect ClampResize(PixelRect rect, PixelRect area, double dpiScale = 1) => rect with
    {
        Width = Math.Max(Math.Min(rect.Width, area.Right - rect.X), Math.Min(rect.Width, (int)(MinWidth * dpiScale))),
        Height = Math.Max(Math.Min(rect.Height, area.Bottom - rect.Y), Math.Min(rect.Height, (int)(MinHeight * dpiScale))),
    };

    /// <summary>
    /// Gives a paddock the height its content needs. It grows downwards only, up to the next paddock below it or the end
    /// of <paramref name="area"/>; what does not fit then scrolls.
    /// </summary>
    public static PixelRect FitHeight(PixelRect rect, int height, IEnumerable<PixelRect> others, PixelRect area, int gap = 0, double dpiScale = 1)
    {
        var min = (int)(MinHeight * dpiScale);
        var bottom = others
            .Where(o => o.X < rect.Right && o.Right > rect.X && o.Y >= rect.Y + min)
            .Select(o => o.Y - gap)
            .Append(area.Bottom).Min();
        return rect with { Height = Math.Clamp(height, min, Math.Max(min, bottom - rect.Y)) };
    }

    /// <summary>The area minus a margin on all sides; a margin that would eat the area is limited to a quarter of it.</summary>
    public static PixelRect Inset(PixelRect area, int margin)
    {
        var m = Math.Clamp(margin, 0, Math.Min(area.Width, area.Height) / 4);
        return new PixelRect(area.X + m, area.Y + m, area.Width - 2 * m, area.Height - 2 * m);
    }

    /// <summary>
    /// Snaps each edge of a rectangle on its own (for resizing): to edges of other paddocks, <paramref name="gap"/>
    /// away from them when side by side, to the sides of <paramref name="area"/>, else to the grid.
    /// </summary>
    public static PixelRect Snap(PixelRect rect, IEnumerable<PixelRect> others, int grid, int threshold, int gap = 0, PixelRect? area = null)
    {
        var lines = SnapLines.For(others, gap, area);
        int Edge(int v, List<int> edges) => Nearest(v, edges, threshold) ?? ToGrid(v, grid);

        var x = Edge(rect.X, lines.Left);
        var y = Edge(rect.Y, lines.Top);
        var right = Edge(rect.Right, lines.Right);
        var bottom = Edge(rect.Bottom, lines.Bottom);
        return new PixelRect(x, y, Math.Max(right - x, 1), Math.Max(bottom - y, 1));
    }

    /// <summary>Same lines as <see cref="Snap"/>, for moving: the size stays and the nearest of both edges decides.</summary>
    public static PixelRect SnapPosition(PixelRect rect, IEnumerable<PixelRect> others, int grid, int threshold, int gap = 0, PixelRect? area = null)
    {
        var lines = SnapLines.For(others, gap, area);
        int Start(int start, int size, List<int> leading, List<int> trailing)
        {
            var lead = Nearest(start, leading, threshold);
            var trail = Nearest(start + size, trailing, threshold);
            if (lead is null && trail is null) return ToGrid(start, grid);
            if (trail is null) return lead!.Value;
            if (lead is null || Math.Abs(trail.Value - (start + size)) < Math.Abs(lead.Value - start)) return trail.Value - size;
            return lead.Value;
        }

        return rect with { X = Start(rect.X, rect.Width, lines.Left, lines.Right), Y = Start(rect.Y, rect.Height, lines.Top, lines.Bottom) };
    }

    /// <summary>Where each side of a rectangle can snap to. A left edge sits right of a neighbour, a right edge left of one.</summary>
    private sealed record SnapLines(List<int> Left, List<int> Right, List<int> Top, List<int> Bottom)
    {
        public static SnapLines For(IEnumerable<PixelRect> others, int gap, PixelRect? area)
        {
            var lines = new SnapLines([], [], [], []);
            foreach (var o in others)
            {
                lines.Left.AddRange([o.X, o.Right + gap]);
                lines.Right.AddRange([o.Right, o.X - gap]);
                lines.Top.AddRange([o.Y, o.Bottom + gap]);
                lines.Bottom.AddRange([o.Bottom, o.Y - gap]);
            }
            if (area is { } a)
            {
                lines.Left.Add(a.X);
                lines.Right.Add(a.Right);
                lines.Top.Add(a.Y);
                lines.Bottom.Add(a.Bottom);
            }
            return lines;
        }
    }

    private static int? Nearest(int value, List<int> edges, int threshold)
    {
        int? best = null;
        var bestDistance = int.MaxValue;
        foreach (var e in edges)
        {
            var d = Math.Abs(e - value);
            if (d <= threshold && d < bestDistance) (best, bestDistance) = (e, d);
        }
        return best;
    }

    private static int ToGrid(int value, int grid) => grid > 1 ? (int)Math.Round(value / (double)grid) * grid : value;

    private static PaddockPlacement Cascade(int index) =>
        new("", 0.02 + 0.03 * (index % 8), 0.03 + 0.04 * (index % 8), 0.22, 0.28);

    private static int SharedMonitors(string signature, IReadOnlyList<MonitorInfo> monitors) =>
        signature.Split(';').Count(part => monitors.Any(m => part.StartsWith(m.DeviceName + "=", StringComparison.OrdinalIgnoreCase)));

    private static double Distance(PixelRect r, int x, int y)
    {
        var dx = Math.Max(Math.Max(r.X - x, 0), x - r.Right);
        var dy = Math.Max(Math.Max(r.Y - y, 0), y - r.Bottom);
        return Math.Sqrt(dx * (double)dx + dy * (double)dy);
    }
}
