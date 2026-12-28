# Architecture

This document describes how Paddock is built. It is aimed at contributors.

## Goals

1. **Never endanger the desktop.** Paddock must not be able to crash, hang or corrupt Explorer. If Paddock dies, the
   user's desktop must come back by itself.
2. **Never lose the user's layout.** Every write is atomic and backed up; broken configs are recovered.
3. **Be cheap when idle.** Event-driven, no polling loops; icons load off the UI thread. (The integration tests check
   idle CPU < 1 % and working set < 300 MB.)
4. **Local and private.** No telemetry, no accounts; the update check is off by default.

## Solution layout

```
Paddock.slnx
├─ src/
│  ├─ Shared/                           L.T("Deutsch", "English") for C# and XAML, compiled into every assembly with texts
│  ├─ Paddock.Core                      net10.0, no UI – pure logic, unit tested
│  │  ├─ Model/AppConfig.cs             config model (schema version 3)
│  │  ├─ Model/DesktopItem.cs           facts about one file system entry
│  │  ├─ Config/ConfigStore.cs          load/save, backups, snapshots, migration, recovery
│  │  ├─ Config/DefaultConfig.cs        first-run layout and rules
│  │  ├─ Rules/RuleEngine.cs            condition evaluation, move previews, target-folder templates
│  │  ├─ Rules/AssignmentResolver.cs    which paddock shows which item; sorting; manual assignment
│  │  ├─ Layout/LayoutResolver.cs       monitor signatures, relative placements, clamping, snapping
│  │  ├─ Layout/WindowOrder.cs          when a paddock keeps its place in the window order; texts for the window order log
│  │  ├─ Search/FuzzyMatcher.cs         subsequence matcher for the search window
│  │  ├─ Startup/AutostartDecision.cs   whether an autostart entry of another Paddock is taken over
│  │  ├─ Plugins/                       plugin.json, finding, installing and removing plugins, which ones are active
│  │  └─ PathExpander.cs                {Downloads}-style tokens + environment variables
│  ├─ Paddock.Plugins.Abstractions      net10.0-windows + WPF – the only assembly plugins compile against
│  │  └─ IWidgetPlugin.cs               IWidgetPlugin, IWidget, IWidgetContext, IWidgetTheme
│  │  └─ WidgetSettings.cs              typed settings, decrypting secrets
│  └─ Paddock.App                       net10.0-windows, WPF (+ WinForms for tray/dialogs), Paddock.exe
│     ├─ App.xaml.cs                    startup, command line, single instance, crash handlers
│     ├─ AppController.cs               owns config, windows, desktop integration, tray, timers
│     ├─ Desktop/                       DesktopHost, DesktopGestures, MessageWindow, MonitorService,
│     │                                 FolderSource, ExplorerSettings
│     ├─ Paddocks/                        PaddockWindow (one per paddock), PaddockViewModel, ItemViewModel, IPaddockHost
│     ├─ Interop/                       P/Invoke (Native), Shell (icons, open, reveal), ShellContextMenu,
│     │                                 NativeMenu, KnownFolders, DarkMode
│     ├─ Infrastructure/                IconCache, FileOps, FileClipboard, TrayIcon, Log, Autostart, Theme
│     ├─ Search/, Rules/, Dialogs/      search window, rules & cleanup preview, small dialogs
│     └─ Plugins/                       PluginRegistry (loads active plugins), WidgetContext, the two built-in widgets
├─ plugins/                             Paddock's own widget plugins, one project each; public plugin API only
├─ tests/
│  ├─ Paddock.Core.Tests                xUnit tests for Paddock.Core and the logic of the widget plugins
│  └─ integration.ps1                   end-to-end tests with isolated instances
└─ samples/Paddock.SamplePlugin         example widget plugin (a clock)
```

**Why the split?** Everything that can be decided without Windows UI – which paddock an item belongs to, where a paddock
goes on a new monitor setup, what a cleanup rule would move, how a config is migrated – lives in `Paddock.Core`
(plain `net10.0`) and is unit tested. `Paddock.App` is the thin, Windows-specific shell around it.

## Main classes

