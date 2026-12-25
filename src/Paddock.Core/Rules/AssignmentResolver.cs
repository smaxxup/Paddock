using Paddock.Core.Model;

namespace Paddock.Core.Rules;

/// <summary>
/// Decides which Items-paddock shows which desktop item.
/// Priority: explicit manual assignment &gt; first matching AssignToPaddock rule &gt; catch-all paddock.
/// </summary>
public static class AssignmentResolver
{
    public static Dictionary<string, List<DesktopItem>> Resolve(
        IReadOnlyList<DesktopItem> items,
        IReadOnlyList<PaddockConfig> paddocks,
        IReadOnlyList<RuleConfig> rules,
        DateTime nowUtc)
    {
        var itemPaddocks = paddocks.Where(f => f.Kind == PaddockKind.Items).ToList();
        var result = itemPaddocks.ToDictionary(f => f.Id, _ => new List<DesktopItem>());
        var catchAll = itemPaddocks.FirstOrDefault(f => f.IsCatchAll);

        // Explicit assignments; if a path is listed in several paddocks the first paddock wins.
        var explicitOwner = new Dictionary<string, string>(DesktopItem.PathComparer);
        foreach (var paddock in itemPaddocks)
            foreach (var path in paddock.Items)
                explicitOwner.TryAdd(path, paddock.Id);

        foreach (var item in items)
        {
            string? owner = null;
            if (explicitOwner.TryGetValue(item.Path, out var manual)) owner = manual;
            else
            {
                var rule = RuleEngine.FirstAssignRule(rules, item, nowUtc);
                if (rule is not null && result.ContainsKey(rule.TargetPaddockId!)) owner = rule.TargetPaddockId;
            }
            owner ??= catchAll?.Id;
            if (owner is not null) result[owner].Add(item);
        }

        foreach (var paddock in itemPaddocks)
            result[paddock.Id] = Sort(result[paddock.Id], paddock);
        return result;
    }

    public static List<DesktopItem> Sort(List<DesktopItem> items, PaddockConfig paddock)
    {
        switch (paddock.Sort)
        {
            case SortMode.Name:
                return [.. items.OrderBy(i => i.Kind != ItemKind.Folder).ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
            case SortMode.Type:
                return [.. items.OrderBy(i => i.Kind).ThenBy(i => i.Extension).ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
            case SortMode.Modified:
                return [.. items.OrderByDescending(i => i.ModifiedUtc)];
            default:
                // Manual: explicit order first, everything else (rule/catch-all) alphabetically behind it.
                var order = new Dictionary<string, int>(DesktopItem.PathComparer);
                for (var i = 0; i < paddock.Items.Count; i++) order.TryAdd(paddock.Items[i], i);
                return [.. items
                    .OrderBy(i => order.TryGetValue(i.Path, out var idx) ? idx : int.MaxValue)
                    .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        }
    }

    /// <summary>Moves an item explicitly into a paddock, optionally before another item (manual ordering).</summary>
    public static void AssignExplicit(IList<PaddockConfig> paddocks, string itemPath, string targetPaddockId, string? beforePath = null)
    {
        foreach (var f in paddocks)
            f.Items.RemoveAll(p => DesktopItem.PathComparer.Equals(p, itemPath));

        var target = paddocks.First(f => f.Id == targetPaddockId);
        var index = beforePath is null ? -1 : target.Items.FindIndex(p => DesktopItem.PathComparer.Equals(p, beforePath));
        if (index < 0) target.Items.Add(itemPath);
        else target.Items.Insert(index, itemPath);
    }

    /// <summary>Drops explicit entries for files that no longer exist so the config doesn't grow forever.</summary>
    /// <param name="readFolders">
    /// Folders whose contents are known. Entries in any other folder stay: a desktop on a network share or a drive that
    /// is not connected right now would otherwise look like "all files deleted" and lose its whole arrangement.
    /// </param>
    public static int PruneMissing(IEnumerable<PaddockConfig> paddocks, ISet<string> existingPaths, IEnumerable<string> readFolders)
    {
        var known = readFolders.Select(Path.TrimEndingDirectorySeparator).ToHashSet(DesktopItem.PathComparer);
        var removed = 0;
        foreach (var f in paddocks.Where(f => f.Kind == PaddockKind.Items))
            removed += f.Items.RemoveAll(p => !existingPaths.Contains(p) && Path.GetDirectoryName(p) is { } folder && known.Contains(folder));
        return removed;
    }
}
