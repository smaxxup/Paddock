# Paddock

**A lightweight desktop organizer for Windows 10 and 11.** Paddock puts translucent boxes – *paddocks* – on your
desktop. They group your desktop icons, show live views of any folder, or host small widgets (homelab status,
calendar, tasks, game launcher, …).

Paddock runs as its own normal process. It does **not** inject code into `explorer.exe`, does not hook or patch
Explorer, needs no admin rights, sends no telemetry and has no licensing. Everything is stored in one local JSON file
with automatic backups.

> Deutsche Anleitung: [docs/de/Anleitung.md](docs/de/Anleitung.md)

Paddock is an independent open-source project.

---

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Quick start](#quick-start)
- [Build from source](#build-from-source)
- [Configuration overview](#configuration-overview)
- [Widgets and plugins](#widgets-and-plugins)
- [How it works (and why it is safe for Explorer)](#how-it-works-and-why-it-is-safe-for-explorer)
- [FAQ](#faq)
- [Documentation](#documentation)
- [Contributing](#contributing) · [License](#license) · [Disclaimer](#disclaimer)

## Features

**Organizing the desktop**
- **Item paddocks** show desktop files, folders and shortcuts (your desktop *and* the public desktop).
- **Rules** sort new items automatically (by name, extension, kind, age or size) – visual only, no file is touched.
- **File types per paddock**: tick the types (pictures, PDFs, archives, …) that go into a paddock when you drop them on
  the desktop.
- **Catch-all paddock** collects everything no rule or manual assignment claims.
- **Drag & drop** between paddocks only re-sorts (no file operation). Dropping files from Explorer moves them to the
  desktop (hold **Ctrl** to copy). Manual ordering inside a paddock.
- The **real Explorer context menu** on items, plus Del / Shift+Del / F2 / Enter / Ctrl+A / Ctrl+C / Ctrl+X / Ctrl+V.
- **Folder paddocks** show any folder live (e.g. Downloads), with navigation into subfolders, as icons or as a list with
  date and size.
- **Cleanup rules** move old files into archive folders (`{Downloads}\_Archive\{yyyy}-{MM}`) – only after a preview
  you confirm, or automatically if you opt in.

**Look & feel**
- Move, resize, snap to a grid and to other paddocks (hold **Alt** to disable snapping), works across monitors.
- **Automatic height** (optional, per paddock): grows and shrinks with its content.
- **Roll up** a paddock to its title bar; it unrolls while the mouse hovers over it.
- Per-paddock colour presets, theme colours and corner radius in the config.
- **Icon size** follows Explorer's desktop icon size by default; change it globally from the tray or per paddock
  with **Ctrl + mouse wheel**. Icons are rendered at the exact pixel size of each monitor (crisp at any scaling).
- Follows the Windows dark/light mode for menus.

**Everyday helpers**
- **Hide everything**: double-click the empty desktop (or `Ctrl+Alt+H`) to hide/show all paddocks.
- **Search** everything in your paddocks with `Ctrl+Alt+F` (fuzzy matching, Enter opens, Ctrl+Enter reveals).
- **Layout profiles per monitor setup**: docking a laptop or adding a monitor restores the matching layout;
  unknown setups use the most similar one, so paddocks never end up off-screen.
- **Profiles** (e.g. *Work* / *Gaming* / *Evening*): named sets of visible paddocks with hotkeys and schedules.
- **Gaming mode**: when a fullscreen game or presentation runs, paddocks hide and widgets pause.
- **Widgets** via plugins: switch on only what you need, or write your own, see below.
- **Stream Deck plugin**: show/hide paddocks, switch profiles, open the search, roll paddocks up – and widget
  values (server status, CPU, print progress, …) live on the keys. See [streamdeck/](streamdeck/README.md).
  Without the plugin, `Paddock.exe --toggle` and friends work from any launcher ([remote control](docs/remote-control.md)).
- **Import from another organizer**: takes over the boxes of an installed desktop organizer, if Paddock knows its format,
  with titles, positions, sizes and icons (tray → *Backup* → *Import from another organizer …*).

**Robustness**
- Atomic config writes with rotating backups, named snapshots, automatic recovery from a corrupted config.
- Hand edits of `config.json` are applied live.
- Survives Explorer restarts and display changes; Explorer's icons come back automatically when Paddock exits.
- Portable mode (all data next to the exe).

## Screenshots

Rendered by Paddock itself with demo files and demo data, on a neutral background.

![Seven paddocks on a desktop: programs, documents, pictures, unsorted items, a Downloads folder, homelab status and calendar](docs/images/overview.png)

**Widgets** – homelab status, values from a JSON API with history, calendar and tasks:

<img src="docs/images/widgets.png" width="720" alt="Four widgets: homelab status, solar values, calendar and task list">

**Search** (`Ctrl+Alt+F`) across all paddocks:

<img src="docs/images/search.png" width="640" alt="Search window with four results and the paddock each one is in">

**File types per paddock** – what goes where when you drop it on the desktop:

<img src="docs/images/file-types.png" width="440" alt="Dialog for choosing file types, with pictures and two video types ticked">

## Quick start

1. Download `Paddock-<version>-win-x64.zip` from the [Releases](../../releases) page. It is self-contained – no
   .NET installation needed.
2. Extract it to a folder of your choice, e.g. `%LOCALAPPDATA%\Programs\Paddock`.
3. Run `Paddock.exe`. Windows SmartScreen may warn because the build is not code-signed; choose *More info → Run anyway*.
4. Paddock creates a starter layout (Programs, Documents, Desktop and your Downloads folder) and hides Explorer's own icon
   list. All further actions are in the **tray icon** menu and the **right-click menu** of each paddock.
5. Optional: tray menu → *Settings …* → *Start with Windows*.

> If you use another desktop organizer, quit it first – otherwise two organizers will fight over the desktop.
> If Paddock recognizes its layout on the first start, it offers to take it over (tray → *Backup* → *Import from another
> organizer …*); afterwards turn off the autostart of the other program.

> The user interface is available in English and German. It follows the display language of Windows; you can also choose it
> in *Settings …* → *General* → *Sprache / Language*.

Full guides: [English user guide](docs/en/user-guide.md) · [Deutsche Anleitung](docs/de/Anleitung.md)

## Build from source

Requirements: Windows 10/11, [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/smaxxup/Paddock.git
cd Paddock
dotnet build -c Release
.\src\Paddock.App\bin\Release\net10.0-windows\Paddock.exe
```

Try it without touching your real setup:

```powershell
.\src\Paddock.App\bin\Release\net10.0-windows\Paddock.exe --config "$env:TEMP\paddock-try" --keep-explorer-icons
```

Tests:

```powershell
dotnet test tests\Paddock.Core.Tests                                  # unit tests (core logic)
powershell -ExecutionPolicy Bypass -File tests\integration.ps1        # integration tests, need a desktop session
```

The integration tests start isolated Paddock instances with their own config and a generated test desktop; they do
not disturb a running Paddock or your real desktop.

Self-contained single-file build (what the release workflow produces):

```powershell
dotnet publish src/Paddock.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Tester package – the same build plus a safe-start shortcut and a short readme in English and German, as folder and zip in `dist\`:

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

The build does not include the widget plugins. Add them with:

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-plugins.ps1 -OutDir <folder of Paddock.exe>\plugins
```

## Configuration overview

All data lives in `%APPDATA%\Paddock\` (or `data\` next to the exe in portable mode):

| File / folder | Purpose |
|---|---|
| `config.json` | Paddocks, rules, layouts, profiles and settings |
| `backups\` | Automatic backups (`config-*.json`, last 20 by default) and named snapshots (`snapshot-*.json`, never pruned) |
| `paddock.log` | Local log file (rotated at 1 MB), useful for bug reports |
| `plugins\` | Widget plugins you installed yourself |

The icon cache is kept outside the roaming profile in `%LOCALAPPDATA%\Paddock\icons\` (portable mode: `data\cache\icons\`);
it can be deleted at any time.

`config.json` can be edited by hand while Paddock runs – changes are picked up within a second. If the file is broken,
Paddock keeps running, shows a notification and, on the next start, falls back to the newest readable backup
(the broken file is kept as `config.json.<timestamp>.broken`). A file written by a newer Paddock is never replaced: the older
version says so and quits.

Paths may contain environment variables and known-folder tokens such as `{Downloads}`, `{Desktop}` or `{Documents}`;
they resolve correctly even if you moved those folders to another drive. Cleanup rules additionally understand
`{yyyy}`, `{MM}` and `{dd}`.

Command-line switches: `--config <dir>`, `--portable`, `--keep-explorer-icons`, `--language <de|en|auto>`, plus test switches.

→ Complete reference: [docs/configuration.md](docs/configuration.md)

## Widgets and plugins

A paddock can host a **widget** instead of icons. `tasks` and `recent` are part of Paddock; the others are plugins in the
folder `plugins` next to `Paddock.exe`. A plugin is loaded only if you switch it on (*Settings … → Plugins*) or a paddock
uses it.

| Id | What it shows |
|---|---|
| `homelab` | Ping/HTTP/TCP checks of your servers, local CPU/RAM, notes |
| `system-usage` | CPU, memory and graphics card (any vendor) of this PC with bars and history |
| `bambu` | Bambu Lab printer status in your LAN: progress, remaining time, temperatures, AMS |
| `homeassistant` | Home Assistant sensors live, lights/switches/scenes with a click, dimming with the mouse wheel |
| `json` | Values from any JSON API (Proxmox, Uptime Kuma, Glances, Pi-hole, …) – pick them from the response, no code needed |
| `script` | Output of your own PowerShell/Python/… script: lines with status colours and bars, or plain text |
| `media` | What is playing (Spotify, browser, media player) with cover, previous, play/pause and next |
| `games` | Installed Steam / Epic / GOG games with covers, click to launch |
| `calendar` | Upcoming events from ICS feeds, with a *join* button for Teams/Zoom/Meet |
| `tasks` | A Markdown checklist file you can tick off on the desktop |
| `recent` | Recently used files |

→ [docs/builtin-plugins.md](docs/builtin-plugins.md)

You can write your own widgets as .NET class libraries against the small `Paddock.Plugins.Abstractions` assembly and
install them as a zip file on the same settings page. **Plugins run inside Paddock with your user rights – only install
plugins you trust.**

→ [docs/plugins.md](docs/plugins.md)

## How it works (and why it is safe for Explorer)

- Paddock is a separate WPF process. Nothing is loaded into `explorer.exe`, no Explorer functions are patched and no
  Explorer windows are subclassed.
- Each paddock is a normal top-level window **owned** by the desktop window. Windows keeps owned windows directly above
  their owner, so paddocks sit above the wallpaper, below your applications, and stay visible on Win+D.
- Explorer's own desktop icon list is merely hidden with `ShowWindow`. When Paddock exits – or Explorer restarts – the
  icons are visible again. Paddock never changes Explorer's icon positions or settings.
- Gestures on the bare desktop (double-click, right-drag) come from a low-level mouse hook that runs in Paddock's own
  process; a normal right-click is passed on so Explorer's desktop menu keeps working.
- A crash of Paddock cannot take Explorer down with it.

→ [docs/architecture.md](docs/architecture.md)

## FAQ

**My desktop icons are gone after Paddock crashed / was killed.**
Paddock only hides Explorer's icon list, it does not delete anything. Do one of the following:
- Start Paddock again and quit it via the tray menu (*Exit*), **or**
- restart Explorer: Task Manager → *Windows Explorer* → *Restart*, or in a terminal:
  ```powershell
  Stop-Process -Name explorer -Force; Start-Process explorer
  ```
To try Paddock without hiding the icons at all, start it with `--keep-explorer-icons`, or untick
*Hide Explorer's desktop icons* in the tray menu under *Settings …*.

**Does Paddock move my files?**
Only when you ask it to: dropping files from Explorer into a paddock moves them to the desktop (or to the folder paddock's
folder), Delete sends to the recycle bin, and cleanup rules (`moveToFolder`) move files after you confirm the preview
or if you explicitly set `autoApply`. Assigning items to paddocks – by drag & drop or by rules – never touches files.

**Where are my paddocks stored? How do I move them to another PC?**
In `%APPDATA%\Paddock\config.json`. Copy the folder. Item assignments are stored as full paths, so they apply when the
desktop path is the same.

**A hotkey does not work.**
Another program has already registered it; Paddock shows a notification and logs it. Change `searchHotkey` /
`quickHideHotkey` in `config.json`.

**The paddocks cover my windows / disappear.**
Paddocks attach to the desktop window by default. If that fails on your system, set `"attachMode": "BottomMost"` in
the settings and report a bug with your `paddock.log`.

**Does Paddock phone home?**
No. There is no telemetry and no licensing. Network requests are only made by widgets you configure (e.g. the probes
of the homelab widget) and, if you switch it on in the settings, by a daily check for new releases on GitHub, which
only shows a hint and never downloads anything.

**Does it work with multiple monitors and different scaling?**
Yes. Paddock is per-monitor DPI aware; positions are stored relative to each monitor's work area and per monitor setup.

**How do I uninstall it?**
Untick *Settings …* → *Start with Windows*, quit Paddock, delete the program folder, `%APPDATA%\Paddock` and
`%LOCALAPPDATA%\Paddock` (icon cache).

## Documentation

| Document | Content |
|---|---|
| [docs/en/user-guide.md](docs/en/user-guide.md) | User guide (English) |
| [docs/de/Anleitung.md](docs/de/Anleitung.md) | Benutzeranleitung (Deutsch) |
| [docs/configuration.md](docs/configuration.md) | Every `config.json` field, tokens, rules, command line |
| [docs/builtin-plugins.md](docs/builtin-plugins.md) | All widgets and their settings, profiles and gaming mode |
| [docs/plugins.md](docs/plugins.md) | Writing your own widget plugin |
| [docs/remote-control.md](docs/remote-control.md) | Command-line switches and the local control pipe |
| [streamdeck/README.md](streamdeck/README.md) | Stream Deck plugin: install, actions, development |
| [docs/architecture.md](docs/architecture.md) | Projects, design and internals |
| [CHANGELOG.md](CHANGELOG.md) | Release notes |

## Contributing

Bug reports, ideas and pull requests are welcome – see [CONTRIBUTING.md](CONTRIBUTING.md). Security issues:
[SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE) © 2026 smaxxup and Paddock contributors. Licences of the components in the release packages:
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Disclaimer

Paddock is provided "as is", without warranty of any kind (see the license). It works with your files: test cleanup
rules with the preview before enabling `autoApply`, and keep backups of important data.

"Windows" and "Explorer" are trademarks of Microsoft. Paddock is not affiliated with Microsoft or any other company named
here. All names belong to their respective owners.
