using Paddock.Core.Config;
using Paddock.Core.Files;
using Paddock.Core.Layout;
using Paddock.Core.Model;
using Paddock.Core.Rules;
using Paddock.Core.Search;
using Paddock.Plugins;

namespace Paddock.Core.Tests;

public class RuleEngineTests
{
    private static readonly DateTime Now = new(2026, 10, 18, 12, 0, 0, DateTimeKind.Utc);

    private static DesktopItem Item(string path, ItemKind kind = ItemKind.File, long size = 1024, int ageDays = 1) =>
        new(path, Path.GetFileNameWithoutExtension(path), kind, size, Now.AddDays(-ageDays), Now.AddDays(-ageDays));

    [Fact]
    public void ExtensionIn_IsCaseInsensitive_AndAcceptsMissingDot()
    {
        var rule = new RuleConfig { Conditions = [new(ConditionField.Extension, ConditionOp.In, "pdf, .DOCX")] };
        Assert.True(RuleEngine.Matches(rule, Item(@"C:\d\Report.PDF"), Now));
        Assert.True(RuleEngine.Matches(rule, Item(@"C:\d\a.docx"), Now));
        Assert.False(RuleEngine.Matches(rule, Item(@"C:\d\a.txt"), Now));
    }

    [Fact]
    public void AnyVsAll()
    {
        var conditions = new List<RuleCondition>
        {
            new(ConditionField.Name, ConditionOp.StartsWith, "scr"),
            new(ConditionField.AgeDays, ConditionOp.GreaterThan, "10"),
        };
        var fresh = Item(@"C:\d\screenshot.png", ageDays: 2);
        Assert.False(RuleEngine.Matches(new RuleConfig { Conditions = conditions, Match = MatchMode.All }, fresh, Now));
        Assert.True(RuleEngine.Matches(new RuleConfig { Conditions = conditions, Match = MatchMode.Any }, fresh, Now));
    }

    [Fact]
    public void InvalidRegex_DoesNotThrow()
    {
        var rule = new RuleConfig { Conditions = [new(ConditionField.Name, ConditionOp.Regex, "([unclosed")] };
        Assert.False(RuleEngine.Matches(rule, Item(@"C:\d\x.txt"), Now));
    }

    [Fact]
    public void DisabledOrEmptyRule_NeverMatches()
    {
        Assert.False(RuleEngine.Matches(new RuleConfig(), Item(@"C:\d\x.txt"), Now));
        var disabled = new RuleConfig { Enabled = false, Conditions = [new(ConditionField.Name, ConditionOp.Contains, "x")] };
        Assert.False(RuleEngine.Matches(disabled, Item(@"C:\d\x.txt"), Now));
    }

    [Fact]
    public void SizeCondition_IgnoresFolders()
    {
        var rule = new RuleConfig { Conditions = [new(ConditionField.SizeMB, ConditionOp.LessThan, "100")] };
        Assert.False(RuleEngine.Matches(rule, Item(@"C:\d\folder", ItemKind.Folder, size: 0), Now));
        Assert.True(RuleEngine.Matches(rule, Item(@"C:\d\small.bin", size: 5 * 1024 * 1024), Now));
    }

    [Fact]
    public void PreviewMoves_ExpandsDateTemplate_AndSkipsTargetFolderItself()
    {
        var rule = new RuleConfig
        {
            Action = RuleAction.MoveToFolder,
            TargetFolder = @"C:\dl\_Archiv\{yyyy}-{MM}",
            Conditions = [new(ConditionField.AgeDays, ConditionOp.GreaterThan, "30")],
        };
        var old = Item(@"C:\dl\setup.exe", ageDays: 60);
        var archive = Item(@"C:\dl\_Archiv", ItemKind.Folder, ageDays: 90);
        var recent = Item(@"C:\dl\new.zip", ageDays: 3);

        var moves = RuleEngine.PreviewMoves(rule, [old, archive, recent], Now);

        var move = Assert.Single(moves);
        Assert.Equal(old, move.Item);
        var expectedMonth = old.ModifiedUtc.ToLocalTime().ToString("yyyy-MM");
        Assert.Equal($@"C:\dl\_Archiv\{expectedMonth}\setup.exe", move.Destination);
    }
}

public class AssignmentResolverTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static DesktopItem Item(string name, ItemKind kind = ItemKind.File) =>
        new(@"C:\Desk\" + name, Path.GetFileNameWithoutExtension(name), kind, 1, Now, Now);

    [Fact]
    public void ManualBeatsRule_RuleBeatsCatchAll()
    {
        var programs = new PaddockConfig { Title = "P" };
        var misc = new PaddockConfig { Title = "M" };
        var all = new PaddockConfig { Title = "All", IsCatchAll = true };
        var rules = new List<RuleConfig>
        {
            new() { Conditions = [new(ConditionField.Kind, ConditionOp.Equals, "Shortcut")], TargetPaddockId = programs.Id },
        };
        var chrome = Item("Chrome.lnk", ItemKind.Shortcut);
        var steam = Item("Steam.lnk", ItemKind.Shortcut);
        var notes = Item("notes.txt");
        misc.Items.Add(steam.Path);

        var map = AssignmentResolver.Resolve([chrome, steam, notes], [programs, misc, all], rules, Now);

        Assert.Equal([chrome], map[programs.Id]);
        Assert.Equal([steam], map[misc.Id]);
        Assert.Equal([notes], map[all.Id]);
    }

    [Fact]
    public void WithoutCatchAll_UnclaimedItemsAreNotShown()
    {
        var f = new PaddockConfig();
        var map = AssignmentResolver.Resolve([Item("a.txt")], [f], [], Now);
        Assert.Empty(map[f.Id]);
    }

    [Fact]
    public void AssignExplicit_MovesAndInsertsBefore()
    {
        var a = new PaddockConfig { Items = [@"C:\Desk\x", @"C:\Desk\y"] };
        var b = new PaddockConfig { Items = [@"C:\Desk\z"] };
        AssignmentResolver.AssignExplicit([a, b], @"C:\DESK\X", b.Id, beforePath: @"C:\Desk\z");
        Assert.Equal([@"C:\Desk\y"], a.Items);
        Assert.Equal([@"C:\DESK\X", @"C:\Desk\z"], b.Items);
    }

    [Fact]
    public void ManualSort_KeepsExplicitOrderFirst()
    {
        var paddock = new PaddockConfig { Items = [@"C:\Desk\b.txt", @"C:\Desk\a.txt"] };
        var sorted = AssignmentResolver.Sort([Item("c.txt"), Item("a.txt"), Item("b.txt")], paddock);
        Assert.Equal(["b", "a", "c"], sorted.Select(i => i.DisplayName));
    }
}

