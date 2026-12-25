# Paddock sample plugin: a clock

A small but complete widget plugin to copy from. It shows the time and date and uses the parts of the API most widgets
need:

| File | Shows |
|---|---|
| [`Paddock.SamplePlugin.csproj`](Paddock.SamplePlugin.csproj) | How to reference the plugin API without shipping it |
| [`plugin.json`](plugin.json) | Describes the plugin to Paddock |
| [`ClockPlugin.cs`](ClockPlugin.cs) | `IWidgetPlugin`: id, name, default settings |
| [`ClockWidget.cs`](ClockWidget.cs) | `IWidget`: view, settings, pausing, clean-up; `IWidgetValues` for Stream Deck keys |

## Try it

Run in this folder:

```powershell
dotnet build -c Release
Get-ChildItem .\bin\Release\net10.0-windows -Exclude Paddock.Plugins.Abstractions.dll, *.pdb |
    Compress-Archive -DestinationPath .\clock-1.0.0.zip -Force
```

In Paddock: *Settings … → Plugins → Install plugin …*, choose the zip, then create *Clock* in the tray menu under
*New widget*. If it is missing, look into `%APPDATA%\Paddock\paddock.log`. The same settings page removes it again.

## Your own plugin

1. Copy this folder and rename the project, the namespace and the classes.
2. Choose your own `Id`, in the code and in `plugin.json`. Two plugins with the same id cannot be loaded together.
3. Outside this repository, adjust the path of the project reference or reference the DLL, see
   [Create the project](../../docs/plugins.md#create-the-project).

The full API description is in [docs/plugins.md](../../docs/plugins.md).
