using Paddock.Core.Import;
using Paddock.Core.Layout;
using Paddock.Core.Model;

namespace Paddock.Core.Tests;

[Collection("Known folders")] // both register a Downloads folder, which is global
public class OrganizerImportTests
{
    // Values in the format the other organizer writes to its registry keys Groups and Icons.
    private const string Programs = @"4|2796|66|1026|229|0|Programs$DEFAULT$` |\\.\DISPLAY1` |0|0|3840|2160|0|0|255|0|` |-1|0|1|0|0|{11111111-1111-4111-8111-111111111111} |0|0|0|";
    private const string Downloads = @"11|3850|58|855|189|0|Downloads` |\\.\DISPLAY2` |3840|0|3840|2160|0|0|255|0|C:\Users\me\Downloads` |-1|0|0|0|0|{22222222-2222-4222-8222-222222222222} |0|0|0|";
    private const string Share = @"19|4192|301|513|116|0|Media`(\\NAS)`(Z:)` |\\.\DISPLAY2` |3840|0|3840|2160|0|0|255|0|Z:\` |-1|0|0|0|0|{33333333-3333-4333-8333-333333333333} |0|0|0|";

    private static readonly KeyValuePair<string, string>[] Icons =
    [
        new(@"::{645FF040-5081-101B-9F08-00AA002F954E}", @"-1|63|2|63|2|0|0|0|\\.\DISPLAY1|1|0|0|x.exe|0|0|0|-1"),
        new(@"::{2CC5CA98-6485-489A-920E-B3E88A6CCCE3}", @"4|2752|64|60|0|0|0|0|\\.\DISPLAY1`|0|0|0|x.exe|0|0|0|0|"),
        new(@"C:\Users\Public\Desktop\Steam.lnk", @"4|3541|181|745|115|0|0|0|\\.\DISPLAY1|6|0|0|x.exe|0|0|0|-1"),
        new(@"C:\Users\Public\Desktop\Google Chrome.lnk", @"4|3370|68|574|2|0|0|0|\\.\DISPLAY1|0|0|0|x.exe|0|0|0|-1"),
        new(@"C:\Users\me\Desktop\Discord.lnk", @"4|3028|68|232|2|0|0|0|\\.\DISPLAY1|0|0|0|x.exe|0|0|0|-1"),
        new(@"C:\Users\me\Desktop\Gone.lnk", @"4|3028|181|232|115|0|0|0|\\.\DISPLAY1|0|0|0|x.exe|0|0|0|-1"),
        new(@"C:\Users\me\Desktop\Loose.txt", @"-1|100|900|0|0|0|0|0|\\.\DISPLAY1|0|0|0|x.exe|0|0|0|-1"),
    ];

    private static readonly MonitorInfo[] TwoUhd =
    [
        new(@"\\.\DISPLAY1", new PixelRect(0, 0, 3840, 2160), new PixelRect(0, 0, 3840, 2112), 1.5, true),
        new(@"\\.\DISPLAY2", new PixelRect(3840, 0, 3840, 2160), new PixelRect(3840, 0, 3840, 2112), 1.5, false),
    ];

    private static OrganizerLayout Layout => OrganizerImport.Parse([Programs, Downloads, Share, "kaputt|1|2"], Icons);