| Class | Responsibility |
|---|---|
| `App` | Parses the command line, initialises the log, enforces a single instance per user (named mutex), installs crash handlers that restore Explorer's icons. |
| `AppController` | The composition root. Loads the config, creates one `PaddockWindow` per paddock, reacts to Explorer restarts, monitor changes, file changes and config edits, owns the tray menu, hotkeys, search, rules window and cleanup timer. Implements `IPaddockHost`, the interface paddock windows use to talk back. |
| `DesktopHost` | Finds the window that hosts the desktop view (`Progman` or a `WorkerW` → `SHELLDLL_DefView` → `SysListView32`) and hides/shows Explorer's icon list. |
| `DesktopGestures` | Low-level mouse hook in Paddock's own process: double-click on the bare desktop (hide/show all paddocks) and right-button drag (create paddock). A plain right-click is replayed so Explorer's menu still opens. |
| `DesktopLevel`, `WindowOrderLog` | Whether a paddock is where it belongs in the window order, and the optional log for diagnosis (`logWindowOrder`). |
| `MessageWindow` | Hidden window receiving `TaskbarCreated` (Explorer restarted), `WM_DISPLAYCHANGE` and `WM_HOTKEY`. |
| `MonitorService` | Enumerates monitors with bounds, work area and DPI scale. |
| `FolderSource` | Lists one or more folders and raises a debounced `Changed` event via `FileSystemWatcher`. Used for the desktop (user + public) and for each folder paddock. |
| `PaddockWindow` | A borderless, transparent WPF window. Move/resize/snap, rollup, item selection, keyboard, drag & drop, shell context menu, paddock menu. Positions itself in physical pixels. |
| `PaddockViewModel` / `ItemViewModel` | Bindable state of a paddock and its items. |
| `IconCache` | Loads shell icons on a dedicated STA thread at the exact pixel size required. |
| `ShellContextMenu` | Hosts Explorer's real `IContextMenu` for selected items. |
| `FileOps` | Copy/move/delete through the shell engine (Explorer's progress and conflict dialogs, recycle bin). Cleanup moves use `SafeMove` (Core) on a worker thread: never overwrites; across drives it copies under a temporary name, renames, then removes the source. |
| `ConfigStore` | See [Persistence](#persistence-backups-and-migration). |
| `RuleEngine`, `AssignmentResolver`, `LayoutResolver` | Pure functions over the model; see the configuration reference for their semantics. |

## Data flow

```
             ┌──────────────┐  FileSystemWatcher (debounced 400 ms)
 desktop ───►│ FolderSource │────────────┐
 folders     └──────────────┘            ▼
                                ┌──────────────────┐   AssignmentResolver.Resolve(items, paddocks, rules)
 config.json ◄── ConfigStore ◄──│  AppController   │──────────────────────────────► PaddockViewModel.SetItems
       │      (save debounced   │  (UI thread)     │                                      │
       │       1 s, atomic)     └──────────────────┘                                      ▼
       └── FileSystemWatcher ──► reload + re-apply  ▲    ▲                         ItemViewModel ──► IconCache
                                                    │    │                                         (STA worker)
                          MessageWindow ────────────┘    └──── PaddockWindow (user input via IPaddockHost)
                 (Explorer restart, display change, hotkeys)
```

1. `FolderSource` reports the desktop items (user and public desktop, hidden/system files and `desktop.ini` excluded).
2. `AssignmentResolver` decides per item: explicit assignment (`paddock.items`) → first matching `AssignToPaddock` rule →
   catch-all paddock. Each paddock's list is sorted according to its sort mode.
3. Each `PaddockViewModel` receives its items; `ItemViewModel`s request their icons lazily from `IconCache`.
4. User actions in a `PaddockWindow` call back into `AppController` through `IPaddockHost` (`DropPaths`,
   `PlacementChanged`, `ConfigChanged`, …). The controller updates the model, re-resolves and schedules a save.
5. Saves are debounced (1 s) so dragging or resizing does not write the file continuously.
6. Hand edits of `config.json` are detected with a `FileSystemWatcher`; the controller compares against the text it
   wrote last (to ignore its own saves), parses, and rebuilds all windows.

## Desktop integration

### Approach

Paddock integrates with the desktop exclusively through documented, public window APIs from **its own process**:

| What | How |
|---|---|
| Find the desktop | `FindWindow("Progman")` / `EnumWindows` for a `WorkerW` that contains `SHELLDLL_DefView`. |
| Place paddocks on the desktop | Paddock windows are top-level windows whose **owner** is set to the desktop host window (`GWLP_HWNDPARENT`). Windows keeps owned windows directly above their owner, so paddocks are above the wallpaper, below applications, and are raised together with the desktop on Win+D. Activation (a click) is the only reorder without `SWP_NOACTIVATE`; `WM_WINDOWPOSCHANGING` answers it with `SWP_NOZORDER`. Otherwise Windows would raise the clicked paddock and, because they share an owner, all others with it. For the same reason, Windows takes the paddocks along when any other window owned by the desktop or by a paddock comes to the front (Explorer's dialogs for the desktop, dialogs opened from a paddock). A paddock that already lies directly above the desktop refuses that, unless the desktop itself is the foreground window (`WindowOrder.StaysInPlace`). They are tool windows (no taskbar button, not in Alt+Tab). |
| Hide Explorer's icons | `ShowWindow(SysListView32, SW_HIDE)`. An out-of-context WinEvent hook (`EVENT_OBJECT_SHOW`, `WINEVENT_OUTOFCONTEXT`) notices when Explorer shows the list again (e.g. after a refresh) and hides it again. |
| Restore Explorer's icons | `ShowWindow(…, SW_SHOWNA)` on exit, on crash handlers, and implicitly when Explorer restarts (a new list view is visible by default). Paddock only restores what it hid itself – or what a crashed instance left hidden: the list is invisible although *Show desktop icons* is on in Explorer (`HideIcons` = 0). |
| Gestures on the desktop | `WH_MOUSE_LL` low-level mouse hook. Low-level hooks are called in the installing thread; no DLL is loaded into other processes. Clicks are only interpreted when `WindowFromPoint` is the bare desktop. |
| Start at logon | Logon task in the Task Scheduler (per user, no admin rights), because Explorer handles the `Run` registry entries late and one by one. Started with `--autostart`, Paddock waits until desktop view and taskbar exist. Fallback if tasks are not allowed: `HKCU\…\Run`. An entry that still starts an older or deleted `Paddock.exe` is redirected at startup (`AutostartDecision` in Core); never by an older version, a portable copy, `--config`, or a development build. |
| Explorer restart | `TaskbarCreated` broadcast → find the new desktop window, rebuild all paddock windows (with retries while Explorer starts). |
| Hotkeys | `RegisterHotKey`. |
| Fallback | `attachMode: BottomMost` – plain top-level windows kept at `HWND_BOTTOM`, used automatically if the desktop window cannot be found. |

*Child* windows of the desktop were deliberately not used: WPF renders transparent windows as layered windows, and
layered child windows inside the desktop view do not render reliably. Ownership gives the same z-order behaviour
without that problem.

### Language

Every text is written in both languages where it is used, so a translation cannot get lost in a separate table and
interpolated values are checked by the compiler. The chosen language is the process-wide UI culture of .NET; plugins need no
Paddock API for it. After a change, paddocks and the search window are built again; menus and dialogs are created when opened.

### Why no injection

A desktop organizer can also be built by loading code into `explorer.exe` and hooking how Explorer draws or positions
icons. Paddock intentionally does not do this:

- **Stability:** a bug in injected code crashes Explorer – taskbar, Start menu and desktop disappear. A bug in Paddock
  only ends Paddock; Explorer is untouched and shows its icons again.
- **Compatibility:** Windows updates frequently change Explorer internals. Paddock relies only on public window APIs
  and a few long-standing window class names.
- **Security:** no code runs with Explorer's identity, antivirus products have nothing to flag, no admin rights are
  needed (`asInvoker` manifest).
- **Reversibility:** Paddock never writes Explorer's icon positions or view settings. It only *reads* the desktop icon
  size (`HKCU\Software\Microsoft\Windows\Shell\Bags\1\Desktop\IconSize`) to match it.

The trade-off: Paddock shows its *own* rendering of desktop items (via shell icons and the shell context menu) rather
than re-arranging Explorer's icons. Everything shell-related – icons, context menus, file operations, open/reveal –
goes through the regular shell APIs so it behaves like Explorer.

## Persistence, backups and migration

`ConfigStore` (in `Paddock.Core`) handles `config.json`:

- **Serialization:** `System.Text.Json`, camelCase, enums as strings (case-insensitive on read), comments and trailing
  commas tolerated, nulls omitted.
- **Atomic writes:** serialize → write `config.json.tmp` → `File.Move(..., overwrite: true)`. A crash mid-write leaves
  either the old or the new file, never a half-written one.
- **Backups:** before each save the previous file is copied to `backups\config-<timestamp>.json`; the newest
  `backupCount` are kept. Unchanged content is not rewritten (no backup churn).
- **Snapshots:** `backups\snapshot-<timestamp>-<label>.json`, never pruned.
- **Recovery:** if `config.json` cannot be parsed at startup it is copied to `config.json.<timestamp>.broken`, then the
  newest readable backup is loaded; if none is readable, defaults are created. The user is notified.
- **Newer versions:** `schemaVersion` is read from the raw JSON before anything is deserialized, because a newer file may
  contain enum values this version does not know. `NewerConfigException` means: intact, but not ours. `Load` changes nothing,
  `Save` refuses to replace such a file, and Paddock quits with a message. `AppController` only ever saves a config it has loaded.
- **Migration:** Older versions are migrated in `Migrate`, e.g. schema 1 → 2 turned the built-in
  homelab widget (`kind: Widget`, `widget: {...}`) into a plugin paddock (`kind: Plugin`, `pluginId: "homelab"`,
  `pluginSettings`). `Migrate` also repairs hand-edit mistakes: duplicate or empty ids, multiple catch-alls, missing
  collections.
- **Item paths** are stored as full paths; entries for files that no longer exist are pruned.
- **Layouts** are stored as fractions of a monitor's work area per monitor-setup signature (see `LayoutResolver`), which
  makes them resolution-independent.

Plugins: `Paddock.App` has no reference to anything in `plugins/`. `PluginCatalog` reads the `plugin.json` files and decides
what is active (the user's switch; otherwise installed plugins, and bundled ones a paddock uses). `PluginRegistry` loads only
those, each into its own `AssemblyLoadContext` and from memory, so the files stay unlocked. .NET cannot replace loaded code:
switching off removes the widgets at once, but a new version of a loaded plugin runs after the next start.

Plugin settings marked as secret are encrypted with DPAPI (`CurrentUser` scope) before they are written.

## Threading

- **UI thread (WPF dispatcher):** all windows, view models, the controller, timers (`DispatcherTimer`), file-system
  events (marshalled with `BeginInvoke`), the mouse hook callback and WinEvent callbacks.
- **Icon loader thread:** a single background **STA** thread (`IconCache`). Shell image factories require STA and can
  be slow (network shares, thumbnails), so icons are queued there and delivered back as frozen `BitmapSource`s with
  `Dispatcher.BeginInvoke` at background priority. The cache key includes path, pixel size and last write time.
- **Widgets:** network checks and other I/O are `async`; results are applied on the UI thread. Plugins must follow the
  rules in [plugins.md](plugins.md#threading-rules).
- **Debouncing:** file-system changes (400 ms), saves (1 s), config reload (500 ms) and display changes (600 ms) are
  debounced so bursts cause one update.

The mouse hook callback must return quickly (Windows removes slow low-level hooks), so it only records state and
raises events; heavier work such as creating a paddock is posted to the dispatcher.

## DPI

The app is per-monitor DPI aware (v2, see `app.manifest`). Paddock rectangles are kept in **physical pixels**;
`PaddockWindow.PlaceAt` uses `SetWindowPos` directly. Icon sizes are configured in DIP and requested from the shell at
`DIP × monitor scale` pixels, so each icon is drawn 1:1 without resampling. When a paddock moves to a monitor with a
different scale, its icons are reloaded at the new size.

## Testing

**Unit tests** (`tests/Paddock.Core.Tests`, xUnit) cover the core logic: rule conditions and operators, invalid regex,
move previews and date templates, assignment priority (manual > rule > catch-all), manual ordering, layout round trips,
fallback to the most similar monitor profile, clamping, snapping, path tokens, fuzzy search, config loading, recovery
from corrupt files, migration and schema-version checks.

```powershell
dotnet test tests\Paddock.Core.Tests
```

**Integration tests** (`tests/integration.ps1`) build Paddock and start real instances in **render-test mode**
(`--render-test`): an isolated config folder (`--config`), a generated test desktop and downloads folder (`--desktop`,
`--downloads`) no tray, hotkeys or hooks, and German texts (`--language de`), so they run beside a normal Paddock instance. Each run renders every
paddock to a PNG and logs item counts, which the script checks. Scenarios: first start with default rules, live file changes, manual assignment beating rules,
hand-editing the config while running, broken config at runtime and at startup (backup recovery), invalid rules, a
broken plugin, the bundled plugins (loaded on demand, switched off, files not locked), an unreachable desktop folder, the list view, automatic height,
idle CPU / memory, and the English user interface. Independent groups run at the same time; `-Part` runs a single one.
The part `windows` runs alone at the end, because it works with real windows and takes the focus for about 40 seconds: click on a
paddock, window switches, minimizing, dialogs of the desktop, hiding and showing, display change and Win+D must all leave the
paddocks behind the open windows.

```powershell
powershell -ExecutionPolicy Bypass -File tests\integration.ps1
```

The integration tests need an interactive desktop session, therefore CI runs only the unit tests.
