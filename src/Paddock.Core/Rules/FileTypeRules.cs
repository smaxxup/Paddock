using Paddock.Core.Model;

namespace Paddock.Core.Rules;

/// <summary>A named set of file types offered for selection.</summary>
public sealed record FileTypeGroup(string Name, params string[] Types);

/// <summary>
/// "These file types belong into this paddock": reads and writes ordinary AssignToPaddock rules, so the selection dialog
/// and hand-written rules share one mechanism. A type is an extension (".pdf") or the kind
/// <see cref="Shortcut"/> / <see cref="Folder"/>. Rules with other conditions (name, age, ...) are never touched.
/// </summary>
public static class FileTypeRules
{
    public const string Shortcut = nameof(ItemKind.Shortcut);
    public const string Folder = nameof(ItemKind.Folder);

    public static IReadOnlyList<FileTypeGroup> Groups =>
    [
        new(L.T("Verknüpfungen (Programme, Webseiten)", "Shortcuts (programs, websites)"), Shortcut),
        new(L.T("Ordner", "Folders"), Folder),
        new("PDF", ".pdf"),
        new(L.T("Textdokumente", "Text documents"), ".doc", ".docx", ".odt", ".rtf", ".txt", ".md"),
        new(L.T("Tabellen", "Spreadsheets"), ".xls", ".xlsx", ".xlsm", ".ods", ".csv"),
        new(L.T("Präsentationen", "Presentations"), ".ppt", ".pptx", ".odp"),
        new(L.T("Bilder", "Images"), ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".svg", ".heic", ".tif", ".tiff", ".psd"),
        new("Videos", ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v"),
        new(L.T("Musik und Audio", "Music and audio"), ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac", ".wma"),
        new(L.T("Archive", "Archives"), ".zip", ".rar", ".7z", ".tar", ".gz", ".iso"),
        new(L.T("Programme und Installationsdateien", "Programs and installers"), ".exe", ".msi", ".msix", ".appinstaller"),
        new(L.T("3D-Druck", "3D printing"), ".stl", ".3mf", ".step", ".stp", ".obj", ".gcode", ".bgcode"),
        new(L.T("Code und Skripte", "Code and scripts"), ".ps1", ".bat", ".cmd", ".py", ".js", ".ts", ".cs", ".json", ".xml", ".yml", ".yaml", ".html", ".css", ".sql", ".sh"),
    ];

    /// <summary>Types that go into this paddock.</summary>
    public static HashSet<string> Selected(IEnumerable<RuleConfig> rules, string paddockId) =>
        rules.Where(r => r.TargetPaddockId == paddockId).SelectMany(r => TypesOf(r) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Types that currently go into another paddock, with that paddock's id.</summary>
    public static Dictionary<string, string> TakenByOthers(IEnumerable<RuleConfig> rules, string paddockId)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules.Where(r => r.TargetPaddockId != paddockId))
            foreach (var type in TypesOf(rule) ?? [])
                result.TryAdd(type, rule.TargetPaddockId!);
        return result;
    }

    /// <summary>Does the paddock have active rules this class can't express (name, age, size, ...)?</summary>
    public static bool HasOtherRules(IEnumerable<RuleConfig> rules, string paddockId) =>
        rules.Any(r => r.Enabled && r.Action == RuleAction.AssignToPaddock && r.TargetPaddockId == paddockId && TypesOf(r) is null);

    /// <summary>
    /// Makes exactly these types go into the paddock. The first matching rule wins, so types are taken away from other
    /// paddocks; otherwise a choice could silently have no effect.
    /// </summary>
    /// <returns>True if the rules changed.</returns>
    public static bool Apply(List<RuleConfig> rules, PaddockConfig paddock, IEnumerable<string> types)
    {
        var wanted = types.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = false;

        foreach (var rule in rules.Where(r => r.TargetPaddockId != paddock.Id).ToList())
        {
            if (TypesOf(rule) is not { } theirs || !theirs.Any(wanted.Contains)) continue;
            SetTypes(rules, rule, theirs.Where(t => !wanted.Contains(t)));
            changed = true;
        }

        if (Selected(rules, paddock.Id).SetEquals(wanted)) return changed;

        var own = rules.Where(r => r.TargetPaddockId == paddock.Id && TypesOf(r) is not null).ToList();
        foreach (var extra in own.Skip(1)) rules.Remove(extra);
        var target = own.FirstOrDefault();
        if (target is null) rules.Add(target = new RuleConfig { Name = L.T($"Dateitypen → {paddock.Title}", $"File types → {paddock.Title}"), TargetPaddockId = paddock.Id });
        SetTypes(rules, target, wanted);
        return true;
    }

    /// <summary>Reads typed extensions: "stl; *.3MF .gcode" → .stl, .3mf, .gcode.</summary>
    public static List<string> ParseExtensions(string? text) =>
        [.. (text ?? "").Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            // Only the last part counts as the extension of a file: "tar.gz" → ".gz".
            .Select(t => "." + t[(t.LastIndexOf('.') + 1)..].Trim('*').ToLowerInvariant())
            .Where(e => e.Length > 1 && e.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            .Distinct()];

    /// <summary>The types of a rule that consists of nothing but types; null for every other rule.</summary>
    private static List<string>? TypesOf(RuleConfig rule)
    {
        if (!rule.Enabled || rule.Action != RuleAction.AssignToPaddock || rule.TargetPaddockId is null || rule.Conditions.Count == 0) return null;
        if (rule.Match == MatchMode.All && rule.Conditions.Count > 1) return null;

        var types = new List<string>();
        foreach (var c in rule.Conditions)
        {
            if (c.Op is not (ConditionOp.In or ConditionOp.Equals)) return null;
            var values = c.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (c.Op == ConditionOp.Equals && values.Length != 1) return null;
            switch (c.Field)
            {
                case ConditionField.Extension:
                    types.AddRange(values.Select(v => (v.StartsWith('.') ? v : "." + v).ToLowerInvariant()));
                    break;
                case ConditionField.Kind:
                    foreach (var v in values)
                    {
                        if (v.Equals(Shortcut, StringComparison.OrdinalIgnoreCase)) types.Add(Shortcut);
                        else if (v.Equals(Folder, StringComparison.OrdinalIgnoreCase)) types.Add(Folder);
                        else return null; // "File" means every file: not a type
                    }
                    break;
                default:
                    return null;
            }
        }
        return types;
    }

    private static void SetTypes(List<RuleConfig> rules, RuleConfig rule, IEnumerable<string> types)
    {
        var all = types.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var kinds = all.Where(t => !t.StartsWith('.')).ToList();
        var extensions = all.Where(t => t.StartsWith('.')).ToList();
        if (all.Count == 0) { rules.Remove(rule); return; }

        rule.Match = MatchMode.Any;
        rule.Conditions = [];
        if (kinds.Count > 0) rule.Conditions.Add(new(ConditionField.Kind, ConditionOp.In, string.Join(',', kinds)));
        if (extensions.Count > 0) rule.Conditions.Add(new(ConditionField.Extension, ConditionOp.In, string.Join(',', extensions)));
    }
}