public class LayoutResolverTests
{
    private static MonitorInfo Mon(string name, int x, int w, int h, bool primary = false, double scale = 1) =>
        new(name, new PixelRect(x, 0, w, h), new PixelRect(x, 0, w, h - 48), scale, primary);

    [Fact]
    public void RoundTrip_PixelsToPlacementAndBack()
    {
        var monitors = new[] { Mon(@"\\.\DISPLAY1", 0, 2560, 1440, primary: true), Mon(@"\\.\DISPLAY2", 2560, 1920, 1080) };
        var rect = new PixelRect(2600, 100, 400, 300);
        var placement = LayoutResolver.FromPixels(rect, monitors);
        Assert.Equal(@"\\.\DISPLAY2", placement.Monitor);
        Assert.Equal(rect, LayoutResolver.ToPixels(placement, monitors));
    }

    [Fact]
    public void MissingMonitor_FallsBackToPrimary_AndStaysOnScreen()
    {
        var monitors = new[] { Mon(@"\\.\DISPLAY1", 0, 1920, 1080, primary: true) };
        var rect = LayoutResolver.ToPixels(new PaddockPlacement(@"\\.\DISPLAY9", 0.9, 0.9, 0.5, 0.5), monitors);
        Assert.True(rect.Right <= 1920 && rect.Bottom <= 1032);
        Assert.True(rect.X >= 0 && rect.Y >= 0);
    }

    [Fact]
    public void ExactProfileWins_OverSimilarProfile()
    {
        var single = new[] { Mon(@"\\.\DISPLAY1", 0, 1920, 1080, primary: true) };
        var dual = new[] { single[0], Mon(@"\\.\DISPLAY2", 1920, 1920, 1080) };
        var paddock = new PaddockConfig();
        var config = new AppConfig { Paddocks = [paddock] };
        LayoutResolver.Store(config, MonitorSignature.Compute(dual), paddock.Id, new PaddockPlacement(@"\\.\DISPLAY2", 0, 0, 0.2, 0.2), "dual");
        LayoutResolver.Store(config, MonitorSignature.Compute(single), paddock.Id, new PaddockPlacement(@"\\.\DISPLAY1", 0.5, 0, 0.2, 0.2), "single");

        var onSingle = LayoutResolver.Resolve(config, single, out _);
        var onDual = LayoutResolver.Resolve(config, dual, out _);

        Assert.Equal(960, onSingle[paddock.Id].X);
        Assert.Equal(1920, onDual[paddock.Id].X);
    }

    [Fact]
    public void UnknownSetup_UsesMostSimilarProfile()
    {
        var d1 = Mon(@"\\.\DISPLAY1", 0, 1920, 1080, primary: true);
        var paddock = new PaddockConfig();
        var config = new AppConfig { Paddocks = [paddock] };
        LayoutResolver.Store(config, MonitorSignature.Compute([d1]), paddock.Id, new PaddockPlacement(@"\\.\DISPLAY1", 0.5, 0.1, 0.2, 0.2), "a");

        // Same device, different resolution => different signature, placement still reused proportionally.
        var hiRes = Mon(@"\\.\DISPLAY1", 0, 3840, 2160, primary: true, scale: 1.5);
        var rects = LayoutResolver.Resolve(config, [hiRes], out var sig);
        Assert.NotEqual(MonitorSignature.Compute([d1]), sig);
        Assert.Equal(1920, rects[paddock.Id].X);
    }

    [Fact]
    public void Snap_PrefersNearbyEdge_ElseGrid()
    {
        var other = new PixelRect(100, 100, 200, 200);
        var snapped = LayoutResolver.Snap(new PixelRect(305, 13, 150, 150), [other], grid: 8, threshold: 10);
        Assert.Equal(300, snapped.X);  // edge of other paddock
        Assert.Equal(16, snapped.Y);   // grid
    }

    [Fact]
    public void Snap_NoEdges_DoesNotJumpToZero()
    {
        var snapped = LayoutResolver.Snap(new PixelRect(503, 403, 150, 150), [], grid: 1, threshold: 10);
        Assert.Equal(new PixelRect(503, 403, 150, 150), snapped);
    }

    [Fact]
    public void Snap_KeepsGap_InsteadOfTouching()
    {
        var other = new PixelRect(100, 100, 200, 200);
        var left = LayoutResolver.Snap(new PixelRect(315, 100, 150, 150), [other], grid: 1, threshold: 10, gap: 12);
        Assert.Equal(312, left.X); // 12 right of the neighbour
        var touching = LayoutResolver.Snap(new PixelRect(301, 100, 150, 150), [other], grid: 1, threshold: 10, gap: 24);
        Assert.Equal(301, touching.X); // the neighbour's edge itself is no snap line any more

        var right = LayoutResolver.Snap(new PixelRect(0, 100, 85, 150), [other], grid: 1, threshold: 10, gap: 12);
        Assert.Equal(88, right.Right); // 12 left of the neighbour
    }

    [Fact]
    public void SnapPosition_RightAndBottomEdgesSnapToo_SizeStays()
    {
        var other = new PixelRect(500, 500, 100, 100);
        var moved = LayoutResolver.SnapPosition(new PixelRect(330, 333, 150, 150), [other], grid: 1, threshold: 10, gap: 12);
        Assert.Equal(new PixelRect(338, 338, 150, 150), moved); // right = 488, bottom = 488: 12 from the neighbour
    }

    [Fact]
    public void SnapPosition_NearestEdgeWins()
    {
        var other = new PixelRect(100, 0, 100, 100); // left lines 100/200, right lines 200/100
        var moved = LayoutResolver.SnapPosition(new PixelRect(107, 500, 92, 50), [other], grid: 1, threshold: 10);
        Assert.Equal(108, moved.X); // right edge 199 → 200 is 1 away, left edge 107 → 100 is 7 away
    }

    [Fact]
    public void SnapPosition_LinesUpWithTheScreenMargin_BeforeTheGrid()
    {
        var area = LayoutResolver.Inset(new PixelRect(0, 0, 1920, 1040), 20);
        var nearLeft = LayoutResolver.SnapPosition(new PixelRect(25, 300, 200, 200), [], grid: 8, threshold: 10, area: area);
        Assert.Equal(20, nearLeft.X);
        Assert.Equal(304, nearLeft.Y); // grid, far from any edge
        var nearCorner = LayoutResolver.SnapPosition(new PixelRect(1695, 817, 200, 200), [], grid: 8, threshold: 10, area: area);
        Assert.Equal(new PixelRect(1700, 820, 200, 200), nearCorner);
    }

    [Fact]
    public void Inset_LimitsAbsurdMargins()
    {
        var area = new PixelRect(100, 50, 800, 400);
        Assert.Equal(new PixelRect(116, 66, 768, 368), LayoutResolver.Inset(area, 16));
        Assert.Equal(area, LayoutResolver.Inset(area, -5));
        Assert.Equal(new PixelRect(200, 150, 600, 200), LayoutResolver.Inset(area, 5000));
    }

