using Paddock.Core.Config;
using Paddock.Core.Model;
using Paddock.Core.Rules;

namespace Paddock.Core.Tests;

public class FileTypeRulesTests
{
    private static readonly DateTime Now = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly PaddockConfig _a = new() { Id = "a", Title = "A" };
    private readonly PaddockConfig _b = new() { Id = "b", Title = "B" };
    private readonly PaddockConfig _rest = new() { Id = "rest", IsCatchAll = true };

    private static RuleConfig Rule(string paddock, params RuleCondition[] conditions) => new() { TargetPaddockId = paddock, Conditions = [.. conditions] };

    private string OwnerOf(List<RuleConfig> rules, string name, bool folder = false)
    {
        var path = @"C:\Desk\" + name;
        var item = new DesktopItem(path, name, DesktopItem.KindOf(path, folder), 1, Now, Now);
        return AssignmentResolver.Resolve([item], [_a, _b, _rest], rules, Now).Single(p => p.Value.Count > 0).Key;
    }

    [Fact]
    public void ChosenTypes_GoIntoThePaddock_OthersDoNot()
    {
        var rules = new List<RuleConfig>();
        Assert.True(FileTypeRules.Apply(rules, _a, [".png", ".jpg", FileTypeRules.Folder]));

        Assert.Equal("a", OwnerOf(rules, "Foto.PNG"));
        Assert.Equal("a", OwnerOf(rules, "bild.jpg"));
        Assert.Equal("a", OwnerOf(rules, "Projekt", folder: true));
        Assert.Equal("rest", OwnerOf(rules, "Brief.pdf"));
        Assert.Equal("rest", OwnerOf(rules, "Spiel.lnk"));
        Assert.Equal([".jpg", ".png", "Folder"], FileTypeRules.Selected(rules, "a").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TypeOfAnotherPaddock_IsTakenOver()
    {
        var rules = new List<RuleConfig> { Rule("b", new RuleCondition(ConditionField.Extension, ConditionOp.In, "pdf, .TXT")) };
        Assert.Equal("b", FileTypeRules.TakenByOthers(rules, "a")[".pdf"]);

        FileTypeRules.Apply(rules, _a, [".pdf"]);

        Assert.Equal("a", OwnerOf(rules, "x.pdf"));
        Assert.Equal("b", OwnerOf(rules, "x.txt"));

        FileTypeRules.Apply(rules, _a, [".pdf", ".txt"]);
        Assert.Single(rules); // nothing left for b
    }

    [Fact]
    public void DefaultRules_AreRecognised()
    {
        var config = DefaultConfig.Create();
        string Id(string title) => config.Paddocks.Single(f => f.Title == title).Id;
        Assert.Equal([FileTypeRules.Shortcut], FileTypeRules.Selected(config.Rules, Id("Programme")));
        Assert.Contains(".docx", FileTypeRules.Selected(config.Rules, Id("Dokumente")));
    }

    [Fact]
    public void SeveralTypeRules_BecomeOne_AndEmptySelectionRemovesIt()
    {
        var rules = new List<RuleConfig>
        {
            Rule("a", new RuleCondition(ConditionField.Extension, ConditionOp.Equals, ".pdf")),
            Rule("a", new RuleCondition(ConditionField.Kind, ConditionOp.Equals, "Shortcut")),
        };
        Assert.False(FileTypeRules.Apply(rules, _a, [".pdf", "Shortcut"])); // unchanged: leave the rules as they are
        Assert.Equal(2, rules.Count);

        Assert.True(FileTypeRules.Apply(rules, _a, [".pdf", ".zip"]));
        Assert.Single(rules);
        Assert.Equal("rest", OwnerOf(rules, "Spiel.lnk"));

        Assert.True(FileTypeRules.Apply(rules, _a, []));
        Assert.Empty(rules);
    }

    [Fact]
    public void OtherRules_AreNeverTouched()
    {
        var pdf = new RuleCondition(ConditionField.Extension, ConditionOp.In, ".pdf");
        var recent = Rule("b", pdf, new RuleCondition(ConditionField.AgeDays, ConditionOp.LessThan, "14"));
        var byName = Rule("a", new RuleCondition(ConditionField.Name, ConditionOp.Contains, "Rechnung"));
        var allFiles = Rule("b", new RuleCondition(ConditionField.Kind, ConditionOp.Equals, "File"));
        var disabled = Rule("b", pdf);
        disabled.Enabled = false;
        var move = Rule("b", pdf);
        move.Action = RuleAction.MoveToFolder;
        var rules = new List<RuleConfig> { recent, byName, allFiles, disabled, move };

        Assert.Empty(FileTypeRules.TakenByOthers(rules, "a"));
        Assert.True(FileTypeRules.HasOtherRules(rules, "a"));
        FileTypeRules.Apply(rules, _a, [".pdf"]);
        FileTypeRules.Apply(rules, _a, []);

        Assert.Equal([recent, byName, allFiles, disabled, move], rules);
        Assert.Equal(2, recent.Conditions.Count);
        Assert.Equal(".pdf", disabled.Conditions.Single().Value);
    }

    [Theory]
    [InlineData("stl; *.3MF .gcode", ".stl,.3mf,.gcode")]
    [InlineData("tar.gz, gz", ".gz")]
    [InlineData(" , . , * , a|b ", "")]
    [InlineData(null, "")]
    public void ParseExtensions(string? text, string expected) =>
        Assert.Equal(expected, string.Join(',', FileTypeRules.ParseExtensions(text)));

    [Fact]
    public void Groups_ContainEveryTypeOnce_AndOnlyMatchableOnes()
    {
        var types = FileTypeRules.Groups.SelectMany(g => g.Types).ToList();
        Assert.Equal(types.Count, types.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(types.Where(t => t.StartsWith('.')), t => Assert.Equal([t], FileTypeRules.ParseExtensions(t)));
    }
}
