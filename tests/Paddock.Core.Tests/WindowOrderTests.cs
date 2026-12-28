using Paddock.Core.Layout;

namespace Paddock.Core.Tests;

public class WindowOrderTests
{
    private static OrderedWindow App(string name, int x = 0) => new(name, false, true, new PixelRect(x, 0, 100, 100));
    private static OrderedWindow Pad(int x = 0) => new("HwndWrapper[Paddock;;1]", true, false, new PixelRect(x, 0, 100, 100));

    [Theory]
    [InlineData(0u, "0")]
    [InlineData(0x13u, "NOSIZE|NOMOVE|NOACTIVATE")]
    [InlineData(0x1804u, "NOZORDER|0x1800")]
    public void Flags(uint flags, string text) => Assert.Equal(text, WindowOrder.Flags(flags));

    [Theory]
    [InlineData("HwndWrapper[Geheim.exe;;4711]", "HwndWrapper")] // contains the program's file name
    [InlineData("Afx:00400000:0", "Afx")]
    [InlineData("Chrome_WidgetWin_1", "Chrome_WidgetWin_1")]
    public void ShortClass(string name, string expected) => Assert.Equal(expected, WindowOrder.ShortClass(name));

    [Fact]
    public void CoveredByPaddocks_OnlyOverlappingApplicationWindowsBehindAPaddock()
    {
        var shell = App("Progman") with { Ordinary = false };
        Assert.Empty(WindowOrder.CoveredByPaddocks([App("A"), App("B"), Pad(), shell]));
        Assert.Equal(["B"], WindowOrder.CoveredByPaddocks([App("A"), Pad(), App("B"), App("Elsewhere", x: 100), shell]));
    }

    [Fact]
    public void StaysInPlace_OnlyDirectlyAboveTheDesktop()
    {
        const LowerWindow app = LowerWindow.Application, desktop = LowerWindow.Desktop, other = LowerWindow.Other;
        Assert.True(WindowOrder.StaysInPlace(false, [desktop]));
        Assert.True(WindowOrder.StaysInPlace(false, [other, other, desktop, app])); // hidden windows and other paddocks in between
        Assert.False(WindowOrder.StaysInPlace(true, [other, desktop])); // Win+D: follow the desktop
        Assert.False(WindowOrder.StaysInPlace(false, [other, app, desktop])); // in front of an application: may go down again
        Assert.False(WindowOrder.StaysInPlace(false, [other, app])); // behind the desktop: must be able to come back
        Assert.False(WindowOrder.StaysInPlace(false, []));
    }

    [Fact]
    public void RepeatFilter_WritesALineOnceUntilReset()
    {
        var filter = new RepeatFilter();
        Assert.Equal([true, false, true, false], new[] { "a", "a", "b", "a" }.Select(filter.IsNew));
        Assert.Equal(2, filter.Reset());
        Assert.True(filter.IsNew("a"));
        Assert.Equal(0, filter.Reset());
    }
}
