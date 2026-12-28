using System.Diagnostics;
using System.Text;
using Paddock.Plugins;
using Paddock.Widgets;

namespace Paddock.Core.Tests;

public class ScriptTests
{
    private static readonly TimeSpan Enough = TimeSpan.FromSeconds(30);

    private static Task<ScriptResult> Cmd(string line, TimeSpan? timeout = null, CancellationToken ct = default) =>
        ScriptRunner.RunAsync("cmd", $"/d /c {line}", timeout ?? Enough, ct);

    [Fact]
    public void Output_Items()
    {
        var (rows, text) = ScriptOutput.Parse("""{"items":[{"label":"Backup","value":"OK","state":"ok","detail":"vor 2 h"},{"label":"Disk","value":91,"state":"crit","progress":0.91}]}""");
        Assert.Null(text);
        Assert.Equal([new("Backup", "OK", WidgetLevel.Ok, "vor 2 h"), new ScriptRow("Disk", "91", WidgetLevel.Critical, null, 0.91)], rows);
    }

    [Theory]
    [InlineData("""{"text":"Hallo"}""", "Hallo")]
    [InlineData("kein json\n", "kein json")]
    [InlineData("[1,2]", "[1,2]")]
    [InlineData("42", "42")]
    [InlineData("""{"other":1}""", """{"other":1}""")]
    [InlineData("", "(keine Ausgabe)")]
    public void Output_TextAndGarbage(string stdout, string expected) => Assert.Equal(expected, ScriptOutput.Parse(stdout).Text);

    [Fact]
    public void Output_OneItemWithoutListAndOddProgress()
    {
        Assert.Equal("Backup", Assert.Single(ScriptOutput.Parse("""{"items":{"label":"Backup","value":"OK"}}""").Rows).Label);
        var rows = ScriptOutput.Parse("""{"items":[{"progress":7},{"progress":"x"},{"progress":null},3]}""").Rows;
        Assert.Equal([1, null, null], rows.Select(r => r.Progress));
    }

    [Fact]
    public void Output_IsLimited()
    {
        Assert.True(ScriptOutput.Parse(new string('x', 50_000)).Text!.Length < 2100);
        Assert.Equal(100, ScriptOutput.Parse($$"""{"items":[{{string.Join(',', Enumerable.Repeat("{}", 500))}}]}""").Rows.Count);
    }

    [Fact]
    public void Values_HaveUniqueKeys()
    {
        var rows = new ScriptRow[] { new("Disk", "1", WidgetLevel.None), new("Disk", "2", WidgetLevel.None) };
        Assert.Equal(["Disk", "Disk#2"], ScriptOutput.Values(rows, null).Select(v => v.Key));
        Assert.Equal("eins", Assert.Single(ScriptOutput.Values([], "eins\nzwei")).Text);
    }

    [Fact]
    public void Decode_Utf8AndConsoleCodePage()
    {
        Assert.Equal("Müll", ScriptOutput.Decode(Encoding.UTF8.GetBytes("Müll")));
        // 0x81 is ü in the code pages 437 and 850 of western Windows consoles
        if (System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage is 437 or 850)
            Assert.Equal("Müll", ScriptOutput.Decode([(byte)'M', 0x81, (byte)'l', (byte)'l']));
    }

    [Fact]
    public async Task Run_FileWithSpacesInItsPath()
    {
        var folder = Directory.CreateTempSubdirectory("paddock script ").FullName;
        try
        {
            foreach (var (name, code) in new[] { ("mein status.ps1", "Write-Output 'Grüße'"), ("mein status.cmd", "@echo Hallo") })
            {
                var file = Path.Combine(folder, name);
                File.WriteAllText(file, code, new UTF8Encoding(encoderShouldEmitUTF8Identifier: name.EndsWith("ps1")));
                var (command, arguments) = ScriptOutput.CommandFor(file);
                var result = await ScriptRunner.RunAsync(command, arguments, Enough, default);
                Assert.Equal((0, name.EndsWith("ps1") ? "Grüße" : "Hallo"), (result.ExitCode, result.Output.Trim()));
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task Run_ReportsExitCodeAndErrors()
    {
        var result = await Cmd("echo kaputt 1>&2 & exit 3");
        Assert.Equal((3, "kaputt"), (result.ExitCode, result.Errors.Trim()));
    }

    [Fact]
    public async Task Run_MissingProgramIsExplained() =>
        Assert.Contains("gibt-es-nicht", (await Assert.ThrowsAsync<ScriptException>(() => ScriptRunner.RunAsync("gibt-es-nicht.exe", "", Enough, default))).Message);

    [Fact]
    public async Task Run_InputIsEmptyInsteadOfWaiting() => Assert.Equal(1, (await Cmd("set /p x= & exit 1")).ExitCode);

    [Fact]
    public async Task Run_TimeoutEndsTheWholeTree()
    {
        var port = $"-n {Random.Shared.Next(1000, 9999)}"; // recognisable command line of the grandchild
        var watch = Stopwatch.StartNew();
        await Assert.ThrowsAsync<ScriptException>(() => Cmd($"ping {port} 127.0.0.1", TimeSpan.FromSeconds(1)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
        var left = await ScriptRunner.RunAsync("powershell", $"-NoProfile -Command \"@(Get-CimInstance Win32_Process -Filter \\\"Name='ping.exe'\\\" | Where-Object CommandLine -like '*{port}*').Count\"", Enough, default);
        Assert.Equal("0", left.Output.Trim());
    }

    [Fact]
    public async Task Run_CancelEndsAtOnce()
    {
        using var cts = new CancellationTokenSource(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Cmd("ping -n 30 127.0.0.1", ct: cts.Token));
    }

    [Fact]
    public async Task Run_TooMuchOutputIsRefused() =>
        await Assert.ThrowsAsync<ScriptException>(() => ScriptRunner.RunAsync("powershell", "-NoProfile -Command \"[Console]::Out.Write('x' * 3000000)\"", Enough, default));

    [Fact]
    public void NewWidget_RunsNothing() => Assert.Equal("", new ScriptWidgetConfig().Command);
}
