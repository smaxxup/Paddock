using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Paddock.Core.Model;

namespace Paddock.Core.Config;

/// <summary>
/// Loads and saves config.json. Writes are atomic (temp file + replace) and the previous
/// version is kept as a timestamped backup, so a crash mid-write never loses the layout.
/// </summary>
public sealed class ConfigStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public string ConfigPath { get; }
    public string BackupDirectory { get; }

    /// <summary>Raw text of the last write, used to ignore our own file-change notifications.</summary>
    public string? LastWrittenJson { get; private set; }

    public ConfigStore(string directory)
    {
        Directory.CreateDirectory(directory);
        ConfigPath = Path.Combine(directory, "config.json");
        BackupDirectory = Path.Combine(directory, "backups");
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Paddock");

    /// <summary>Loads the config; falls back to the newest readable backup, then to defaults.</summary>
    /// <exception cref="NewerConfigException">Written by a newer Paddock. Nothing on disk was changed.</exception>
    public AppConfig Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(ConfigPath))
        {
            var fresh = DefaultConfig.Create();
            Save(fresh, backupPrevious: false);
            return fresh;
        }

        try
        {
            return Parse(File.ReadAllText(ConfigPath));
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidDataException)
        {
            var recovered = NewestReadableBackup(out var timestamp); // before anything is written: may throw NewerConfigException
            var broken = ConfigPath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".broken";
            File.Copy(ConfigPath, broken, overwrite: true);
            warning = recovered is not null
                ? L.T($"config.json war beschädigt ({ex.Message}). Backup vom {timestamp:g} wurde geladen, die defekte Datei liegt unter {broken}.",
                    $"config.json was damaged ({ex.Message}). The backup from {timestamp:g} was loaded, the broken file is at {broken}.")
                : L.T($"config.json war beschädigt ({ex.Message}) und kein Backup war lesbar. Standardkonfiguration wurde erstellt, die defekte Datei liegt unter {broken}.",
                    $"config.json was damaged ({ex.Message}) and no backup was readable. A default configuration was created, the broken file is at {broken}.");
            var config = recovered ?? DefaultConfig.Create();
            Save(config, backupPrevious: false);
            return config;
        }
    }

    /// <remarks>If the newest one belongs to a newer Paddock, so did the damaged file: an older backup would lose the changes since then.</remarks>
    private AppConfig? NewestReadableBackup(out DateTime timestamp)
    {
        foreach (var backup in ListBackups())
        {
            timestamp = backup.Timestamp;
            try { return Parse(File.ReadAllText(backup.Path)); }
            catch (Exception ex) when (ex is not NewerConfigException) { /* try the next older backup */ }
        }
        timestamp = default;
        return null;
    }

    public static AppConfig Parse(string json)
    {
        ThrowIfNewer(json); // first: a newer file may contain values that cannot be deserialized here
        var config = JsonSerializer.Deserialize<AppConfig>(RenameOldFields(json), JsonOptions) ?? throw new InvalidDataException(L.T("config.json ist leer.", "config.json is empty."));
        Migrate(config);
        return config;
    }

    private static readonly JsonDocumentOptions DocumentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static void ThrowIfNewer(string json)
    {
        using var document = JsonDocument.Parse(json, DocumentOptions);
        if (document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("schemaVersion", out var version) && version.ValueKind == JsonValueKind.Number
            && version.GetDouble() > AppConfig.CurrentSchemaVersion)
            throw new NewerConfigException(version.GetRawText());
    }

    /// <exception cref="NewerConfigException">A newer Paddock has written config.json meanwhile. It was left as it is.</exception>
    public void Save(AppConfig config, bool backupPrevious = true)
    {
        var json = JsonSerializer.Serialize(config, JsonOptions);
        if (json == LastWrittenJson) return;

        if (File.Exists(ConfigPath))
        {
            try { ThrowIfNewer(File.ReadAllText(ConfigPath)); }
            catch (JsonException) { /* damaged by a hand edit: replaced as before, the backup keeps it */ }
        }

        if (backupPrevious && File.Exists(ConfigPath))
        {
            Directory.CreateDirectory(BackupDirectory);
            var name = "config-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json";
            File.Copy(ConfigPath, Path.Combine(BackupDirectory, name), overwrite: true);
            PruneBackups(config.Settings.BackupCount);
        }

        var temp = ConfigPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, ConfigPath, overwrite: true);
        LastWrittenJson = json;
    }

    /// <summary>Named snapshot that is never pruned automatically.</summary>
    public string CreateSnapshot(AppConfig config, string label)
    {
        Directory.CreateDirectory(BackupDirectory);
        var safe = string.Concat(label.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        var path = SnapshotPath(DateTime.Now, safe);
        File.WriteAllText(path, JsonSerializer.Serialize(config, JsonOptions));
        return path;
    }

    private string SnapshotPath(DateTime timestamp, string label)
    {
        var name = $"snapshot-{timestamp.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{label}";
        var path = Path.Combine(BackupDirectory, name + ".json");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(BackupDirectory, $"{name}-{n}.json"); // never replace one
        return path;
    }

    public sealed record BackupEntry(string Path, DateTime Timestamp, bool IsSnapshot);

    public IEnumerable<BackupEntry> ListBackups()
    {
        if (!Directory.Exists(BackupDirectory)) return [];
        return new DirectoryInfo(BackupDirectory).GetFiles("*.json")
            .Select(f => new BackupEntry(f.FullName, f.LastWriteTime, f.Name.StartsWith("snapshot-", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(b => b.Timestamp);
    }

    /// <summary>
    /// Files set aside as damaged that are intact, newest first. Up to 0.8.0, an older Paddock did that to a config.json it was
    /// too old for and went on with an older backup.
    /// </summary>
    public IReadOnlyList<BackupEntry> ListIntactBroken()
    {
        var found = new List<BackupEntry>();
        foreach (var file in new DirectoryInfo(Path.GetDirectoryName(ConfigPath)!).GetFiles("config.json.*.broken").OrderByDescending(f => f.LastWriteTime))
        {
            try { Parse(File.ReadAllText(file.FullName)); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidDataException or NewerConfigException or IOException or UnauthorizedAccessException) { continue; }
            found.Add(new BackupEntry(file.FullName, file.LastWriteTime, IsSnapshot: false));
        }
        return found;
    }

    /// <summary>Moves a file from <see cref="ListIntactBroken"/> to the snapshots, where it can be restored any time and is not offered again.</summary>
    public string KeepAsSnapshot(BackupEntry broken)
    {
        Directory.CreateDirectory(BackupDirectory);
        var path = SnapshotPath(broken.Timestamp, L.T("wiedergefunden", "recovered"));
        File.Move(broken.Path, path);
        return path;
    }

    private void PruneBackups(int keep)
    {
        foreach (var old in ListBackups().Where(b => !b.IsSnapshot).Skip(Math.Max(keep, 1)))
        {
            try { File.Delete(old.Path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static System.Text.Json.Nodes.JsonObject ToSettings<T>(T value) =>
        JsonSerializer.SerializeToNode(value, JsonOptions)!.AsObject();

    public static T FromSettings<T>(System.Text.Json.Nodes.JsonObject? settings) where T : new() =>
        settings is null ? new T() : settings.Deserialize<T>(JsonOptions) ?? new T();

    /// <summary>Schema 1 and 2 → 3: the fields for paddocks had another name (also in backups and snapshots).</summary>
    private static string RenameOldFields(string json)
    {
        const string old = "fence", oldUpper = "Fence";
        if (!json.Contains(old, StringComparison.OrdinalIgnoreCase)) return json;
        try
        {
            if (JsonNode.Parse(json, documentOptions: DocumentOptions) is not JsonObject root) return json;
            if (root["schemaVersion"] is JsonValue v && v.TryGetValue<int>(out var version) && version >= 3) return json;

            Rename(root, old + "s", "paddocks");
            Rename(root["settings"], old + "Spacing", "paddockSpacing");
            Rename(root["settings"], "rightDragCreates" + oldUpper, "rightDragCreatesPaddock");
            foreach (var profile in root["profiles"] as JsonArray ?? []) Rename(profile, old + "s", "paddocks");
            foreach (var rule in root["rules"] as JsonArray ?? [])
            {
                Rename(rule, "target" + oldUpper + "Id", "targetPaddockId");
                if (rule?["action"] is JsonValue a && a.TryGetValue<string>(out var action) && action.Equals("AssignTo" + oldUpper, StringComparison.OrdinalIgnoreCase))
                    rule["action"] = nameof(RuleAction.AssignToPaddock);
            }
            return root.ToJsonString();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new InvalidDataException(ex.Message, ex); // e.g. a field that appears twice
        }

        static void Rename(JsonNode? node, string from, string to)
        {
            if (node is not JsonObject o || !o.ContainsKey(from) || o.ContainsKey(to)) return;
            var value = o[from];
            o.Remove(from);
            o[to] = value;
        }
    }

    /// <summary>Repairs invariants of hand-edited configs instead of failing on them.</summary>
    private static void Migrate(AppConfig config)
    {
        config.SchemaVersion = AppConfig.CurrentSchemaVersion;
        config.Paddocks ??= [];
        config.Rules ??= [];
        config.LayoutProfiles ??= [];
        config.Settings ??= new AppSettings();

        var seen = new HashSet<string>();
        foreach (var paddock in config.Paddocks)
        {
            if (string.IsNullOrWhiteSpace(paddock.Id) || !seen.Add(paddock.Id)) paddock.Id = Guid.NewGuid().ToString("N");
            paddock.Items ??= [];
            if (paddock.Kind == PaddockKind.Widget)
            {
                // Schema 1 → 2: the built-in homelab widget became the "homelab" plugin.
                paddock.Kind = PaddockKind.Plugin;
                paddock.PluginId = "homelab";
                paddock.PluginSettings = paddock.Widget ?? [];
                paddock.Widget = null;
            }
            if (paddock.Kind == PaddockKind.Plugin) paddock.PluginSettings ??= [];
        }
        config.Profiles ??= [];
        config.Settings.Plugins ??= [];
        config.Settings.GamingMode ??= new GamingModeConfig();
        foreach (var p in config.Profiles) p.Paddocks ??= [];

        // Exactly one catch-all at most; otherwise items would be shown twice.
        var catchAlls = config.Paddocks.Where(f => f.IsCatchAll && f.Kind == PaddockKind.Items).Skip(1);
        foreach (var extra in catchAlls) extra.IsCatchAll = false;
        foreach (var nonItems in config.Paddocks.Where(f => f.Kind != PaddockKind.Items)) nonItems.IsCatchAll = false;
    }
}
