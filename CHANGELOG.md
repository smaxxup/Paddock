# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.9.0] - 2026-12-28

### Added

- *Script* widget: runs your own PowerShell, Python or other script periodically and shows what it prints, as lines with status
  colours and bars or as text. The settings dialog can choose and try a script.
- *Media control* widget: what is playing on this PC, with cover, time bar, previous, play/pause and next.
- *System usage* widget: how busy processor, memory and graphics card of this PC are, with bars and history. Works with graphics
  cards of any vendor; each value can be switched off, e.g. for one paddock per value.
- If an older version has set an intact configuration aside as `.broken`, Paddock offers once to restore it. The current state
  is backed up first; if you decline, the file stays available under *Backup → Restore backup …*.
- *Settings … → Advanced → Log the window order* (`logWindowOrder`, off by default) for tracking down paddocks that still end up in
  front of open windows. Logs window classes, never window titles.

### Fixed

- Paddocks were lost after a restart if *Start with Windows* still started an older Paddock from another folder. At startup,
  Paddock now redirects an autostart entry that starts an older or deleted `Paddock.exe` to itself. Entries that are switched
  off, belong to a newer version or were found by a portable copy stay as they are.
- A `config.json` written by a newer Paddock is no longer mistaken for a damaged one and replaced by an older backup. Paddock
  says so and quits without changing anything, also if the file appears while it runs.
- If `config.json` could not be read at startup (e.g. locked by another program), Paddock overwrote it with an empty
  configuration when it ended.
- Paddocks came in front of open windows, and stayed there, when a dialog of the desktop or one opened from a paddock came to the
  front. Windows moves all windows with the same owner together; paddocks now stay where they are unless the desktop itself
  comes to the front (Win+D).

## [0.8.0] - 2026-12-25