    [Fact]
    public void ClampResize_StopsAtTheArea_NeverBelowMinimum()
    {
        var area = new PixelRect(20, 20, 980, 980); // right and bottom at 1000
        Assert.Equal(new PixelRect(700, 700, 300, 300), LayoutResolver.ClampResize(new PixelRect(700, 700, 500, 500), area));
        // Placed outside the margin with Alt: the right side is already past the line.
        var outside = LayoutResolver.ClampResize(new PixelRect(1100, 1100, 500, 500), area);
        Assert.Equal(LayoutResolver.MinWidth, outside.Width);
        Assert.Equal(LayoutResolver.MinHeight, outside.Height);
    }
}

public class DesktopHitTestTests
{
    [Theory]
    [InlineData(true, "Progman", true, true)]         // the desktop's own view
    [InlineData(false, "WorkerW", true, true)]        // wallpaper window of Explorer
    [InlineData(false, "Progman", true, true)]
    [InlineData(false, "#32770", false, false)]       // list in a program's file dialog
    [InlineData(false, "#32770", true, false)]        // file dialog opened by Explorer itself
    [InlineData(false, "CabinetWClass", true, false)] // File Explorer window, with WorkerW and list view inside
    [InlineData(false, "WorkerW", false, false)]      // another program's window of that class
    public void OnlyExplorersDesktopWindowsCount(bool known, string rootClass, bool shellProcess, bool expected) =>
        Assert.Equal(expected, DesktopHitTest.IsDesktop(known, rootClass, shellProcess));
}

public class ProfileSelectorTests
{
    private static readonly DateTime MondayNoon = new(2026, 10, 19, 12, 0, 0); // a Monday

    [Theory]
    [InlineData("Mo-Fr", DayOfWeek.Wednesday, true)]
    [InlineData("Mo-Fr", DayOfWeek.Saturday, false)]
    [InlineData("Sa,So", DayOfWeek.Sunday, true)]
    [InlineData("Fr-Mo", DayOfWeek.Sunday, true)]
    [InlineData("Fr-Mo", DayOfWeek.Tuesday, false)]
    [InlineData("Mon-Fri", DayOfWeek.Friday, true)]
    [InlineData("täglich", DayOfWeek.Thursday, true)]
    public void ParseDays(string text, DayOfWeek day, bool expected) =>
        Assert.Equal(expected, Profiles.ProfileSelector.ParseDays(text).Contains(day));

    [Fact]
    public void Schedule_WorkHours()
    {
        var s = new ProfileSchedule { Days = "Mo-Fr", From = "08:00", To = "17:00" };
        Assert.True(Profiles.ProfileSelector.IsActive(s, MondayNoon));
        Assert.False(Profiles.ProfileSelector.IsActive(s, MondayNoon.AddHours(6)));
        Assert.False(Profiles.ProfileSelector.IsActive(s, MondayNoon.AddDays(5))); // Saturday
    }

    [Fact]
    public void Schedule_OvernightBelongsToStartDay()
    {
        var s = new ProfileSchedule { Days = "Fr", From = "22:00", To = "06:00" };
        var friday23 = new DateTime(2026, 10, 23, 23, 0, 0);
        Assert.True(Profiles.ProfileSelector.IsActive(s, friday23));
        Assert.True(Profiles.ProfileSelector.IsActive(s, friday23.AddHours(4)));   // Saturday 03:00
        Assert.False(Profiles.ProfileSelector.IsActive(s, friday23.AddHours(-22))); // Friday 01:00 (Thursday night)
    }

    [Fact]
    public void Priority_GamingThenManualThenSchedule()
    {
        var work = new ProfileConfig { Name = "Arbeit", Schedule = new() { Days = "Mo-Fr", From = "08:00", To = "17:00" } };
        var evening = new ProfileConfig { Name = "Abend" };
        var gaming = new ProfileConfig { Name = "Gaming", WhenGaming = true };
        var config = new AppConfig { Profiles = [work, evening, gaming] };

        Assert.Same(work, Profiles.ProfileSelector.Effective(config, MondayNoon, gaming: false));
        config.ActiveProfile = "abend";
        Assert.Same(evening, Profiles.ProfileSelector.Effective(config, MondayNoon, gaming: false));
        Assert.Same(gaming, Profiles.ProfileSelector.Effective(config, MondayNoon, gaming: true));
        config.ActiveProfile = null;
        Assert.Null(Profiles.ProfileSelector.Effective(config, MondayNoon.AddHours(10), gaming: false));
    }

    [Fact]
    public void EmptyPaddockList_MeansAllVisible()
    {
        Assert.True(Profiles.ProfileSelector.IsVisible(new ProfileConfig(), "x"));
        Assert.False(Profiles.ProfileSelector.IsVisible(new ProfileConfig { Paddocks = ["a"] }, "x"));
        Assert.True(Profiles.ProfileSelector.IsVisible(null, "x"));
    }
}

public class DataWidgetTests
{
    private static readonly System.Text.Json.Nodes.JsonNode Doc = System.Text.Json.Nodes.JsonNode.Parse("""
        { "data": { "temp": 21.456, "name": "Wohnzimmer", "ok": true, "list": [ {"v": 1}, {"v": 2}, {"v": 3} ] },
          "with space": { "x": "12.5" } }
        """)!;

    [Theory]
    [InlineData("$.data.temp", "21.456")]
    [InlineData("data.name", "\"Wohnzimmer\"")]
    [InlineData("$.data.list[1].v", "2")]
    [InlineData("$.data.list[-1].v", "3")]
    [InlineData("$['with space'].x", "\"12.5\"")]
    public void JsonPath_Selects(string path, string expectedJson) =>
        Assert.Equal(expectedJson, Widgets.JsonPath.Select(Doc, path)!.ToJsonString());

    [Theory]
    [InlineData("$.data.missing")]
    [InlineData("$.data.list[9]")]
    [InlineData("$.data.temp[0]")]
    [InlineData("$.data.list[")]
    public void JsonPath_MissingIsNull(string path) => Assert.Null(Widgets.JsonPath.Select(Doc, path));

    [Fact]
    public void Evaluate_FormatsUnitsAndThresholds()
    {
        var item = new Widgets.DataItemConfig { Label = "Temp", Path = "$.data.temp", Format = "{0:0.0}", Unit = "°C", WarnAbove = 20, CritAbove = 25 };
        var row = Widgets.DataWidget.Evaluate(Doc, item);
        Assert.Equal(21.5.ToString("0.0") + " °C", row.Value);
        Assert.Equal(Widgets.StatusLevel.Warning, row.Level);
        Assert.Equal(21.456, row.Number);
    }

