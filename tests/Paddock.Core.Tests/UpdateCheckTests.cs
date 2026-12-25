using Paddock.Core.Updates;

namespace Paddock.Core.Tests;

public class UpdateCheckTests
{
    [Theory]
    [InlineData("v0.3.4", "0.3.4.0")]
    [InlineData("0.4", "0.4.0.0")]
    [InlineData("V1.2.3", "1.2.3.0")]
    public void ParseTag_ReadsVersions(string tag, string expected) =>
        Assert.Equal(Version.Parse(expected), UpdateCheck.ParseTag(tag));

    [Theory]
    [InlineData("v0.4.0-beta.1")]
    [InlineData("latest")]
    [InlineData("v1")]
    [InlineData("")]
    [InlineData(null)]
    public void ParseTag_RejectsPrereleasesAndJunk(string? tag) => Assert.Null(UpdateCheck.ParseTag(tag));

    private static string Answer(string tag, string url = "https://github.com/smaxxup/Paddock/releases/tag/v0.3.5", bool prerelease = false) =>
        $$"""{ "tag_name": "{{tag}}", "html_url": "{{url}}", "draft": false, "prerelease": {{(prerelease ? "true" : "false")}}, "assets": [] }""";

    [Fact]
    public void Parse_ComparesWithInstalledVersion()
    {
        var release = UpdateCheck.Parse(Answer("v0.3.5"))!;
        Assert.True(UpdateCheck.IsNewer(release, new Version(0, 3, 4, 0)));
        Assert.False(UpdateCheck.IsNewer(release, new Version(0, 3, 5)));     // 0.3.5 == 0.3.5.0
        Assert.False(UpdateCheck.IsNewer(release, new Version(0, 4, 0, 0)));
        Assert.Equal("https://github.com/smaxxup/Paddock/releases/tag/v0.3.5", release.PageUrl);
    }

    [Theory]
    [InlineData("https://evil.example.com/smaxxup/Paddock/releases/tag/v0.3.5")]
    [InlineData("https://github.com/someone/else/releases/tag/v0.3.5")]
    [InlineData("javascript:alert(1)")]
    public void Parse_OnlyAcceptsThisRepositorysReleasePage(string url) =>
        Assert.Null(UpdateCheck.Parse(Answer("v0.3.5", url)));

    [Fact]
    public void Parse_IgnoresPrereleasesAndBrokenAnswers()
    {
        Assert.Null(UpdateCheck.Parse(Answer("v0.3.5", prerelease: true)));
        Assert.Null(UpdateCheck.Parse("{ \"message\": \"Not Found\" }"));
        Assert.Null(UpdateCheck.Parse("<html>"));
        Assert.Null(UpdateCheck.Parse("[]"));
    }
}
