using System.Text.Json.Nodes;
using Paddock.Core.Control;

namespace Paddock.Core.Tests;

public class ControlProtocolTests
{
    [Theory]
    [InlineData(new[] { "--toggle" }, """{"cmd":"toggle"}""")]
    [InlineData(new[] { "--config", "C:\\x", "--search" }, """{"cmd":"search"}""")]
    [InlineData(new[] { "--profile", "Arbeit" }, """{"cmd":"profile","name":"Arbeit"}""")]
    [InlineData(new[] { "--profile" }, """{"cmd":"profile","name":null}""")]
    [InlineData(new[] { "--collapse", "Downloads" }, """{"cmd":"collapse","paddock":"Downloads"}""")]
    public void FromCommandLine_BuildsRequests(string[] args, string expected) =>
        Assert.Equal(expected, ControlProtocol.FromCommandLine(args)!.ToJsonString());

    [Fact]
    public void FromCommandLine_NormalStartHasNoCommand()
    {
        Assert.Null(ControlProtocol.FromCommandLine([]));
        Assert.Null(ControlProtocol.FromCommandLine(["--portable", "--keep-explorer-icons"]));
        Assert.Null(ControlProtocol.FromCommandLine(["--collapse"])); // which paddock?
    }

    [Theory]
    [InlineData("""{"cmd":"toggle"}""", true)]
    [InlineData("""{"cmd":"rm -rf"}""", false)]
    [InlineData("""{"cmd":42}""", false)]
    [InlineData("""{"cmd":"collapse"}""", false)]
    [InlineData("""{"cmd":"collapse","paddock":"Spiele"}""", true)]
    public void Validate_OnlyKnownCommands(string json, bool valid) =>
        Assert.Equal(valid, ControlProtocol.Validate((JsonObject)JsonNode.Parse(json)!) is null);

    [Fact]
    public void FindPaddock_ByIdThenTitle()
    {
        PaddockState[] paddocks = [new("a1", "Downloads", "Folder", false, true), new("b2", "Spiele", "Plugin", true, true)];
        Assert.Equal("b2", ControlProtocol.FindPaddock(paddocks, "b2")!.Id);
        Assert.Equal("b2", ControlProtocol.FindPaddock(paddocks, " spiele ")!.Id);
        Assert.Null(ControlProtocol.FindPaddock(paddocks, "Nope"));
    }

    [Fact]
    public void PipeName_IsPerUserAndSafe() =>
        Assert.Equal("Paddock-maxmuster", ControlProtocol.PipeName(@"max.muster\.."));
}