    [Fact]
    public void Evaluate_NumericStringsCountForThresholds_AndMissingPathWarns()
    {
        var row = Widgets.DataWidget.Evaluate(Doc, new() { Label = "X", Path = "$['with space'].x", CritBelow = 20 });
        Assert.Equal(Widgets.StatusLevel.Critical, row.Level);
        var missing = Widgets.DataWidget.Evaluate(Doc, new() { Label = "M", Path = "$.nope" });
        Assert.Equal(Widgets.StatusLevel.Warning, missing.Level);
    }

    [Fact]
    public void Evaluate_NoThresholds_IsNeutral() =>
        Assert.Equal(Widgets.StatusLevel.None, Widgets.DataWidget.Evaluate(Doc, new() { Path = "$.data.temp" }).Level);

    [Fact]
    public void Leaves_PathsSelectTheirValue()
    {
        var doc = System.Text.Json.Nodes.JsonNode.Parse("""
            { "a": { "b-c": 1, "it's here": "x", "list": [1, 2, 3, 4, 5, 6, 7] }, "1_24": 0.99, "n": null }
            """);
        var leaves = Widgets.DataWidget.Leaves(doc);
        foreach (var leaf in leaves.Where(l => l.Preview != "null"))
            Assert.Equal(leaf.Preview, Widgets.JsonPath.Select(doc, leaf.Path) is System.Text.Json.Nodes.JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.String
                ? v.GetValue<string>() : Widgets.JsonPath.Select(doc, leaf.Path)!.ToJsonString());
        Assert.Contains(leaves, l => l.Path == "$.a.list[-1]" && l.Preview == "7"); // newest entry of long arrays
        Assert.DoesNotContain(leaves, l => l.Path == "$.a.list[5]");
        Assert.Contains(leaves, l => l.Path == "$.1_24");
        Assert.Contains(leaves, l => l.Path == "$.a[\"it's here\"]");
        Assert.True(leaves.Single(l => l.Path == "$.a.b-c").IsNumber);
    }

    [Theory]
    [InlineData(1, "online")]
    [InlineData(0, "offline")]
    [InlineData(2, "2 x")]
    public void Evaluate_MapReplacesRawValues(int status, string expected)
    {
        var doc = System.Text.Json.Nodes.JsonNode.Parse($$"""{ "status": {{status}} }""");
        var item = new Widgets.DataItemConfig { Path = "$.status", Unit = "x", CritBelow = 1, Map = new() { ["1"] = "online", ["0"] = "offline" } };
        var row = Widgets.DataWidget.Evaluate(doc, item);
        Assert.Equal(expected, row.Value);
        Assert.Equal(status < 1 ? Widgets.StatusLevel.Critical : Widgets.StatusLevel.Ok, row.Level); // thresholds use the raw number
    }

    [Fact]
    public void FormatNumber_BytesAndDuration()
    {
        Assert.Equal("512 B", Widgets.DataWidget.FormatNumber(512, "bytes"));
        Assert.Equal(1.5.ToString("0.#") + " GB", Widgets.DataWidget.FormatNumber(1.5 * 1024 * 1024 * 1024, "bytes"));
        Assert.Equal("3 T 4 Std", Widgets.DataWidget.FormatNumber(3 * 86400 + 4 * 3600 + 59, "duration"));
        Assert.Equal("12 Min", Widgets.DataWidget.FormatNumber(12 * 60 + 5, "Duration"));
        Assert.Equal("0 s", Widgets.DataWidget.FormatNumber(-5, "duration"));
        Assert.NotEmpty(Widgets.DataWidget.FormatNumber(1e300, "duration")); // no overflow
    }

    [Theory]
    [InlineData("> 80", 80.0, null)]
    [InlineData("80", 80.0, null)]
    [InlineData("<1", null, 1.0)]
    [InlineData("< 0,5", null, 0.5)]
    [InlineData("", null, null)]
    public void Threshold_ParsesAndRoundTrips(string text, double? above, double? below)
    {
        Assert.True(Widgets.DataWidget.TryParseThreshold(text, out var a, out var b));
        Assert.Equal(above, a);
        Assert.Equal(below, b);
        Assert.True(Widgets.DataWidget.TryParseThreshold(Widgets.DataWidget.FormatThreshold(a, b), out var a2, out var b2));
        Assert.Equal((a, b), (a2, b2));
        Assert.False(Widgets.DataWidget.TryParseThreshold("> viel", out _, out _));
    }

    [Fact]
    public void MapAndHeaders_Parse()
    {
        var map = Widgets.DataWidget.ParseMap("1=online, 0 = offline; kaputt")!;
        Assert.Equal("offline", map["0"]);
        Assert.Equal(2, map.Count);
        Assert.Equal(map, Widgets.DataWidget.ParseMap(Widgets.DataWidget.FormatMap(map)));
        Assert.Null(Widgets.DataWidget.ParseMap(" "));

        var headers = Widgets.DataWidget.ParseHeaders("Authorization: PVEAPIToken={secret}\r\nX-Key: a:b\n\nkaputt");
        Assert.Equal("PVEAPIToken={secret}", headers["Authorization"]);
        Assert.Equal("a:b", headers["X-Key"]);
        Assert.Equal(2, headers.Count);
    }

    [Fact]
    public void Request_InsertsSecretAndDetectsCredentials()
    {
        var config = new Widgets.DataWidgetConfig { Url = "http://pi.hole/admin/api.php?summaryRaw&auth={secret}" };
        Assert.Equal("http://pi.hole/admin/api.php?summaryRaw&auth=a%26b%3Dc", Widgets.DataWidget.RequestUri(config, "a&b=c")!.AbsoluteUri);
        Assert.True(Widgets.DataWidget.SendsCredentials(config));

        config = new() { Url = "https://pve:8006/api2/json", Headers = new() { ["Authorization"] = "PVEAPIToken={secret}" } };
        Assert.Equal("PVEAPIToken=root@pam!x=1", Widgets.DataWidget.RequestHeaders(config, "root@pam!x=1").Single().Value);
        Assert.True(Widgets.DataWidget.SendsCredentials(config));

        Assert.False(Widgets.DataWidget.SendsCredentials(new() { Url = "http://kuma:3001/api/status-page/heartbeat/x" }));
        Assert.True(Widgets.DataWidget.SendsCredentials(new() { Url = "http://user:pw@example.com/" }));
        Assert.Null(Widgets.DataWidget.RequestUri(new() { Url = "file:///C:/Windows/win.ini" }, null));
        Assert.Null(Widgets.DataWidget.RequestUri(new() { Url = "https://" }, null));
    }

    [Fact]
    public void LabelFor_UsesLastNames() =>
        Assert.Equal("memory used", Widgets.DataWidget.LabelFor("$.data.memory.used"));

