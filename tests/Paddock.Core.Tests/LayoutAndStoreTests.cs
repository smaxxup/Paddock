using System.Text.Json;
using Paddock.Core.Config;
using Paddock.Core.Layout;
using Paddock.Core.Model;

namespace Paddock.Core.Tests;

public class LayoutAndStoreTests
{
    [Fact]
    public void Snapshots_InTheSameSecond_AreAllKept()
    {
        var dir = Directory.CreateTempSubdirectory("paddock-snap").FullName;
        try
        {
            var store = new ConfigStore(dir);
            Assert.Equal(5, Enumerable.Range(0, 5).Select(_ => store.CreateSnapshot(DefaultConfig.Create(), "Test")).Distinct().Count());
            Assert.Equal(5, store.ListBackups().Count(b => b.IsSnapshot));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(300, 300)] // free space below
    [InlineData(5000, 595)] // up to the paddock below, minus the gap
    [InlineData(10, LayoutResolver.MinHeight)]
    public void FitHeight_GrowsDownToTheNextPaddock(int wanted, int expected)
    {
        PixelRect[] others = [new(200, 700, 300, 100), new(600, 200, 300, 100), new(100, 0, 300, 90)]; // below, beside, above
        var rect = LayoutResolver.FitHeight(new PixelRect(100, 100, 300, 200), wanted, others, new PixelRect(0, 0, 2000, 1000), gap: 5);
        Assert.Equal(new PixelRect(100, 100, 300, expected), rect);
        Assert.Equal(900, LayoutResolver.FitHeight(rect, 5000, [], new PixelRect(0, 0, 2000, 1000)).Height); // up to the screen edge
    }

    [Fact]
    public void View_IsStoredAsText()
    {
        var config = DefaultConfig.Create();
        config.Paddocks[3].View = PaddockView.List;
        var json = JsonSerializer.Serialize(config, ConfigStore.JsonOptions);
        Assert.Contains("\"view\": \"List\"", json);
        Assert.Equal(PaddockView.List, ConfigStore.Parse(json).Paddocks[3].View);
        Assert.Equal(PaddockView.Icons, ConfigStore.Parse("""{ "paddocks": [{ "kind": "Folder" }] }""").Paddocks[0].View);
    }
}