    [Fact]
    public void ParseBox_ReadsTitleRectAndFolder()
    {
        var programs = OrganizerImport.ParseBox(Programs)!;
        Assert.Equal(4, programs.Id);
        Assert.Equal("Programs", programs.Title);
        Assert.Equal(new PixelRect(2796, 66, 1026, 229), programs.Rect);
        Assert.Null(programs.FolderPath);

        var share = OrganizerImport.ParseBox(Share)!;
        Assert.Equal(@"Media (\\NAS) (Z:)", share.Title);
        Assert.Equal(@"Z:\", share.FolderPath);
        Assert.Equal(new PixelRect(3840, 0, 3840, 2160), share.MonitorRect);
    }

    [Fact]
    public void Parse_SkipsBrokenLinesShellObjectsAndLooseIcons()
    {
        var layout = Layout;
        Assert.Equal(3, layout.Boxes.Count);
        Assert.Equal(4, layout.Icons.Count); // no ::{CLSID}, nothing outside a box
        Assert.All(layout.Icons, i => Assert.Equal(4, i.BoxId));
    }

    [Fact]
    public void ToPaddocks_KeepsOrderRowByRow_AndDropsMissingItems()
    {
        var result = OrganizerImport.ToPaddocks(Layout, [4], TwoUhd, path => !path.EndsWith("Gone.lnk"));
        var programs = Assert.Single(result);
        Assert.Equal(PaddockKind.Items, programs.Config.Kind);
        Assert.Equal([@"C:\Users\me\Desktop\Discord.lnk", @"C:\Users\Public\Desktop\Google Chrome.lnk", @"C:\Users\Public\Desktop\Steam.lnk"], programs.Config.Items);
        Assert.Equal(1, programs.SkippedItems);
        Assert.Equal(new PixelRect(2796, 66, 1026, 229), programs.Rect); // same monitors → same pixels
    }

    [Fact]
    public void ToPaddocks_FolderBoxBecomesFolderPaddock()
    {
        var paddock = OrganizerImport.ToPaddocks(Layout, [11], TwoUhd, _ => true).Single();
        Assert.Equal(PaddockKind.Folder, paddock.Config.Kind);
        Assert.Equal(@"C:\Users\me\Downloads", paddock.Config.FolderPath);
        Assert.Empty(paddock.Config.Items);
    }

    [Fact]
    public void FitHeight_GrowsFlatBoxesUntilLabelsFit()
    {
        var flat = new PixelRect(736, 66, 1026, 116); // one icon row at 150 %, no labels
        var grown = OrganizerImport.FitHeight(flat, 4, 48, 1.5, 2160);
        Assert.True(grown.Height >= (30 + 10 + 48 + 54) * 1.5, $"height {grown.Height}");
        Assert.Equal((flat.X, flat.Y, flat.Width), (grown.X, grown.Y, grown.Width));

        var tall = new PixelRect(0, 0, 1026, 900);
        Assert.Equal(tall, OrganizerImport.FitHeight(tall, 4, 48, 1.5, 2160)); // never shrinks
        Assert.Equal(1296, OrganizerImport.FitHeight(flat, 500, 48, 1.5, 2160).Height); // capped, then it scrolls
    }

    [Fact]
    public void Separate_PushesLowerBoxesDown()
    {
        PixelRect[] rects =
        [
            new(3480, 544, 342, 213),  // grown, now reaches into the next one
            new(3480, 714, 342, 366),  // grown as well
            new(3480, 884, 342, 342),
            new(3000, 884, 342, 342),  // beside the column: untouched
        ];
        var result = OrganizerImport.Separate(rects, 8);
        Assert.Equal(544, result[0].Y);
        Assert.Equal(544 + 213 + 8, result[1].Y);
        Assert.Equal(result[1].Bottom + 8, result[2].Y);
        Assert.Equal(884, result[3].Y);
    }

    [Fact]
    public void Tokenize_FollowsMovedKnownFolders()
    {
        PathExpander.Register("Downloads", @"E:\Files\Downloads");
        Assert.Equal("{Downloads}", PathExpander.Tokenize(@"C:\Users\me\Downloads", @"C:\Users\me"));  // stale default location
        Assert.Equal("{Downloads}", PathExpander.Tokenize(@"e:\files\downloads\", @"C:\Users\me"));     // real location
        Assert.Equal(@"Z:\", PathExpander.Tokenize(@"Z:\", @"C:\Users\me"));
    }

    [Fact]
    public void MapRect_ScalesToAnotherResolution()
    {
        MonitorInfo[] fullHd = [new(@"\\.\DISPLAY1", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1, true)];
        var programs = OrganizerImport.ParseBox(Programs)!;
        Assert.Equal(new PixelRect(1398, 33, 513, 114), OrganizerImport.MapRect(programs, fullHd));
        // A box from a second monitor that is gone lands on the primary one.
        var downloads = OrganizerImport.ParseBox(Downloads)!;
        Assert.Equal(new PixelRect(5, 29, 428, 94), OrganizerImport.MapRect(downloads, fullHd));
    }

    [Fact]
    public void ParseSnapshot_ReadsTheSameData()
    {
        var xml = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <SnapshotInfo>
              <Groups>
                <ArrayOfString><string /><string>11</string></ArrayOfString>
                <ArrayOfString><string>0</string><string>{System.Security.SecurityElement.Escape(Programs)}</string></ArrayOfString>
              </Groups>
              <Icons>
                <ArrayOfString><string>C:\Users\me\Desktop\Discord.lnk</string><string>4|3028|68|232|2|0|0|0|\\.\DISPLAY1|0|0|0|x.exe|0|0|0|-1</string></ArrayOfString>
              </Icons>
            </SnapshotInfo>
            """;
        var layout = OrganizerImport.ParseSnapshot(xml);
        Assert.Equal("Programs", Assert.Single(layout.Boxes).Title);
        Assert.Equal(4, Assert.Single(layout.Icons).BoxId);
    }
}