    [Fact]
    public void ScriptOutput_Items()
    {
        var (rows, text) = Widgets.ScriptOutput.Parse("""{"items":[{"label":"Backup","value":"OK","state":"ok","detail":"vor 2 h"},{"label":"Disk","value":91,"state":"crit"}]}""");
        Assert.Null(text);
        Assert.Equal(2, rows.Count);
        Assert.Equal(Widgets.StatusLevel.Ok, rows[0].Level);
        Assert.Equal("91", rows[1].Value);
        Assert.Equal(Widgets.StatusLevel.Critical, rows[1].Level);
    }

    [Fact]
    public void ScriptOutput_TextAndGarbage()
    {
        Assert.Equal("Hallo", Widgets.ScriptOutput.Parse("""{"text":"Hallo"}""").Text);
        Assert.Equal("kein json", Widgets.ScriptOutput.Parse("kein json\n").Text);
    }
}

public class NetworkSafetyTests
{
    [Theory]
    [InlineData("https://service.example.com", true)]
    [InlineData("http://service.example.com", false)]   // internet over plain http: never send token/secret
    [InlineData("http://8.8.8.8:8080", false)]
    [InlineData("http://192.168.1.20:8080", true)]  // home network
    [InlineData("http://10.0.0.5", true)]
    [InlineData("http://172.20.1.1", true)]
    [InlineData("http://172.32.1.1", false)]       // outside 172.16/12
    [InlineData("http://localhost:8080", true)]
    [InlineData("http://[::1]:8080", true)]
    [InlineData("http://nas:8080", true)]
    [InlineData("http://server.local", true)]
    [InlineData("http://pi.hole/admin/api.php", true)]
    [InlineData("http://nas.fritz.box:5000", true)]
    [InlineData("http://proxmox.internal", true)]
    [InlineData("http://evilfritz.box", false)]
    [InlineData("http://pi.hole.example.com", false)]
    [InlineData("ftp://192.168.1.20", false)]
    public void Credentials_OnlyOverHttps_OrInHomeNetwork(string url, bool allowed) =>
        Assert.Equal(allowed, Widgets.NetworkSafety.MaySendCredentials(new Uri(url)));
}

public class GameLibraryTests
{
    private const string LibraryFolders = """
        "libraryfolders"
        {
            "0"
            {
                "path"      "C:\\Program Files (x86)\\Steam"
                "apps" { "228980" "1" "570" "2" }
            }
            "1"
            {
                "path"      "D:\\SteamLibrary"   // second drive
            }
        }
        """;

    [Fact]
    public void Vdf_ParsesNestedAndEscapes()
    {
        var root = Widgets.Vdf.Parse(LibraryFolders);
        Assert.Equal(@"D:\SteamLibrary", root.Child("libraryfolders")!.Child("1")!["path"]);
        Assert.Equal("2", root.Child("libraryfolders")!.Child("0")!.Child("apps")!["570"]);
    }

    [Fact]
    public void SteamLibraryFolders_IncludesInstallFolder_Deduplicated()
    {
        var folders = Widgets.GameLibrary.SteamLibraryFolders("c:/program files (x86)/steam", LibraryFolders);
        Assert.Equal([@"c:\program files (x86)\steam", @"D:\SteamLibrary"], folders);
    }

    [Fact]
    public void SteamManifest_GameWithLastPlayed_ToolsSkipped()
    {
        const string game = """
            "AppState" { "appid" "570" "name" "Dota 2" "LastPlayed" "1760000000" "installdir" "dota 2 beta" }
            """;
        const string tool = """
            "AppState" { "appid" "228980" "name" "Steamworks Common Redistributables" "LastPlayed" "0" }
            """;
        var entry = Widgets.GameLibrary.FromSteamManifest(game, id => $@"C:\cache\{id}\header.jpg")!;
        Assert.Equal("Dota 2", entry.Name);
        Assert.Equal("steam://rungameid/570", entry.Launch);
        Assert.Equal(@"C:\cache\570\header.jpg", entry.Cover);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1760000000), entry.LastPlayed);
        Assert.Null(Widgets.GameLibrary.FromSteamManifest(tool, _ => null));
    }

    [Fact]
    public void EpicManifest_BuildsLaunchUri_SkipsNonGames()
    {
        const string json = """
            {"DisplayName":"Fortnite","AppName":"Fortnite","CatalogNamespace":"fn","CatalogItemId":"4fe75bbc","InstallLocation":"C:\\Games\\Fortnite","LaunchExecutable":"FortniteLauncher.exe","AppCategories":["public","games","applications"]}
            """;
        var e = Widgets.GameLibrary.FromEpicManifest(json)!;
        Assert.Equal("com.epicgames.launcher://apps/fn%3A4fe75bbc%3AFortnite?action=launch&silent=true", e.Launch);
        Assert.Equal(@"C:\Games\Fortnite\FortniteLauncher.exe", e.IconSource);
        Assert.Null(Widgets.GameLibrary.FromEpicManifest("""{"DisplayName":"UE Plugin","AppName":"p","CatalogNamespace":"n","CatalogItemId":"i","AppCategories":["plugins"]}"""));
        Assert.Null(Widgets.GameLibrary.FromEpicManifest("kaputt"));
    }

    [Fact]
    public void Arrange_LastPlayedFirst_ThenName_WithLimit()
    {
        var now = DateTimeOffset.UtcNow;
        Widgets.GameEntry G(string name, int? daysAgo) => new("Steam", name, name, "", null, null, daysAgo is { } d ? now.AddDays(-d) : null);
        var games = new[] { G("Zelda", null), G("Alpha", null), G("Recent", 1), G("Older", 9), G("Recent", 1) };
        var arranged = Widgets.GameLibrary.Arrange(games, new() { Max = 3 });
        Assert.Equal(["Recent", "Older", "Alpha"], arranged.Select(g => g.Name));
        Assert.Equal(["Alpha", "Older", "Recent", "Zelda"], Widgets.GameLibrary.Arrange(games, new() { Sort = "name" }).Select(g => g.Name));
    }
}

public class IcsTests
{
    private static string Cal(string body) => "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" + body.Replace("\n", "\r\n") + "\r\nEND:VCALENDAR\r\n";
    private static DateTimeOffset L(int y, int mo, int d, int h = 0, int mi = 0) { var dt = new DateTime(y, mo, d, h, mi, 0); return new DateTimeOffset(dt, TimeZoneInfo.Local.GetUtcOffset(dt)); }