First public release: a lightweight desktop organizer for Windows 10 and 11. The [README](https://github.com/smaxxup/Paddock#readme)
shows what Paddock can do. Changes since 0.7.0, the last internal version:

### Changed

- Everything is called paddock now, also in `config.json` (schema 3), in the control pipe and in the Stream Deck plugin.
  An existing configuration, its backups and snapshots are converted when they are loaded. Update the Stream Deck plugin
  together with Paddock.
- Folder views are called *folder paddocks*.

## 0.7.0 (internal, 2026-12-25)

### Added

- English user interface, including widgets, plugin descriptions, messages and the log. Paddock follows the display language
  of Windows: German on a German Windows, English on any other. *Settings … → General → Sprache / Language* sets it
  by hand and takes effect at once; `--language` does so for one start.
- Plugins can bring translations of their name and description in `plugin.json` (`translations`).

### Fixed

- Clicking a paddock next to an open window no longer brings the paddocks in front of that window.

## 0.6.0 (internal, 2026-12-25)

### Added

- *Settings … → Plugins*: switch widget plugins on and off, install one from a zip file, remove it again.
- Plugins can describe themselves in a `plugin.json`. Such plugins can be replaced while Paddock runs, and one that needs a
  newer Paddock is refused with an explanation instead of an error in the log. DLLs without it work as before.
- Plugin API 1.1: `WidgetSettings` (typed settings, decrypting secrets in a settings dialog), `IWidgetContext.ExpandPath` and
  `RequestIcon`. Plugins built for 1.0 keep working.

### Changed

- The widgets Homelab, Bambu Lab, Home Assistant, JSON data, Calendar and Games are now separate plugins in the folder
  `plugins` next to `Paddock.exe` and use the public plugin API only. Their code is loaded only if they are switched on or a
  paddock uses them. **Updating:** existing widgets keep running with their settings, provided the `plugins` folder of the new
  package lies next to the new `Paddock.exe`.
- A new installation starts without the Homelab sample widget.

## 0.5.1 (internal, 2026-12-25)

### Added

- Automatic height: right-click a paddock → *Adjust height automatically*. The height follows the content, down to the next
  paddock or the screen edge. Dragging the lower edge switches it off again.

## 0.5.0 (internal, 2026-12-25)

### Added

- List view for folder paddocks: right-click → *View* → *List* shows rows with name, date and size.

### Fixed

- Two snapshots with the same name in the same second no longer overwrite each other.

## 0.4.1 (internal, 2026-12-25)

### Changed

- *Start with Windows* now uses a logon task of the Windows Task Scheduler instead of the `Run`
  registry entry, so Paddock appears together with the desktop instead of after most other autostart programs. No admin
  rights needed. An existing entry is converted at the next start; where tasks are not allowed, the registry entry is
  still used.

### Fixed

- Folder paddocks whose drive is connected only after Paddock has started (cloud, network) fill themselves.
- The calendar widget retries after 30 seconds if the network is not up yet at the start.

## 0.4.0 (internal, 2026-12-24)

### Added

- Stream Deck plugin (`streamdeck/`, packaged as `Paddock-StreamDeck-<version>.streamDeckPlugin`): actions to
  show/hide paddocks, open the search, switch profiles (key lights while active), roll a paddock up/down, and to show a
  widget value live on a key, coloured by its state and with a progress bar where it fits.
- Remote control: `Paddock.exe --toggle | --show | --hide | --search | --profile "Name" | --collapse "Title"` hands the
  command to the running Paddock; programs can use a local named pipe (current user only) with status and change
  notifications, see `docs/remote-control.md`.
- Plugin API: optional `IWidgetValues`, implemented by the JSON data, Homelab, Bambu Lab and Home Assistant widgets.
- Choose file types per paddock (right-click → *Collect file types automatically …*): matching files that land on the
  desktop appear there by themselves. Any number of groups or single extensions, plus your own.
- Sample widget plugin to copy from: a clock in `samples/Paddock.SamplePlugin`.
- Import from another desktop organizer: reads its current layout (or one of its backup files) and creates paddocks with
  the same titles, positions and icon order; boxes that show a folder become folder paddocks, moved known folders
  (e.g. Downloads on another drive) are followed. Flat boxes grow so the labels fit, boxes below move down. A Paddock
  snapshot is made first; the other program's data is only read. On the first start Paddock points out such a layout.
- Settings window (tray → *Settings …*) with the tabs *General*, *Appearance*, *Hotkeys* (record a
  combination by pressing it), *Gaming mode* and *Advanced* (desktop attach mode, backups, cleanup interval, config
  file and data folder). Changes are applied without restarting and without reconnecting widgets.
- Optional update check (off by default): once a day Paddock asks GitHub for the latest release and shows
  *Update available* in the tray menu with a link to the release page. Nothing is downloaded or installed.
- Adjustable spacing (settings → *Appearance* → *Distances*, `screenMargin` and `paddockSpacing`): a fixed margin to the
  screen edges that paddocks stay inside, and the distance at which they snap next to each other. Both default to 0,
  Alt ignores them, and existing paddocks move inside a new margin when it is applied.

### Changed

- While moving, the right and bottom edges of a paddock now snap too, not only the left and top ones, also to the
  screen edges.
- Cleanup rules move in the background instead of blocking the window (and the mouse) while large files are on their way.
- The Homelab widget of the starter layout has no example targets any more: until you enter something yourself, Paddock
  does not contact anything.
- New program and tray icon (two stacked paddocks in teal) instead of four blue squares, which looked too much like
  the Windows logo. The exe now carries the icon too, so it shows in Explorer, the taskbar and Alt+Tab.
- Tray menu tidied up: options moved to the settings window, snapshot and restore to *Backup* (18 → 10
  entries). Flat Windows 11 look: neutral hover highlight (an item with an open submenu was painted system blue),
  plain check marks, roomier rows; widgets in *New widget* show their description as a tooltip.

### Fixed

- Paddocks were hidden when double-clicking fast in a program's file dialog or another program's list: the desktop
  check only looked at the window class, which those lists share with the desktop. It now looks at the top-level
  window. This also stops right-drag from catching right clicks in such lists.
- Manual assignments were lost for good when the desktop folder could not be read at that moment (network share offline,
  drive not connected). Only files missing from a folder that was actually read are forgotten now.
- A broken widget DLL (e.g. a missing dependency) kept Paddock from starting; it is now skipped with a log entry.
- Explorer's icons stayed hidden after a crash even when Paddock was started again and quit normally.
- Cleanup rules could not move folders to another drive. Moves to another drive are now copied completely first and only
  then removed at the source, so an interrupted move loses nothing.
- Opening a broken shortcut did nothing; Windows' own error message is shown now.
- The search window has the slim dark scroll bar of the paddocks instead of the light Windows one.
- The import from another organizer respects the margin to the screen edges.

## 0.3.3 (internal, 2026-10-25)

### Added

- Home Assistant widget: sensors live over the WebSocket API, lights/switches/scenes with a click, dimming with the
  mouse wheel, entity picker grouped by area. Locks, alarm panels and garage doors stay display-only.
- JSON data widget: values from any JSON API without code. The settings dialog fetches the response and lists every
  value with its path; a click adds it, with label, format (`{0:P0}`, `bytes`, `duration`, …), unit, yellow/red
  thresholds, texts for raw values (`1=online`) and a history line, all with a live preview. Templates for Proxmox VE,
  Uptime Kuma, Glances and Pi-hole v5. Self-signed HTTPS certificates can be allowed and are pinned on first use;
  credentials only go over HTTPS or inside the home network, redirects are not followed.
- Plugin API: `IWidgetPlugin.HasSettingsDialog`, so cancelling an own settings dialog no longer opens the JSON editor.

### Changed

- Faster start: the release build is precompiled (ReadyToRun, about 30 % less time to the first frame), paddocks are
  filled before they appear instead of popping in empty, and icons are kept in a disk cache
  (`%LOCALAPPDATA%\Paddock\icons`) so they are there in the first frame. Cached icons are re-checked in the
  background and replaced if the app behind a shortcut changed its icon; entries unused for 60 days are removed.
- `paddock.log` records how long each startup phase took.

### Security

- Bambu Lab: the printer's self-signed certificate is pinned on first use; a different certificate is refused before
  the access code is sent (previously any certificate was accepted).
- Calendar: feed links are stored encrypted (DPAPI) like other secrets.
- Secrets typed into `config.json` as plain text are encrypted when the widget starts.
- GitHub Actions are pinned to commit SHAs.

### Fixed

- Paddocks with a fully transparent background only reacted to clicks exactly on text and icons (Windows lets clicks
  fall through 0-alpha pixels); the background now keeps an invisible alpha of 1. Home Assistant rows are taller,
  without gaps, and highlight on hover.
- Desktop icons could stay missing on a cold start while labels were shown: paddock icons now load ahead of widget
  images, on several worker threads, and are no longer delivered at background priority.

## 0.1.0 – 0.3.2 (internal test builds)

What Paddock could do up to then.

### Added

- **Paddocks** on the Windows 10/11 desktop: translucent, movable, resizable boxes with snapping to a grid and to
  other paddocks (Alt disables snapping), roll-up to the title bar with unroll on hover, colour presets and theme
  colours.
- **Desktop integration without injection**: separate process, paddock windows owned by the desktop window, Explorer's
  icon list only hidden via `ShowWindow` and restored on exit, crash and Explorer restart; fallback `BottomMost` mode.
- **Item paddocks** for user and public desktop items, with a catch-all paddock, manual assignment and ordering by
  drag & drop, and sort modes (manual, name, type, date modified).
- **Shell integration**: real Explorer context menu, Explorer-style file operations, Del / Shift+Del / F2 / Enter /
  Ctrl+A / Ctrl+C / Ctrl+X / Ctrl+V, drag & drop from and to Explorer.
- **Folder paddocks**: live view of any folder with subfolder navigation.
- **Rules**: visual sorting by name, extension, kind, age and size (operators contains, startsWith, endsWith, equals,
  regex, in, greaterThan, lessThan); **cleanup rules** that move files with a preview window, optional automatic
  execution, date tokens `{yyyy}`/`{MM}`/`{dd}` and known-folder tokens such as `{Downloads}`.
- **Icon size** following Explorer's desktop setting, globally adjustable from the tray and per paddock with
  Ctrl + mouse wheel; icons rendered at the exact pixel size per monitor; icons load on a background STA thread.
- **Search** (Ctrl+Alt+F) with fuzzy matching across all paddocks.
- **Hide/show all paddocks** by double-clicking the desktop or Ctrl+Alt+H; right-drag on the desktop creates a paddock.
- **Layout profiles per monitor setup** with relative positions and fallback to the most similar setup.
- **Widgets via plugins** (`Paddock.Plugins.Abstractions`): built-in homelab, json, games,
  calendar, tasks and recent widgets; encrypted secret settings (DPAPI).
- **Profiles** (named sets of visible paddocks with hotkeys and schedules) and **gaming mode** (hide paddocks / pause
  widgets during fullscreen apps).
- **Configuration**: versioned `config.json` with atomic writes, rotating backups, named snapshots, restore,
  automatic recovery from corrupted files, schema migration and live reload of hand edits.
- Tray menu, autostart (per user), portable mode, local log file, per-monitor DPI awareness, dark mode menus.
- Unit tests for the core logic and an integration test script with isolated instances.

[Unreleased]: https://github.com/smaxxup/Paddock/compare/v0.9.0...HEAD
[0.9.0]: https://github.com/smaxxup/Paddock/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/smaxxup/Paddock/releases/tag/v0.8.0
