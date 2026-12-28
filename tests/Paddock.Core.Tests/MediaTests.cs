using Paddock.Widgets;

namespace Paddock.Core.Tests;

public class MediaTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static MediaState State(bool playing, double position, double duration, double rate = 1) =>
        new("app", "Titel", "Band", playing, true, true, true, TimeSpan.FromSeconds(position), TimeSpan.FromSeconds(duration), T0, rate);

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Medienwiedergabe")]
    [InlineData("Chrome", "Google Chrome")]
    [InlineData("MSEdge.Profile2", "Microsoft Edge")]
    [InlineData("308046B0AF4A39CB", "Firefox")]
    [InlineData(@"C:\Tools\foobar2000.exe", "foobar2000")]
    [InlineData("Vendor.CoolPlayer_abc!App", "CoolPlayer")]
    [InlineData("", "")]
    public void AppName_IsReadable(string id, string expected) => Assert.Equal(expected, MediaText.AppName(id));

    [Fact]
    public void Position_RunsOnlyWhilePlayingAndStopsAtTheEnd()
    {
        var later = T0.AddSeconds(10);
        Assert.Equal(40, State(true, 30, 100).PositionAt(later).TotalSeconds);
        Assert.Equal(50, State(true, 30, 100, rate: 2).PositionAt(later).TotalSeconds);
        Assert.Equal(30, State(false, 30, 100).PositionAt(later).TotalSeconds);
        Assert.Equal(1, State(true, 95, 100).ShareAt(later));
    }

    [Fact]
    public void Progress_NotForStreams()
    {
        Assert.False(State(true, 0, 0).HasProgress);
        Assert.False(State(true, 0, 9e8).HasProgress);
        Assert.Equal(0, State(true, 5, 0).ShareAt(T0));
    }

    [Theory]
    [InlineData(5, "0:05")]
    [InlineData(754, "12:34")]
    [InlineData(3725, "1:02:05")]
    public void Time_IsShort(int seconds, string expected) => Assert.Equal(expected, MediaText.Time(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Next_GoesAround()
    {
        string[] apps = ["a", "b"];
        Assert.Equal(["b", "a", "a"], new[] { "a", "b", "gone" }.Select(c => MediaText.Next(apps, c)));
        Assert.Null(MediaText.Next([], "a"));
    }
}