    [Fact]
    public void SingleEvent_Utc_FoldedSummary_TeamsLink()
    {
        var ics = Cal("""
            BEGIN:VEVENT
            UID:1
            DTSTART:20261020T080000Z
            DTEND:20261020T090000Z
            SUMMARY:Planung mit sehr langem
             Titel
            DESCRIPTION:Beitreten: https://teams.microsoft.com/l/meetup-join/19%3ameeting_abc%40thread.v2/0?context=x\nDanke
            BEGIN:VALARM
            TRIGGER:-PT15M
            END:VALARM
            END:VEVENT
            """);
        var e = Assert.Single(Widgets.Ics.Occurrences(ics, L(2026, 10, 19), L(2026, 10, 22)));
        Assert.Equal("Planung mit sehr langemTitel", e.Title);
        Assert.Equal(new DateTimeOffset(2026, 10, 20, 8, 0, 0, TimeSpan.Zero), e.Start.ToUniversalTime());
        Assert.StartsWith("https://teams.microsoft.com/l/meetup-join/", e.JoinUrl);
        Assert.DoesNotContain("\\n", e.JoinUrl);
    }

    [Fact]
    public void AllDay_AndTzid()
    {
        var ics = Cal("""
            BEGIN:VEVENT
            UID:a
            DTSTART;VALUE=DATE:20261021
            DTEND;VALUE=DATE:20261022
            SUMMARY:Urlaub
            END:VEVENT
            BEGIN:VEVENT
            UID:b
            DTSTART;TZID=Europe/Berlin:20261021T100000
            DURATION:PT30M
            SUMMARY:Call
            LOCATION:Raum 2\, OG
            END:VEVENT
            """);
        var events = Widgets.Ics.Occurrences(ics, L(2026, 10, 21), L(2026, 10, 22));
        Assert.True(events.Single(e => e.Title == "Urlaub").AllDay);
        var call = events.Single(e => e.Title == "Call");
        Assert.Equal(new DateTimeOffset(2026, 10, 21, 8, 0, 0, TimeSpan.Zero), call.Start.ToUniversalTime()); // CEST = UTC+2
        Assert.Equal(TimeSpan.FromMinutes(30), call.End - call.Start);
        Assert.Equal("Raum 2, OG", call.Location);
    }

    [Fact]
    public void Weekly_ByDay_Count_ExDate_Override_Cancelled()
    {
        var ics = Cal("""
            BEGIN:VEVENT
            UID:series
            DTSTART:20261019T090000
            DTEND:20261019T091500
            RRULE:FREQ=WEEKLY;BYDAY=MO,WE;COUNT=6
            EXDATE:20261021T090000
            SUMMARY:Daily
            END:VEVENT
            BEGIN:VEVENT
            UID:series
            RECURRENCE-ID:20261026T090000
            DTSTART:20261026T110000
            DTEND:20261026T111500
            SUMMARY:Daily (verschoben)
            END:VEVENT
            BEGIN:VEVENT
            UID:gone
            DTSTART:20261020T120000
            STATUS:CANCELLED
            SUMMARY:Abgesagt
            END:VEVENT
            """);
        var events = Widgets.Ics.Occurrences(ics, L(2026, 10, 19), L(2026, 11, 30));
        Assert.DoesNotContain(events, e => e.Title == "Abgesagt");
        var daily = events.Where(e => e.Title.StartsWith("Daily")).Select(e => (e.Start.LocalDateTime, e.Title)).ToList();
        Assert.Equal(
        [
            (new DateTime(2026, 10, 19, 9, 0, 0), "Daily"),
            (new DateTime(2026, 10, 26, 11, 0, 0), "Daily (verschoben)"),
            (new DateTime(2026, 10, 28, 9, 0, 0), "Daily"),
            (new DateTime(2026, 11, 2, 9, 0, 0), "Daily"),
            (new DateTime(2026, 11, 4, 9, 0, 0), "Daily"),
        ], daily); // 6 by COUNT, minus the EXDATE; the 26th replaced by its override
    }

    [Fact]
    public void Monthly_LastFriday_AndUntil()
    {
        var ics = Cal("""
            BEGIN:VEVENT
            UID:m
            DTSTART:20260925T160000
            RRULE:FREQ=MONTHLY;BYDAY=-1FR;UNTIL=20261231
            SUMMARY:Teamabend
            END:VEVENT
            """);
        var days = Widgets.Ics.Occurrences(ics, L(2026, 9, 1), L(2027, 3, 1)).Select(e => e.Start.Day).ToList();
        Assert.Equal([25, 30, 27, 25], days); // Sep 25, Oct 30, Nov 27, Dec 25 – none after UNTIL
    }

    [Fact]
    public void FindJoinUrl_Variants()
    {
        Assert.Equal("https://us02web.zoom.us/j/123456?pwd=abc", Widgets.Ics.FindJoinUrl("Zoom: https://us02web.zoom.us/j/123456?pwd=abc."));
        Assert.Equal("https://meet.google.com/abc-defg-hij", Widgets.Ics.FindJoinUrl("<https://meet.google.com/abc-defg-hij>"));
        Assert.Null(Widgets.Ics.FindJoinUrl("https://example.com/agenda"));
    }
}

public class MarkdownTasksTests
{
    private const string Doc = "# Einkauf\r\n- [ ] Milch\r\n- [x] Brot\r\nNotiz ohne Haken\r\n  * [ ] Eier\r\n";

    [Fact]
    public void Parse_FindsAllTaskLines()
    {
        var items = MarkdownTasks.Parse(Doc);
        Assert.Equal([(1, false, "Milch"), (2, true, "Brot"), (4, false, "Eier")], items.Select(i => (i.Line, i.Done, i.Text)));
    }

    [Fact]
    public void Toggle_KeepsEverythingElse_AndLineEndings()
    {
        var toggled = MarkdownTasks.Toggle(Doc, 1);
        Assert.Equal(Doc.Replace("- [ ] Milch", "- [x] Milch"), toggled);
        Assert.Equal(Doc, MarkdownTasks.Toggle(toggled, 1));
        Assert.Equal(Doc, MarkdownTasks.Toggle(Doc, 3)); // not a task line
    }

    [Fact]
    public void Add_And_RemoveDone()
    {
        var added = MarkdownTasks.Add(Doc, "Käse\nmit Zeilenumbruch");
        Assert.EndsWith("- [ ] Käse mit Zeilenumbruch\r\n", added);
        Assert.Equal("- [ ] Neu\n", MarkdownTasks.Add("", "Neu"));
        Assert.DoesNotContain("Brot", MarkdownTasks.RemoveDone(Doc));
        Assert.Contains("Notiz ohne Haken", MarkdownTasks.RemoveDone(Doc));
    }
}

public class ThemeResolverTests
{
    [Fact]
    public void FollowSystemMode_PicksPalette_AndAccent()
    {
        var theme = new ThemeConfig { UseWindowsAccent = true };
        var light = Theming.ThemeResolver.Resolve(theme, systemDark: false, "#FF0078D4");
        Assert.False(light.IsDark);
        Assert.Equal(theme.LightForeground, light.Foreground);
        Assert.Equal("#FF0078D4", light.Accent);

        theme.FollowSystemMode = false;
        theme.UseWindowsAccent = false;
        var forcedDark = Theming.ThemeResolver.Resolve(theme, systemDark: false, "#FF0078D4");
        Assert.True(forcedDark.IsDark);
        Assert.Equal(theme.Accent, forcedDark.Accent);
    }

