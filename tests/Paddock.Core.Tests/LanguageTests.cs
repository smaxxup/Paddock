using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Paddock.Core.Config;
using Paddock.Core.Control;
using Paddock.Core.Model;
using Paddock.Core.Plugins;
using Paddock.Core.Rules;
using Paddock.Widgets;

namespace Paddock.Core.Tests;

internal static class TestLanguage
{
    /// <summary>The other tests check German messages, whatever the language of the PC (CI runs on an English Windows).</summary>
    [ModuleInitializer]
    internal static void German() => UiLanguages.Apply(UiLanguage.German);
}

/// <summary>The language belongs to the process, so these tests must not run next to others.</summary>
[CollectionDefinition(nameof(LanguageTests), DisableParallelization = true)]
public sealed class LanguageCollection;

[Collection(nameof(LanguageTests))]
public sealed class LanguageTests : IDisposable
{
    public LanguageTests() => UiLanguages.Apply(UiLanguage.English);
    public void Dispose() => UiLanguages.Apply(UiLanguage.German);

    [Theory]
    [InlineData(UiLanguage.Auto, "de-DE", "de-DE")]
    [InlineData(UiLanguage.Auto, "de-AT", "de-AT")]
    [InlineData(UiLanguage.Auto, "en-GB", "en-GB")]
    [InlineData(UiLanguage.Auto, "fr-FR", "en")] // anything but German gets English
    [InlineData(UiLanguage.German, "en-US", "de")]
    [InlineData(UiLanguage.English, "de-DE", "en")]
    public void Language_FollowsWindowsUnlessSet(UiLanguage setting, string windows, string expected) =>
        Assert.Equal(expected, UiLanguages.Resolve(setting, CultureInfo.GetCultureInfo(windows)).Name);

    [Fact]
    public void Setting_DefaultsToAutoAndSurvivesConfigJson()
    {
        Assert.Equal(UiLanguage.Auto, ConfigStore.Parse("""{ "schemaVersion": 2, "settings": {} }""").Settings.Language);
        Assert.Equal(UiLanguage.English, ConfigStore.Parse("""{ "schemaVersion": 2, "settings": { "language": "English" } }""").Settings.Language);
    }

    [Fact]
    public async Task Texts_SwitchOnEveryThread()
    {
        var english = await Task.Run(() => ControlProtocol.Validate(new JsonObject { ["cmd"] = "nope" }));
        UiLanguages.Apply(UiLanguage.German);
        var german = await Task.Run(() => ControlProtocol.Validate(new JsonObject { ["cmd"] = "nope" }));
        Assert.StartsWith("Unknown command", english);
        Assert.StartsWith("Unbekannter Befehl", german);
    }

    [Fact]
    public void FirstRun_GetsEnglishTitles()
    {
        Assert.Equal(["Programs", "Documents", "Desktop", "Downloads"], DefaultConfig.Create().Paddocks.Select(f => f.Title));
        Assert.Contains(FileTypeRules.Groups, g => g.Name == "Images");
    }

    [Fact]
    public void Manifest_UsesTheTranslationAndFallsBack()
    {
        const string json = """
            { "id": "x", "name": "Clock", "description": "Shows the time.", "version": "1.0", "api": "1.1", "assembly": "x.dll",
              "translations": { "de": { "name": "Uhr" } } }
            """;
        Assert.Equal(("Clock", "Shows the time."), (PluginManifest.Parse(json).Name, PluginManifest.Parse(json).Description));
        UiLanguages.Apply(UiLanguage.German);
        Assert.Equal(("Uhr", "Shows the time."), (PluginManifest.Parse(json).Name, PluginManifest.Parse(json).Description));
    }

    [Fact]
    public void OwnPlugins_MatchTheirManifestsInEnglishToo() => PluginTests.CheckOwnManifests();

    [Fact]
    public void HomeAssistantStates_AreCompleteInBothLanguages()
    {
        static object[] Keys(string field) => ((System.Collections.IDictionary)typeof(HomeAssistant)
            .GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Keys.Cast<object>().ToArray();
        Assert.Equal(Keys("GermanStateLabels"), Keys("EnglishStateLabels"));
        Assert.Equal(Keys("GermanBinaryLabels"), Keys("EnglishBinaryLabels"));
    }
}
