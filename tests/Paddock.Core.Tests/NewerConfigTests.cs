using Paddock.Core.Config;
using Paddock.Core.Model;
using Paddock.Core.Startup;

namespace Paddock.Core.Tests;

public sealed class NewerConfigTests : IDisposable
{
    // As a later version might write it: an action and fields this version has never heard of.
    private const string Newer = """
        { // written by the future
          "schemaVersion": 99, "paddocks": [ { "id": "a", "kind": "Hologram" } ],
          "rules": [ { "name": "r", "action": "TeleportToPaddock" } ], }
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "paddock-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>A store with some backups; config.json then gets the given content.</summary>
    private ConfigStore StoreWith(string json)
    {
        var store = new ConfigStore(_dir);
        var config = store.Load(out _);
        config.Paddocks[0].Title = "Backup";
        store.Save(config);
        config.Paddocks[0].Title = "Aktuell";
        store.Save(config);
        File.WriteAllText(store.ConfigPath, json);
        return store;
    }

    private Dictionary<string, string> Files() => Directory.GetFiles(_dir, "*", SearchOption.AllDirectories)
        .ToDictionary(f => f, f => Convert.ToHexString(File.ReadAllBytes(f)));

    [Fact]
    public void Parse_NewerSchemaIsRecognizedDespiteUnknownValues()
    {
        Assert.Equal("99", Assert.Throws<NewerConfigException>(() => ConfigStore.Parse(Newer)).SchemaVersion);
        Assert.Throws<NewerConfigException>(() => ConfigStore.Parse("""{ "schemaVersion": 99999999999 }"""));
    }

    [Fact]
    public void Parse_UnknownValueInTheOwnSchemaIsStillAnError() =>
        Assert.Throws<System.Text.Json.JsonException>(() =>
            ConfigStore.Parse(Newer.Replace("99", AppConfig.CurrentSchemaVersion.ToString())));

    [Fact]
    public void Load_LeavesEverythingAsItIs()
    {
        StoreWith(Newer);
        var before = Files();
        Assert.Throws<NewerConfigException>(() => new ConfigStore(_dir).Load(out _));
        Assert.Equal(before, Files());
    }

    [Fact]
    public void Save_NeverReplacesANewerConfig()
    {
        var store = StoreWith(Newer);
        var before = Files();
        Assert.Throws<NewerConfigException>(() => store.Save(new AppConfig()));
        Assert.Throws<NewerConfigException>(() => store.Save(new AppConfig(), backupPrevious: false));
        Assert.Equal(before, Files());
    }

    [Fact]
    public void Load_DamagedConfigOfANewerVersionIsNotReplacedByAnOlderBackup()
    {
        var store = StoreWith("{ kaputt");
        var backup = Path.Combine(store.BackupDirectory, "config-20990101-000000-000.json");
        File.WriteAllText(backup, Newer);
        File.SetLastWriteTime(backup, DateTime.Now.AddMinutes(1));
        var before = Files();
        Assert.Throws<NewerConfigException>(() => new ConfigStore(_dir).Load(out _));
        Assert.Equal(before, Files());
    }

    [Fact]
    public void Load_DamagedConfigStillComesFromTheBackup()
    {
        StoreWith("{ kaputt");
        Assert.Equal("Backup", new ConfigStore(_dir).Load(out var warning).Paddocks[0].Title);
        Assert.NotNull(warning);
        Assert.Equal("{ kaputt", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "*.broken"))));
        Assert.Equal("Backup", new ConfigStore(_dir).Load(out _).Paddocks[0].Title); // and was written back
    }

    [Fact]
    public void IntactBroken_FindsOnlyReadableOnes_AndKeepsThemAsSnapshot()
    {
        var store = StoreWith("{}");
        var intact = """{ "schemaVersion": 3, "paddocks": [ { "id": "a", "title": "Verloren" } ] }""";
        var older = """{ "schemaVersion": 2 }""";
        foreach (var (name, text, age) in new[] { ("1", older, 3), ("2", intact, 2), ("3", "{ kaputt", 1), ("4", Newer, 0) })
        {
            var path = $"{store.ConfigPath}.{name}.broken";
            File.WriteAllText(path, text);
            File.SetLastWriteTime(path, new DateTime(2026, 1, 10 - age, 12, 0, 0));
        }

        var found = store.ListIntactBroken();
        Assert.Equal(["config.json.2.broken", "config.json.1.broken"], found.Select(f => Path.GetFileName(f.Path)));

        var snapshot = store.KeepAsSnapshot(found[0]);
        Assert.Equal(intact, File.ReadAllText(snapshot));
        Assert.Contains(store.ListBackups(), b => b.IsSnapshot && b.Path == snapshot && b.Timestamp == found[0].Timestamp);
        Assert.Single(store.ListIntactBroken()); // not offered again
        Assert.Equal(3, Directory.GetFiles(_dir, "*.broken").Length);
    }
}

public class AutostartDecisionTests
{
    private const string Running = @"C:\Apps\Paddock-0.9.0\Paddock.exe", Other = @"C:\Apps\Paddock-0.6.0\Paddock.exe";
    private static readonly Version Mine = new(0, 9, 0, 0);

    private static AutostartAction Decide(string? path = Other, bool enabled = true, bool missing = false, string? version = "0.6.0.0", bool mayChange = true) =>
        AutostartDecision.Decide(new AutostartEntry(path, enabled, missing, version is null ? null : Version.Parse(version)), Running, Mine, mayChange);

    [Fact]
    public void OlderOrDeleted_IsTakenOver()
    {
        Assert.Equal(AutostartAction.TakeOver, Decide());
        Assert.Equal(AutostartAction.TakeOver, Decide(missing: true, version: null));
    }

    [Theory]
    [InlineData("0.9.0.0")] // a second copy of the same version
    [InlineData("0.10.0.0")]
    [InlineData("1.0.0.0")]
    [InlineData(null)] // not readable or on a drive that is not connected
    public void NotOlder_IsKept(string? version) => Assert.Equal(AutostartAction.KeepOther, Decide(version: version));

    [Fact]
    public void SwitchedOff_OwnOrForeignEntries_AreKept()
    {
        Assert.Equal(AutostartAction.Keep, Decide(enabled: false));
        Assert.Equal(AutostartAction.Keep, Decide(enabled: false, missing: true));
        Assert.Equal(AutostartAction.Keep, Decide(path: @"c:\apps\X\..\PADDOCK-0.9.0\paddock.exe"));
        Assert.Equal(AutostartAction.Keep, Decide(path: @"C:\Apps\Other.exe", missing: true));
        Assert.Equal(AutostartAction.Keep, Decide(path: null, missing: true));
    }

    [Fact]
    public void TestRunsPortableAndDevelopmentBuilds_ChangeNothing()
    {
        Assert.Equal(AutostartAction.Keep, Decide(mayChange: false));
        Assert.Equal(AutostartAction.Keep, Decide(mayChange: false, missing: true));
    }

    [Theory]
    [InlineData("\"C:\\My Apps\\Paddock.exe\" --autostart", @"C:\My Apps\Paddock.exe")]
    [InlineData("\"C:\\My Apps\\Paddock.exe\"", @"C:\My Apps\Paddock.exe")]
    [InlineData(@"C:\My Apps\Paddock.exe --autostart", @"C:\My Apps\Paddock.exe")]
    [InlineData("\"C:\\broken", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void PathFromCommand(string? command, string? path) => Assert.Equal(path, AutostartDecision.PathFromCommand(command));
}