    [Fact]
    public void PaddockOverrides_OnlyValidColors()
    {
        var global = Theming.ThemeResolver.Resolve(new ThemeConfig(), systemDark: true, null);
        var paddock = new PaddockConfig { Color = "#80112233", TitleColor = "kaputt", TextColor = "#fff" };
        var t = Theming.ThemeResolver.ForPaddock(global, paddock);
        Assert.Equal("#80112233", t.Background);
        Assert.Equal(global.TitleBackground, t.TitleBackground);
        Assert.Equal("#fff", t.Foreground);
    }

    [Fact]
    public void Abgr_AndAlpha()
    {
        Assert.Equal("#FF0078D4", Theming.ThemeResolver.FromAbgr(0xFFD47800));
        Assert.Equal("#22F2F2F2", Theming.ThemeResolver.WithAlpha("#FFF2F2F2", 0x22));
        Assert.Equal("#40AABBCC", Theming.ThemeResolver.WithAlpha("#ABC", 0x40));
    }

    [Fact]
    public void FullyTransparentBackground_StaysClickable()
    {
        Assert.Equal("#01202020", Theming.ThemeResolver.Clickable("#00202020")); // invisible, but catches clicks
        Assert.Equal("#B0202020", Theming.ThemeResolver.Clickable("#B0202020"));
        Assert.Equal("#202020", Theming.ThemeResolver.Clickable("#202020"));     // no alpha = opaque
    }
}

public class BambuTests
{
    private static System.Text.Json.Nodes.JsonObject J(string json) => System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();

    [Fact]
    public void Merge_PartialUpdatesKeepEarlierFields()
    {
        var state = J("""{"print":{"gcode_state":"RUNNING","mc_percent":10,"nozzle_temper":219.5,"subtask_name":"Benchy"}}""");
        Widgets.Bambu.Merge(state, J("""{"print":{"mc_percent":42,"mc_remaining_time":83,"layer_num":120,"total_layer_num":300}}"""));
        var s = Widgets.Bambu.Read(state);
        Assert.Equal(42, s.Percent);
        Assert.Equal("Benchy", s.JobName);
        Assert.Equal(219.5, s.Nozzle);
        Assert.Equal((120, 300), (s.Layer!.Value, s.TotalLayers!.Value));
        Assert.Equal("Druckt", s.StateLabel);
        Assert.True(s.IsPrinting);
        Assert.Equal("1:23 h", Widgets.Bambu.FormatRemaining(83));
    }

    [Fact]
    public void Read_AmsTrays_ActiveSlot_ExternalSpool_Speed_Error()
    {
        var state = J("""
            {"print":{"gcode_state":"FAILED","print_error":50348044,"spd_lvl":3,
              "ams":{"tray_now":"1","ams":[{"id":"0","tray":[{"id":"0","tray_color":"FF0000FF","tray_type":"PLA"},{"id":"1","tray_color":"00AE42FF","tray_type":"PETG"},{"id":"2"}]}]},
              "vt_tray":{"tray_color":"FFFFFF80","tray_type":"TPU"}}}
            """);
        var s = Widgets.Bambu.Read(state);
        Assert.Equal(["#FFFF0000", "#FF00AE42", "#80FFFFFF"], s.Trays.Select(t => t.Color));
        Assert.Equal([false, true, false], s.Trays.Select(t => t.Active));
        Assert.Equal("Sport", s.SpeedLabel);
        Assert.True(s.IsFailed);
        Assert.Equal("Fehlgeschlagen", s.StateLabel);
    }

    [Fact]
    public void Read_EmptyState_IsUnknown_AndTopics()
    {
        var s = Widgets.Bambu.Read([]);
        Assert.Equal("Unbekannt", s.StateLabel);
        Assert.Null(s.Percent);
        Assert.Empty(s.Trays);
        Assert.Equal("device/01P00A123456789/report", Widgets.Bambu.ReportTopic(" 01P00A123456789 "));
    }

    [Fact]
    public void Certificate_PinnedOnFirstUse_ThenOnlyThatOne()
    {
        const string cert = "A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90";
        Assert.Equal(Widgets.NetworkSafety.CertCheck.FirstUse, Widgets.NetworkSafety.CheckCertificate("", cert));
        Assert.Equal(Widgets.NetworkSafety.CertCheck.FirstUse, Widgets.NetworkSafety.CheckCertificate(null, cert));
        Assert.Equal(Widgets.NetworkSafety.CertCheck.Match, Widgets.NetworkSafety.CheckCertificate(cert, cert));
        // Copied from a certificate viewer: lowercase with colons/spaces still matches.
        Assert.Equal(Widgets.NetworkSafety.CertCheck.Match, Widgets.NetworkSafety.CheckCertificate("a1:b2:c3:d4:e5:f6:07:18:29:3a:4b:5c:6d:7e:8f:90 a1b2c3d4e5f60718293a4b5c6d7e8f90", cert));
        Assert.Equal(Widgets.NetworkSafety.CertCheck.Mismatch, Widgets.NetworkSafety.CheckCertificate(cert, "FF" + cert[2..]));
    }
}

[Collection("Known folders")] // both register a Downloads folder, which is global
public class PathExpanderTests
{
    [Fact]
    public void KnownFolderToken_IsReplaced_CaseInsensitive_AndEnvVarsStillWork()
    {
        PathExpander.Register("Downloads", @"D:\Downloads");
        Assert.Equal(@"D:\Downloads\_Archiv", PathExpander.Expand(@"{downloads}\_Archiv"));
        Assert.Equal(Environment.GetEnvironmentVariable("WINDIR") + @"\x", PathExpander.Expand(@"%WINDIR%\x"));
    }

    [Fact]
    public void UnknownToken_IsLeftAlone() => Assert.Equal(@"{Nope}\a", PathExpander.Expand(@"{Nope}\a"));
}

public class FuzzyMatcherTests
{
    [Fact]
    public void Acronym_PrefersWordStarts()
    {
        var ranked = FuzzyMatcher.Rank(["Visual Studio Code", "Discord", "Valve Steam", "Vivaldi Browser"], "vsc", s => s)
            .Select(r => r.Item).ToList();
        Assert.Equal("Visual Studio Code", ranked[0]);
        Assert.DoesNotContain("Discord", ranked);
    }

    [Fact]
    public void Prefix_BeatsInnerMatch()
    {
        var ranked = FuzzyMatcher.Rank(["Valve Steam", "Steam"], "st", s => s).Select(r => r.Item).ToList();
        Assert.Equal(["Steam", "Valve Steam"], ranked);
    }

