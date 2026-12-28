# Writing widget plugins

A paddock can show a **widget** instead of desktop icons. Widgets are provided by plugins: .NET class libraries that
implement a small interface from `Paddock.Plugins.Abstractions`. The built-in widgets (homelab, calendar, json, …)
use exactly the same API; their sources in [`plugins/`](../plugins) are further examples.

The API is defined in a single file:
[`src/Paddock.Plugins.Abstractions/IWidgetPlugin.cs`](../src/Paddock.Plugins.Abstractions/IWidgetPlugin.cs).

A complete sample project to copy from is in [`samples/Paddock.SamplePlugin`](../samples/Paddock.SamplePlugin).

> **Security:** plugins run **inside the Paddock process with your full user rights**. A plugin can read and delete
> your files, access the network and read other plugins' decrypted settings. Only install plugins whose source you
> trust. Paddock does not sandbox or sign-check plugins.

## Contents

- [Overview](#overview)
- [Create the project](#create-the-project)
- [plugin.json](#pluginjson)
- [The interfaces](#the-interfaces)
- [Threading rules](#threading-rules)
- [Pausing (gaming mode, hidden paddocks)](#pausing-gaming-mode-hidden-paddocks)
- [Settings and secrets](#settings-and-secrets)
- [Theme, logging, notifications](#theme-logging-notifications)
- [Complete example: a clock](#complete-example-a-clock)
- [Deploying](#deploying)
- [Debugging](#debugging)
- [Guidelines](#guidelines)

## Overview

```
IWidgetPlugin   one per plugin type – metadata, default settings, factory
   └─ Create(IWidgetContext) ──► IWidget   one per paddock that shows this widget
                                     └─ View : FrameworkElement   (WPF content below the title bar)
IWidgetContext  services Paddock gives each widget: settings, HttpClient, Dispatcher, theme, log, notify, open
```

A plugin is a folder in `%APPDATA%\Paddock\plugins\` (or `plugins\` next to `Paddock.exe`) with a
[`plugin.json`](#pluginjson) and the DLL it names. Paddock creates every **public, non-abstract** type in that DLL that
implements `IWidgetPlugin`. The plugin's `Id` is stored in `config.json` as
`pluginId`, its settings as `pluginSettings` of the paddock.

## Create the project

A plugin is a class library targeting `net10.0-windows` with WPF enabled:

```powershell
dotnet new wpflib -n Paddock.ClockPlugin -f net10.0
```

`Paddock.ClockPlugin.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Copies your own NuGet dependencies to the output folder so they can be deployed next to the plugin. -->
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>

  <ItemGroup>
    <!-- Compile against the abstractions, but do NOT ship them: Paddock provides its own copy at runtime. -->
    <ProjectReference Include="..\Paddock\src\Paddock.Plugins.Abstractions\Paddock.Plugins.Abstractions.csproj">
      <Private>false</Private>
      <ExcludeAssets>runtime</ExcludeAssets>
    </ProjectReference>
  </ItemGroup>

</Project>
```

If you do not have the Paddock sources, reference the DLL instead (it ships next to `Paddock.exe` in builds that are
not single-file, and is produced by `dotnet build src/Paddock.Plugins.Abstractions`):

```xml
<ItemGroup>
  <Reference Include="Paddock.Plugins.Abstractions">
    <HintPath>lib\Paddock.Plugins.Abstractions.dll</HintPath>
    <Private>false</Private>
  </Reference>
</ItemGroup>
```

Do **not** copy `Paddock.Plugins.Abstractions.dll` into your plugin folder – two copies of the interface assembly
would make your types invisible to Paddock.

## plugin.json

Lies next to the plugin's DLL. Paddock reads it to list the plugin without running its code.

```json
{
  "id": "clock",
  "name": "Clock",
  "description": "Time and date.",
  "version": "1.0.0",
  "api": "1.1",
  "author": "You",
  "assembly": "Paddock.ClockPlugin.dll"
}
```

| Field | Description |
|---|---|
| `id` | Lowercase letters, digits, `.`, `_` and `-`. Name of the folder the plugin is installed to. |
| `name`, `description`, `author` | Shown on the settings page and before installing. |
| `version` | Your version. If the same id exists twice, the higher version is used. |
| `api` | Version of `Paddock.Plugins.Abstractions` you compiled against (major.minor). A Paddock with an older API refuses the plugin. |
| `assembly` | File name of the DLL with your `IWidgetPlugin`. |
| `translations` | *(optional)* Name and description in other languages, e.g. `{ "de": { "name": "Uhr", "description": "Uhrzeit und Datum." } }`. Paddock asks for `de` or `en`; what is missing falls back to the texts above. |
| `widgets` | *(optional)* Ids of all widgets in the DLL if there are several or the id differs. Default: `[id]`. |

In the project file: `<None Update="plugin.json" CopyToOutputDirectory="PreserveNewest" />`.

Plugins without a `plugin.json` still work, but are always on, do not appear on the settings page, and keep their files locked
while Paddock runs.

## The interfaces

### IWidgetPlugin

| Member | Description |
|---|---|
| `string Id` | Stable id stored in `config.json`, e.g. `"homelab"`. Lowercase, no spaces. Never change it after release. Built-in ids are reserved (`bambu`, `calendar`, `games`, `homeassistant`, `homelab`, `json`, `media`, `recent`, `script`, `system-usage`, `tasks`). |
| `string DisplayName` | Name shown in menus. |
| `string Description` | One sentence describing the widget. |
| `JsonObject CreateDefaultSettings()` | Settings a new widget starts with. Shown in the settings editor, so make them self-explanatory. |
| `IReadOnlyList<string> SecretSettings` | *(optional)* Top-level setting names that hold secrets – a string, or an array of strings (each element is encrypted). Paddock encrypts them when saving. Default: none. |
| `string SettingsHelp` | *(optional)* Short help text shown above the settings editor. |
| `IWidget Create(IWidgetContext context)` | Creates one widget instance. Called on the UI thread. |
| `bool HasSettingsDialog` | *(optional)* `true` if you provide your own settings dialog in `EditSettings`. Default: `false` (Paddock's JSON editor). |
| `JsonObject? EditSettings(JsonObject current, Window? owner)` | *(optional)* Your own settings dialog, used when `HasSettingsDialog` is `true`. Return the new settings, or `null` if the user cancelled. Called on the UI thread with a **copy** of the current settings. |

### IWidget

| Member | Description |
|---|---|
| `FrameworkElement View` | The WPF content shown below the paddock's title bar. Create it once; Paddock hosts it. |
| `void ApplySettings(JsonObject settings)` | The user edited the settings. Apply them without recreating the widget if possible. |
| `void SetPaused(bool paused)` | *(optional)* `true` while a fullscreen game runs or the paddock is hidden. Stop polling and animations; resume and refresh once when it becomes `false`. |
| `void Dispose()` | The paddock was deleted, the config reloaded or Paddock exits. Stop timers, cancel requests, unsubscribe events. |

### IWidgetValues (optional)

Implement it on your widget class to show your values elsewhere too – on Stream Deck keys via the
[Paddock plugin](../streamdeck/README.md) and in the [remote control state](remote-control.md).

```csharp
private sealed class Widget : IWidget, IWidgetValues
{
    public IReadOnlyList<WidgetValue> Values =>
        [new WidgetValue("temp", "Temperatur", $"{_temp:0.0} °C", _temp > 30 ? WidgetLevel.Warning : WidgetLevel.None)];
    // …
}
```

| `WidgetValue` field | Meaning |
|---|---|
| `Key` | Stable id within your widget (it is stored in Stream Deck keys), e.g. a path or entity id. |
| `Label`, `Text` | Short name and the value as shown, with unit. |
| `Level` | `None`, `Ok` (green), `Warning` (yellow), `Critical` (red). |
| `Progress` | 0…1 for a progress bar, else `null`. |

`Values` is read on the UI thread about once a second while something listens – return what you already have, never
start a request there.

### IWidgetContext

| Member | Description |
|---|---|
| `JsonObject Settings` | Current settings. Secret values are still **encrypted** – use `Unprotect`. |
| `HttpClient Http` | Shared `HttpClient` with connection pooling and sensible timeouts. **Do not dispose it** and do not change its default headers; set per-request headers on an `HttpRequestMessage`. |
| `Dispatcher Dispatcher` | The UI dispatcher. |
| `string DataDirectory` | A folder for this widget's caches (created for you). |
| `IWidgetTheme Theme` | Brushes: `Foreground`, `Accent`, `Ok`, `Warning`, `Critical`, `Muted`. |
| `string? Unprotect(string? value)` | Decrypts a secret setting value; plain values are returned unchanged. |
| `void SaveSettings(JsonObject settings)` | Persists changed settings to `config.json` (e.g. a ticked to-do item, a cached token). |
| `void Log(string message)` | Writes to `paddock.log`, prefixed with your widget. |
| `void Notify(string title, string text)` | Windows notification from Paddock's tray icon. Use sparingly. |
| `void Open(string target)` | Opens a file, folder or URL with the default handler. |
| `string ExpandPath(string path)` | *(1.1)* Replaces environment variables and folder names such as `{Documents}` or `{Downloads}`. |
| `void RequestIcon(string path, int sizePx, Action<ImageSource> deliver)` | *(1.1)* Loads the icon of a file or folder in the background; `deliver` runs on the UI thread. |

## Threading rules

Paddock is a WPF application with one UI thread.

1. `IWidgetPlugin.Create`, `IWidget.ApplySettings`, `SetPaused`, `Dispose` and `EditSettings` are called **on the UI
   thread**.
2. `View` and everything in it may only be touched **on the UI thread**.
3. **Never block the UI thread.** No `.Result`, `.Wait()`, `Thread.Sleep`, synchronous file or network I/O that may
   take more than a few milliseconds. A blocked UI thread freezes all paddocks.
4. Use `async`/`await` for I/O. If you start the `await` on the UI thread, the code after it continues on the UI thread,
   so you can update the view directly.
5. Code that runs on a thread-pool thread (`Task.Run`, `System.Threading.Timer`, event callbacks of
   `FileSystemWatcher`, …) must marshal UI updates through `context.Dispatcher`:
   ```csharp
   _ = context.Dispatcher.InvokeAsync(() => _label.Text = text);
   ```
6. For periodic work prefer a `DispatcherTimer` (ticks on the UI thread) plus `async` I/O.
7. Catch exceptions in your own async code and show an error state in the widget. Unhandled exceptions are logged by
   Paddock, but your widget will look stuck.

```csharp
private async Task RefreshAsync()          // called from a DispatcherTimer tick → UI thread
{
    _cts?.Cancel();
    _cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    try
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _url);
        request.Headers.Add("Authorization", "Bearer " + _context.Unprotect(_token));
        using var response = await _context.Http.SendAsync(request, _cts.Token);  // UI thread is free meanwhile
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(_cts.Token);
        _value.Text = Parse(json);                                                // back on the UI thread
    }
    catch (OperationCanceledException) { /* superseded or timed out */ }
    catch (Exception ex)
    {
        _value.Text = "–";
        _context.Log($"Refresh failed: {ex.Message}");
    }
}
```

## Pausing (gaming mode, hidden paddocks)

When the user starts a fullscreen game or presentation (see *gaming mode*), hides all paddocks or
switches to a profile that does not show your paddock, Paddock calls `SetPaused(true)`. Then:

- stop timers and animations,
- cancel running requests,
- do not show notifications unless they are important.

On `SetPaused(false)` refresh once immediately and restart your timers. A paused widget should use no CPU and no network.

## Settings and secrets

Settings are a free-form `JsonObject` stored in the paddock's `pluginSettings`. Recommendations:

- Use camelCase names and simple types. Provide every key in `CreateDefaultSettings()` so users can see what exists.
- Read defensively – users edit JSON by hand: missing keys, wrong types, `null`.
- Validate ranges (e.g. clamp intervals to a sensible minimum, so nobody polls a server every 100 ms).
- Paths should support Paddock's tokens such as `{Documents}`: use `context.ExpandPath`.
- With a settings class of your own, `WidgetSettings.Read<T>(json)` and `WidgetSettings.Write(value)` *(1.1)* convert in the
  format of `config.json` (camelCase, enums as text). `Read` throws a `JsonException` for values of the wrong type.

**Secrets** (passwords, API keys, tokens):

1. List the top-level setting names in `SecretSettings`:
   ```csharp
   public IReadOnlyList<string> SecretSettings => ["apiKey"];
   ```
2. Paddock encrypts these values with Windows DPAPI (scope: current user) when it saves `config.json`. The encrypted
   value can only be decrypted by the same Windows user on the same machine – copying the config to another PC requires
   re-entering the secret.
3. In your widget, always pass the value through `context.Unprotect(...)` before using it. Plain (not yet encrypted)
   values are returned unchanged, so this works for freshly typed values as well. In a settings dialog, where there is no
   context, use `WidgetSettings.Unprotect` *(1.1)*.
4. Never log secrets and never put them into URLs if the service offers a header instead.

Only top-level string values are covered. Nested secrets (e.g. inside an array) are **not** encrypted – flatten them.

## Theme, logging, notifications

- Use `context.Theme` brushes instead of hard-coded colours so the widget matches the user's theme:
  `Foreground` for text, `Muted` for secondary text, `Accent` for highlights, `Ok` / `Warning` / `Critical` for states.
- Keep the background transparent – the paddock draws it.
- Size your layout for small paddocks (about 250×150 DIP) and let it stretch. Use a `ScrollViewer` for lists.
- `context.Log` writes to `paddock.log`; include enough detail to diagnose problems but no secrets.
- `context.Notify` shows a Windows notification. Rate-limit it (e.g. only on state changes).

## Complete example: a clock

[`samples/Paddock.SamplePlugin`](../samples/Paddock.SamplePlugin) shows the time and date. It is built together with
Paddock, so it always matches the current API:

- [`ClockPlugin.cs`](../samples/Paddock.SamplePlugin/ClockPlugin.cs) – the `IWidgetPlugin`: id, name, default settings.
- [`ClockWidget.cs`](../samples/Paddock.SamplePlugin/ClockWidget.cs) – the `IWidget`: view with theme brushes, a timer
  that stops while paused, settings that tolerate wrong input, clean-up in `Dispose`, and `IWidgetValues` for
  Stream Deck keys.

The resulting paddock entry in `config.json`:

```json
{
  "title": "Clock",
  "kind": "Plugin",
  "pluginId": "clock",
  "pluginSettings": { "format": "HH:mm", "showDate": true }
}
```

## Deploying

Build and zip the output: `plugin.json`, your DLL and its own dependencies, **without** `Paddock.Plugins.Abstractions.dll`.

```powershell
dotnet build -c Release
Get-ChildItem .\bin\Release\net10.0-windows -Exclude Paddock.Plugins.Abstractions.dll, *.pdb |
    Compress-Archive -DestinationPath .\clock-1.0.0.zip -Force
```

Then *Settings … → Plugins → Install plugin …*. The widget appears in the menus for new widgets at once; check
`paddock.log` if it does not. Installing a higher version over it works the same way, but takes effect after the next start of
Paddock, because .NET cannot replace code that is already loaded.

Unpacking the files into `%APPDATA%\Paddock\plugins\<id>\` by hand works too; restart Paddock afterwards.

To distribute a plugin, publish the source and the zip. Tell users what the plugin accesses
(network hosts, files, processes).

## Debugging

- Start Paddock with a separate config so your experiments do not touch your real layout:
  `Paddock.exe --config "%TEMP%\paddock-dev" --keep-explorer-icons`.
- In Visual Studio / Rider: set your plugin project's debug target to `Paddock.exe` with those arguments, and copy the
  build output to the plugin folder in a post-build step.
- Everything your plugin logs, and every exception Paddock catches from it, ends up in `paddock.log` in the config folder.

## Guidelines

- Language: Paddock sets `CultureInfo.CurrentUICulture` (and the default for new threads) to German or English, so `.resx` files or a
  simple check of `TwoLetterISOLanguageName` work. When the user switches the language, all widgets are created again. Format
  numbers and dates with `CurrentCulture`, the region set in Windows.
- Do not rely on `Assembly.Location`: plugins with a `plugin.json` are loaded from memory, so it is empty. Embed resources, or
  use `DataDirectory` for your own files.
- Poll no more often than necessary (default ≥ 30 s for network checks) and respect `SetPaused`.
- Keep startup fast: do not load data in `Create` synchronously; show a placeholder and load asynchronously.
- Dispose everything in `Dispose` – widgets are recreated when the config is reloaded.
- Handle offline / unreachable services gracefully and show *when* data is stale.
- Use `context.Http`, not your own `HttpClient` per request.
- Do not write outside `DataDirectory` unless that is the purpose of the widget (e.g. a tasks file the user chose).
- The abstractions assembly is versioned (`1.1.0`). Paddock aims to keep it backward compatible; new members get default
  implementations.
