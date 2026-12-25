using System.IO.Compression;
using System.Reflection;
using System.Text.Json.Nodes;
using Paddock.Core.Config;
using Paddock.Core.Plugins;
using Paddock.Plugins;

namespace Paddock.Core.Tests;

public sealed class PluginTests : IDisposable
{
    private static readonly Version Host = new(1, 1);
    private readonly string _dir = Directory.CreateTempSubdirectory("paddock-plugins-").FullName;
    private string Bundled => Path.Combine(_dir, "bundled");
    private string User => Path.Combine(_dir, "user");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Manifest(string id = "demo", string version = "1.0.0", string api = "1.1", string assembly = "Demo.dll", string extra = "") =>
        $$"""{ "id": "{{id}}", "name": "Demo", "version": "{{version}}", "api": "{{api}}", "assembly": "{{assembly}}"{{extra}} }""";

    private static void Folder(string root, string name, string? manifest, bool dll = true)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        if (manifest is not null) File.WriteAllText(Path.Combine(dir, "plugin.json"), manifest);
        if (dll) File.WriteAllText(Path.Combine(dir, "Demo.dll"), "x");
    }

    private string Zip(params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    private List<PluginEntry> Scan() => PluginCatalog.Scan(Bundled, User, Host);

    [Theory]
    [InlineData("""{ "name": "x", "version": "1.0", "api": "1.1", "assembly": "a.dll" }""", "\"id\"")]
    [InlineData("""{ "id": "../x", "version": "1.0", "api": "1.1", "assembly": "a.dll" }""", "\"id\"")]
    [InlineData("""{ "id": "a..b", "version": "1.0", "api": "1.1", "assembly": "a.dll" }""", "\"id\"")]
    [InlineData("""{ "id": "con", "version": "1.0", "api": "1.1", "assembly": "a.dll" }""", "\"id\"")]
    [InlineData("""{ "id": "x", "version": "neu", "api": "1.1", "assembly": "a.dll" }""", "\"version\"")]
    [InlineData("""{ "id": "x", "version": "1.0", "assembly": "a.dll" }""", "\"api\"")]
    [InlineData("""{ "id": "x", "version": "1.0", "api": "1.1", "assembly": "..\\a.dll" }""", "\"assembly\"")]
    [InlineData("""{ "id": "x", "version": "1.0", "api": "1.1", "assembly": "a.exe" }""", "\"assembly\"")]
    [InlineData("kaputt", "JSON")]
    public void BadManifests_AreRefusedWithAReason(string json, string reason) =>
        Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => PluginManifest.Parse(json)).Message);

    [Theory]
    [InlineData("1.0", true)]
    [InlineData("1.1", true)]
    [InlineData("1.2", false)] // may call something this Paddock doesn't have
    [InlineData("2.0", false)]
    public void ApiVersion_DecidesWhetherItRuns(string api, bool runs) => Assert.Equal(runs, PluginManifest.Parse(Manifest(api: api)).RunsOn(Host));

    [Fact]
    public void Scan_TakesTheNewestUsableVersion_AndKeepsBrokenOnesVisible()
    {
        Folder(Bundled, "demo", Manifest(version: "1.2.0"));
        Folder(User, "demo", Manifest(version: "1.10.0"));
        Folder(User, "zukunft", Manifest("zukunft", api: "9.0"));
        Folder(User, "leer", Manifest("leer"), dll: false);
        Folder(User, "kaputt", "{");
        Folder(User, "Alt", null);
        Folder(User, ".install-1", Manifest("halb"));

        var entries = Scan().ToDictionary(e => e.Id);
        Assert.Equal(["demo", "kaputt", "leer", "zukunft"], entries.Keys.Order());
        Assert.Equal((new Version(1, 10, 0), false, null), (entries["demo"].Manifest!.Version, entries["demo"].Bundled, entries["demo"].Problem));
        Assert.All(["zukunft", "leer", "kaputt"], id => Assert.NotNull(entries[id].Problem));
        Assert.Equal([Path.Combine(User, "Alt", "Demo.dll")], PluginCatalog.LooseAssemblies(User)); // no manifest: loaded as before

        File.WriteAllText(Path.Combine(User, "demo", "plugin.json"), Manifest(version: "2.0.0", api: "2.0"));
        Assert.True(Scan().Single(e => e.Id == "demo").Bundled); // the newer one cannot run here

        Assert.Empty(PluginCatalog.Scan(Path.Combine(_dir, "nix"), Path.Combine(_dir, "nix"), Host));
    }

    [Fact]
    public void Bundled_RunOnlyWhenUsedOrSwitchedOn_InstalledOnesAlwaysUnlessSwitchedOff()
    {
        Folder(Bundled, "demo", Manifest(extra: """, "widgets": ["uhr", "wecker"] """));
        Folder(User, "mein", Manifest("mein"));
        PluginEntry demo = Scan().Single(e => e.Id == "demo"), mine = Scan().Single(e => e.Id == "mein");
        bool Active(PluginEntry e, bool? on = null, params string[] used) =>
            PluginCatalog.IsActive(e, on is { } b ? new Dictionary<string, bool> { [e.Id] = b } : [], used.ToHashSet());

        Assert.False(Active(demo));
        Assert.True(Active(demo, null, "wecker")); // an update from 0.5 with this widget: nothing to switch on
        Assert.True(Active(demo, true));
        Assert.False(Active(demo, false, "wecker"));
        Assert.True(Active(mine));
        Assert.False(Active(mine, false));
        Assert.False(Active(mine with { Problem = "x" }, true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Demo-1.0.0/")]
    public void Install_Update_Remove(string prefix)
    {
        var first = Zip((prefix + "plugin.json", Manifest()), (prefix + "Demo.dll", "eins"), (prefix + "alt.txt", ""), (prefix + "sub/x.dll", ""));
        Assert.Equal("demo", PluginPackage.Read(first).Id);
        Assert.False(Directory.Exists(User)); // reading writes nothing
        var target = PluginPackage.Install(first, User);
        Assert.Equal("eins", File.ReadAllText(Path.Combine(target, "Demo.dll")));
        Assert.True(File.Exists(Path.Combine(target, "sub", "x.dll")));

        PluginPackage.Install(Zip(("plugin.json", Manifest(version: "1.1.0")), ("Demo.dll", "zwei")), User);
        Assert.Equal(["Demo.dll", "plugin.json"], Directory.GetFiles(target).Select(Path.GetFileName).Order());
        Assert.Equal([target], Directory.GetDirectories(User)); // no leftovers

        PluginPackage.Remove(Scan().Single(), User);
        Assert.Empty(Directory.GetDirectories(User));
    }

    [Fact]
    public void BadPackages_LeaveTheInstalledVersionAlone()
    {
        var target = PluginPackage.Install(Zip(("plugin.json", Manifest()), ("Demo.dll", "gut")), User);
        string[] bad =
        [
            Zip(("Demo.dll", "x")),
            Zip(("plugin.json", Manifest())), // DLL missing
            Zip(("plugin.json", Manifest()), ("Demo.dll", "x"), ("../../boese.txt", "x")),
            Zip(("plugin.json", Manifest()), ("Demo.dll", "x"), ("..\\..\\boese.txt", "x")),
            Zip(("plugin.json", Manifest()), ("Demo.dll", "x"), ("C:/boese.txt", "x")),
            Zip(("plugin.json", Manifest()), ("Demo.dll", "x"), ("Demo.dll:stream", "x")),
            Zip(("a/plugin.json", Manifest()), ("b/plugin.json", Manifest()), ("a/Demo.dll", "x")),
        ];
        Assert.All(bad, zip => Assert.Throws<InvalidDataException>(() => PluginPackage.Install(zip, User)));
        Assert.Equal("gut", File.ReadAllText(Path.Combine(target, "Demo.dll")));
        Assert.Equal([target], Directory.GetDirectories(User));
        Assert.Empty(Directory.GetFiles(_dir, "boese.txt", SearchOption.AllDirectories));

        Folder(User, "fremd", null);
        Assert.Throws<InvalidDataException>(() => PluginPackage.Install(Zip(("plugin.json", Manifest("fremd")), ("Demo.dll", "x")), User));
    }

    [Fact]
    public void Remove_NeverTouchesBundledOrOtherFolders()
    {
        Folder(Bundled, "demo", Manifest());
        var entry = Scan().Single();
        Assert.Throws<InvalidOperationException>(() => PluginPackage.Remove(entry, User));
        Assert.Throws<InvalidOperationException>(() => PluginPackage.Remove(entry with { Bundled = false }, User));
        Assert.True(Directory.Exists(entry.Directory));
    }

    /// <summary>plugin.json repeats what the code says; this keeps both in step for Paddock's own plugins.</summary>
    [Fact]
    public void OwnPlugins_MatchTheirManifests() => CheckOwnManifests();

    internal static void CheckOwnManifests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "Paddock.slnx"))) root = root.Parent;
        var manifests = Directory.GetFiles(Path.Combine(root.FullName, "plugins"), "plugin.json", SearchOption.AllDirectories)
            .Where(f => Path.GetRelativePath(root.FullName, f).Split(Path.DirectorySeparatorChar).Length == 3).ToList();
        Assert.Equal(6, manifests.Count);
        var api = typeof(IWidgetPlugin).Assembly.GetName().Version!;
        foreach (var file in manifests)
        {
            var manifest = PluginManifest.Load(Path.GetDirectoryName(file)!);
            Assert.True(manifest.RunsOn(api));
            var type = Assert.Single(Assembly.Load(Path.GetFileNameWithoutExtension(manifest.Assembly)).GetExportedTypes(), t => typeof(IWidgetPlugin).IsAssignableFrom(t));
            var plugin = (IWidgetPlugin)Activator.CreateInstance(type)!;
            Assert.Equal((manifest.Id, manifest.Name, manifest.Description), (plugin.Id, plugin.DisplayName, plugin.Description));
            Assert.Equal([manifest.Id], manifest.Widgets);
        }
    }

    [Fact]
    public void WidgetSettings_UseTheFormatOfConfigJson()
    {
        var config = new Widgets.HomelabConfig { ProbeIntervalSeconds = 45, Targets = [new() { Name = "NAS", Kind = Widgets.ProbeKind.Tcp, Address = "nas:445" }] };
        var json = WidgetSettings.Write(config);
        Assert.Equal(ConfigStore.ToSettings(config).ToJsonString(), json.ToJsonString());
        Assert.Equal(json.ToJsonString(), WidgetSettings.Write(WidgetSettings.Read<Widgets.HomelabConfig>(json)).ToJsonString());
        Assert.Equal(30, WidgetSettings.Read<Widgets.HomelabConfig>(new JsonObject()).ProbeIntervalSeconds);
        Assert.Equal("klartext", WidgetSettings.Unprotect("klartext"));
        Assert.Null(WidgetSettings.Unprotect("dpapi:AAAA"));
    }

    [Fact]
    public void Switches_SurviveSavingAndMissingSettings()
    {
        var config = ConfigStore.Parse("""{ "settings": { "plugins": null } }""");
        config.Settings.Plugins["bambu"] = true;
        Assert.True(ConfigStore.Parse(System.Text.Json.JsonSerializer.Serialize(config, ConfigStore.JsonOptions)).Settings.Plugins["bambu"]);
    }
}