    [Fact]
    public void NonMatch_ReturnsNull() => Assert.Null(FuzzyMatcher.Score("xyz", "Chrome"));
}

public class ConfigStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "paddock-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void FirstLoad_CreatesDefaults_WithValidRuleTargets()
    {
        var config = new ConfigStore(_dir).Load(out var warning);
        Assert.Null(warning);
        Assert.Single(config.Paddocks, f => f.IsCatchAll);
        var ids = config.Paddocks.Select(f => f.Id).ToHashSet();
        Assert.All(config.Rules.Where(r => r.Action == RuleAction.AssignToPaddock), r => Assert.Contains(r.TargetPaddockId!, ids));
        Assert.All(config.Rules.Where(r => r.Action == RuleAction.MoveToFolder), r => Assert.False(r.Enabled));
    }

    [Fact]
    public void Schema2_FieldsWithTheirOldNamesAreConverted()
    {
        var json = """
            { // comment
              "schemaVersion": 2,
              "settings": { "@Spacing": 7, "rightDragCreates@": false },
              "@s": [ { "id": "a", "title": "@s", "items": ["C:\\Desk\\@.txt"] }, { "id": "b", "kind": "Folder" } ],
              "rules": [ { "name": "r", "action": "assignTo@", "target@Id": "a" }, { "name": "m", "action": "MoveToFolder", "targetFolder": "C:\\x" } ],
              "profiles": [ { "name": "p", "@s": ["b"] } ],
              "layoutProfiles": { "s": { "placements": { "a": { "monitor": "", "x": 0.1, "y": 0.2, "width": 0.3, "height": 0.4 } } } },
            }
            """.Replace("rightDragCreates@", "rightDragCreatesFence").Replace("target@", "targetFence").Replace("assignTo@", "assignToFence").Replace("@", "fence");

        var config = ConfigStore.Parse(json);

        Assert.Equal(3, config.SchemaVersion);
        Assert.Equal((7, false), (config.Settings.PaddockSpacing, config.Settings.RightDragCreatesPaddock));
        Assert.Equal(["a", "b"], config.Paddocks.Select(p => p.Id));
        Assert.Equal(("fences", @"C:\Desk\fence.txt"), (config.Paddocks[0].Title, config.Paddocks[0].Items.Single())); // own texts stay
        Assert.Equal((RuleAction.AssignToPaddock, "a"), (config.Rules[0].Action, config.Rules[0].TargetPaddockId));
        Assert.Equal(RuleAction.MoveToFolder, config.Rules[1].Action);
        Assert.Equal(["b"], config.Profiles.Single().Paddocks);
        Assert.Equal(0.3, config.LayoutProfiles["s"].Placements["a"].Width);
    }

    [Fact]
    public void CorruptConfig_RecoversFromBackup()
    {
        var store = new ConfigStore(_dir);
        var config = store.Load(out _);
        config.Paddocks[0].Title = "Erste Version";
        store.Save(config);
        config.Paddocks[0].Title = "Zweite Version";
        store.Save(config); // backs up "Erste Version"

        File.WriteAllText(store.ConfigPath, "{ kaputt");
        var recovered = new ConfigStore(_dir).Load(out var warning);

        Assert.NotNull(warning);
        Assert.Equal("Erste Version", recovered.Paddocks[0].Title);
        Assert.Single(Directory.GetFiles(_dir, "*.broken"));
    }

    [Fact]
    public void Migrate_FixesDuplicateIdsAndMultipleCatchAlls()
    {
        const string json = """
            { "paddocks": [ { "id": "a", "isCatchAll": true }, { "id": "a", "isCatchAll": true }, { "kind": "widget", "isCatchAll": true } ] }
            """;
        var config = ConfigStore.Parse(json);
        Assert.Equal(3, config.Paddocks.Select(f => f.Id).Distinct().Count());
        Assert.Single(config.Paddocks, f => f.IsCatchAll);
        Assert.Equal("homelab", config.Paddocks[2].PluginId);
        Assert.NotNull(config.Paddocks[2].PluginSettings);
    }

    [Fact]
    public void Schema1Widget_IsMigratedToHomelabPlugin()
    {
        const string json = """
            { "schemaVersion": 1, "paddocks": [ { "id": "w", "kind": "widget",
              "widget": { "probeIntervalSeconds": 45, "targets": [ { "name": "NAS", "kind": "tcp", "address": "nas:445" } ] } } ] }
            """;
        var paddock = ConfigStore.Parse(json).Paddocks.Single();
        Assert.Equal(PaddockKind.Plugin, paddock.Kind);
        Assert.Equal("homelab", paddock.PluginId);
        Assert.Null(paddock.Widget);
        var settings = WidgetSettings.Read<Widgets.HomelabConfig>(paddock.PluginSettings);
        Assert.Equal(45, settings.ProbeIntervalSeconds);
        Assert.Equal(Widgets.ProbeKind.Tcp, settings.Targets.Single().Kind);
    }

    [Fact]
    public void Defaults_NeedNoPlugin_AndRoundTrip()
    {
        new ConfigStore(_dir).Load(out _);
        var reloaded = new ConfigStore(_dir).Load(out var warning);
        Assert.Null(warning);
        Assert.Equal(4, reloaded.Paddocks.Count);
        Assert.DoesNotContain(reloaded.Paddocks, f => f.Kind == PaddockKind.Plugin);
        Assert.Empty(reloaded.Settings.Plugins);
    }

    [Fact]
    public void NewerSchema_IsRejected_NotSilentlyDowngraded()
    {
        Assert.Throws<InvalidDataException>(() => ConfigStore.Parse("""{ "schemaVersion": 99 }"""));
    }
}

public class PruneMissingTests
{
    private static PaddockConfig WithItems(params string[] items) => new() { Items = [.. items] };

    [Fact]
    public void DeletedFiles_AreForgotten_InFoldersThatWereRead()
    {
        var paddock = WithItems(@"C:\desk\here.txt", @"C:\desk\gone.txt");
        Assert.Equal(1, AssignmentResolver.PruneMissing([paddock], new HashSet<string>(DesktopItem.PathComparer) { @"C:\desk\here.txt" }, [@"c:\Desk\"]));
        Assert.Equal([@"C:\desk\here.txt"], paddock.Items);
    }

    [Fact]
    public void UnreachableDesktop_KeepsItsAssignments()
    {
        // The user's desktop is on a share that is offline; only the public desktop could be read.
        var paddock = WithItems(@"\\server\user\Desktop\a.pdf", @"C:\public\gone.lnk");
        Assert.Equal(1, AssignmentResolver.PruneMissing([paddock], new HashSet<string>(DesktopItem.PathComparer), [@"C:\public"]));
        Assert.Equal([@"\\server\user\Desktop\a.pdf"], paddock.Items);
    }
}
