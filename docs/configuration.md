# Configuration reference

Paddock keeps its whole state in one JSON file. This page documents every field. It is derived from the model classes
in [`src/Paddock.Core/Model/AppConfig.cs`](../src/Paddock.Core/Model/AppConfig.cs).

- [Where the files are](#where-the-files-are)
- [General format rules](#general-format-rules)
- [Root object](#root-object)
- [settings](#settings)
- [paddocks](#paddocks)
- [rules](#rules)
- [layoutProfiles](#layoutprofiles)
- [profiles and activeProfile](#profiles-and-activeprofile)
- [Path tokens](#path-tokens)
- [Hotkey syntax](#hotkey-syntax)
- [Command-line switches](#command-line-switches)
- [Backups, snapshots and recovery](#backups-snapshots-and-recovery)
- [Complete example](#complete-example)

## Where the files are

| Mode | Data folder |
|---|---|
| Normal | `%APPDATA%\Paddock\` |
| Portable (`portable.txt` next to `Paddock.exe`, or `--portable`) | `data\` next to `Paddock.exe` |
| `--config <dir>` | `<dir>` |

The data folder contains `config.json`, `backups\`, `paddock.log` (+ `paddock.log.1`) and `plugins\`.
The icon cache lives in `%LOCALAPPDATA%\Paddock\icons\` in normal mode and in `cache\icons\` inside the data folder
otherwise; deleting it is harmless, it is rebuilt on the next start.

## General format rules

- Property names are **camelCase**.
- Enum values are written as names (`"Items"`, `"AssignToPaddock"`, …). Reading is **case-insensitive**, so
  `"assignToPaddock"` or `"items"` work as well.
- `//` and `/* */` comments and trailing commas are accepted when reading. Note that Paddock rewrites the file on the
  next change and **comments are not preserved**.
- Properties with a `null` value are omitted when Paddock writes the file.
- Unknown properties are ignored.
- Hand edits are applied live (about 0.5 s after saving). An invalid file is rejected with a tray notification; Paddock
  keeps the previous state in memory.

## Root object

| Field | Type | Default | Description |
|---|---|---|---|
| `schemaVersion` | int | `3` | Format version. Older versions are migrated automatically on load. A config with a **newer** version than the running Paddock is left untouched and Paddock quits (see [below](#backups-snapshots-and-recovery)). |
| `settings` | object | | Global settings, see [settings](#settings). |
| `paddocks` | array | | The paddocks, see [paddocks](#paddocks). |
| `rules` | array | | Sorting and cleanup rules, see [rules](#rules). |
| `layoutProfiles` | object | `{}` | Paddock positions per monitor setup, see [layoutProfiles](#layoutprofiles). |
| `profiles` | array | `[]` | Named sets of visible paddocks, see [profiles](#profiles-and-activeprofile). |
| `activeProfile` | string / null | `null` | Name of the profile chosen by hand. `null` = all paddocks visible (or a scheduled profile applies). |

## settings

All of these can be changed in the tray menu → *Settings …*; only the colours have their own editor
(*Appearance* tab → *Colors, corners and light/dark …*).

| Field | Type | Default | Description |
|---|---|---|---|
| `language` | `"Auto"` \| `"German"` \| `"English"` | `"Auto"` | Language of the user interface and the log. `Auto`: German on a German Windows, English on any other. Paddock titles and rule names are yours and stay as they are. Overridden by `--language`. |
| `hideDesktopIcons` | bool | `true` | Hide Explorer's own desktop icon list while Paddock runs. It is shown again when Paddock exits. Overridden by `--keep-explorer-icons`. |
| `attachMode` | `"Desktop"` \| `"BottomMost"` | `"Desktop"` | `Desktop`: paddock windows are owned by the desktop window (above the wallpaper, below apps, survive Win+D). `BottomMost`: plain top-level windows kept at the bottom of the z-order – fallback if the desktop window cannot be found. |
| `quickHideOnDoubleClick` | bool | `true` | Double-click on the empty desktop hides/shows all paddocks. |
| `rightDragCreatesPaddock` | bool | `true` | Dragging a rectangle with the right mouse button on the empty desktop creates a paddock. A plain right-click still opens Explorer's desktop menu. |
| `searchHotkey` | string | `"Ctrl+Alt+F"` | Global hotkey for the search window. Empty = no hotkey. See [Hotkey syntax](#hotkey-syntax). |
| `quickHideHotkey` | string | `"Ctrl+Alt+H"` | Global hotkey that hides/shows all paddocks. |
| `iconSize` | int | `0` | Global icon size in DIP (device-independent pixels, 96 DPI). `0` = same as Explorer's desktop icon size. Paddocks with their own `iconSize` keep it. |
| `snapGrid` | int | `8` | Grid in DIP that paddock edges snap to while moving/resizing. `1` or less disables the grid (edge snapping to other paddocks still applies). |
| `screenMargin` | int | `0` | Distance in DIP that paddocks keep from the screen edges while moving, resizing and when created. Holding Alt ignores it. |
| `paddockSpacing` | int | `0` | Distance in DIP at which paddocks snap next to each other. `0` = edge to edge. Holding Alt ignores it. |
| `rollupOnHover` | bool | `true` | A rolled-up paddock unrolls while the mouse is over it. |
| `logWindowOrder` | bool | `false` | Diagnosis if paddocks end up in front of open windows: writes every reorder of a paddock (`SWP_*` flags, `insertAfter`, attach mode), window switches and the monitor setup to `paddock.log`. A `WARN` line `state: … in front of n window(s)` marks the moment it happened. Contains window classes, no window titles or file names. |
| `backupCount` | int | `20` | Number of automatic backups kept in `backups\` (minimum 1). Snapshots are not counted and never deleted. |
| `cleanupIntervalMinutes` | int | `30` | How often rules with `autoApply: true` run. Minimum 5. |
| `checkForUpdates` | bool | `false` | Once a day (first time two minutes after start), ask GitHub for the latest release and show *Update available* in the tray menu if it is newer. Nothing is downloaded or installed. |
| `plugins` | object | `{}` | Plugins switched on or off, e.g. `{ "bambu": true, "games": false }`. Not listed: plugins you installed are on, the ones that came with Paddock are on while a paddock uses them. |
| `theme` | object | | Colours, see below. |
| `gamingMode` | object | | Fullscreen detection, see below. |

### settings.theme

Colours are `#AARRGGBB` (alpha first) or `#RRGGBB`; any WPF colour string works.

| Field | Default | Description |
|---|---|---|
| `background` | `"#B0202020"` | Paddock body background (can be overridden per paddock with `color`). |
| `titleBackground` | `"#D0181818"` | Title bar background. |
| `foreground` | `"#FFF2F2F2"` | Text colour. |
| `accent` | `"#FF4CC2FF"` | Accent colour (selection, highlights). |
| `cornerRadius` | `8` | Corner radius in DIP. |

### settings.gamingMode

| Field | Default | Description |
|---|---|---|
| `enabled` | `true` | Detect fullscreen games and presentations. |
| `hidePaddocks` | `true` | Hide paddocks while a fullscreen app runs – unless a profile with `whenGaming: true` exists, which is activated instead. |
| `pauseWidgets` | `true` | Pause widget polling while a fullscreen app runs. |

See [builtin-plugins.md → Gaming mode](builtin-plugins.md#gaming-mode).

## paddocks

Each entry is one paddock.

| Field | Type | Default | Description |
|---|---|---|---|
| `id` | string | random GUID (32 hex chars) | Stable identifier, referenced by rules, layouts and profiles. Duplicates or empty ids are replaced on load. |
| `title` | string | `"New paddock"` | Title bar text. |
| `kind` | enum | `"Items"` | `Items`: desktop items. `Folder`: live view of a folder. `Plugin`: a widget. (`Widget` is the schema-1 homelab widget and is migrated to `Plugin` on load.) |
| `isCatchAll` | bool | `false` | Receives every desktop item that no manual assignment and no rule claims. Only for `Items`; at most one paddock – extra catch-alls are cleared on load. Without a catch-all, unclaimed items are not shown in any paddock. |
| `items` | string[] | `[]` | Explicitly assigned desktop items (full paths), in manual order. Entries for files that no longer exist are removed automatically. |
| `folderPath` | string | – | `Folder` only: folder to show. Supports [path tokens](#path-tokens) and environment variables. |
| `sort` | enum | `"Manual"` | `Manual` (explicit order, then the rest alphabetically), `Name` (folders first, then name), `Type` (kind, extension, name), `Modified` (newest first). |
| `view` | `"Icons"` \| `"List"` | `"Icons"` | `Folder` only: icons, or rows with name, date and size (`iconSize` has no effect then). |
| `collapsed` | bool | `false` | Rolled up to the title bar. |
| `autoHeight` | bool | `false` | `Items` and `Folder`: the height follows the content, down to the next paddock or the screen edge. |
| `iconSize` | int / null | `null` | Icon size override in DIP for this paddock; `null` = global `settings.iconSize`. |
| `color` | string / null | `null` | Background override (`#AARRGGBB`). |
| `pluginId` | string | – | `Plugin` only: the widget id, e.g. `"homelab"`, `"calendar"`. |
| `pluginSettings` | object | `{}` | `Plugin` only: the widget's own settings. See [builtin-plugins.md](builtin-plugins.md). Settings that a plugin declares as secret are stored encrypted (Windows DPAPI, current user). |
| `defaultPlacement` | object / null | `null` | Position used when no layout profile knows this paddock yet. Same format as a [placement](#placement). If missing, new paddocks are cascaded from the top-left. |
| `widget` | object | – | Schema 1 only. Moved into `pluginSettings` by the migration; do not use. |

### Example: three kinds of paddocks

```json
"paddocks": [
  {
    "id": "5f0c2a7e9d4b4f1aa0c4f0d6c9e2b111",
    "title": "Programme",
    "kind": "Items",
    "sort": "Name",
    "items": []
  },
  {
    "id": "a1b2c3d4e5f60718293a4b5c6d7e8f90",
    "title": "Downloads",
    "kind": "Folder",
    "folderPath": "{Downloads}",
    "sort": "Modified",
    "iconSize": 32
  },
  {
    "id": "0d9e8f7a6b5c4d3e2f1a0b9c8d7e6f50",
    "title": "Homelab",
    "kind": "Plugin",
    "pluginId": "homelab",
    "pluginSettings": {
      "showSystemStats": true,
      "probeIntervalSeconds": 30,
      "targets": [ { "name": "Router", "kind": "Ping", "address": "192.168.1.1", "timeoutMs": 2000 } ],
      "notes": ""
    },
    "defaultPlacement": { "monitor": "", "x": 0.75, "y": 0.45, "width": 0.24, "height": 0.30 }
  }
]
```

## rules

Rules are evaluated **in order**. For display, the **first** matching `AssignToPaddock` rule wins. Priority overall:
manual assignment (`items`) > first matching rule > catch-all paddock.

The dialog *Collect file types automatically …* in a paddock's menu reads and writes `AssignToPaddock` rules whose
conditions are only `Extension` or `Kind` (`Shortcut`, `Folder`) with `In` or `Equals`. It takes a chosen type away from
such rules of other paddocks. Disabled rules and rules with any other condition are left alone; if one of them stands
further up and matches, it still wins.

| Field | Type | Default | Description |
|---|---|---|---|
| `id` | string | random GUID | Identifier. |
| `name` | string | `"Neue Regel"` | Shown in the *Rules & cleanup* window. |
| `enabled` | bool | `true` | Disabled rules never match. A rule without conditions never matches either. |
| `match` | `"All"` \| `"Any"` | `"All"` | All conditions must match, or at least one. |
| `conditions` | array | `[]` | See below. |
| `action` | `"AssignToPaddock"` \| `"MoveToFolder"` | `"AssignToPaddock"` | `AssignToPaddock`: show the item in `targetPaddockId` – purely visual, never touches the file, applied live. `MoveToFolder`: move the file into `targetFolder`. |
| `targetPaddockId` | string | – | `AssignToPaddock`: id of the target paddock. If that paddock is deleted, the rule is disabled and this field cleared. |
| `targetFolder` | string | – | `MoveToFolder`: destination folder. Supports [path tokens](#path-tokens), environment variables and the date tokens `{yyyy}`, `{MM}`, `{dd}`. |
| `sourceFolder` | string / null | `null` | `MoveToFolder`: folder that is scanned (top level only). `null` = the desktop (user + public). |
| `autoApply` | bool | `false` | `MoveToFolder`: run automatically every `settings.cleanupIntervalMinutes` without asking. Otherwise moves only happen after you confirm them in the preview window (tray → *Rules & cleanup …*). |

### Conditions

```json
{ "field": "Extension", "op": "In", "value": ".png,.jpg,webp" }
```

| `field` | Compared value | Notes |
|---|---|---|
| `Name` | Display name **or** file name (with extension) | Matches if either matches. |
| `Extension` | Lower-case extension incl. dot, e.g. `.pdf` | Folders have no extension. In `value`, the dot is optional and case does not matter. |
| `Kind` | `File`, `Folder` or `Shortcut` | `.lnk` and `.url` files are `Shortcut`. |
| `AgeDays` | Days since last modification | Number, e.g. `"30"`. |
| `SizeMB` | File size in MB | Folders never match. |

| `op` | For | Meaning |
|---|---|---|
| `Contains`, `StartsWith`, `EndsWith`, `Equals` | text | Case-insensitive. |
| `In` | text | `value` is a comma-separated list; matches if the value equals one of them. |
| `Regex` | text | .NET regular expression, case-insensitive, 100 ms timeout. An invalid pattern simply does not match. |
| `GreaterThan`, `LessThan`, `Equals` | numbers | `value` uses `.` as decimal separator (`"1.5"`). |

`value` is always a string, also for numbers.

### Date tokens in `targetFolder`

`{yyyy}`, `{MM}` and `{dd}` are replaced with the year, month and day of the **item's last modification date**
(local time; if unknown, the current date). Example: `{Downloads}\_Archive\{yyyy}-{MM}` → `D:\Downloads\_Archive\2026-03`.

Safety rules for moves:
- Existing files at the destination are **never overwritten** – that item is skipped and logged.
- An item is never moved into the folder it is already in, and a folder is never moved into itself. So the archive
  folder inside Downloads is not "archived" again.
- Moves are logged in `paddock.log`.

### Rule examples

```json
"rules": [
  {
    "name": "Shortcuts → Programs",
    "conditions": [ { "field": "Kind", "op": "Equals", "value": "Shortcut" } ],
    "action": "AssignToPaddock",
    "targetPaddockId": "5f0c2a7e9d4b4f1aa0c4f0d6c9e2b111"
  },
  {
    "name": "Fresh screenshots",
    "match": "All",
    "conditions": [
      { "field": "Extension", "op": "In", "value": "png,jpg,webp" },
      { "field": "AgeDays", "op": "LessThan", "value": "14" }
    ],
    "action": "AssignToPaddock",
    "targetPaddockId": "<id of a paddock>"
  },
  {
    "name": "Archive old downloads",
    "enabled": true,
    "action": "MoveToFolder",
    "sourceFolder": "{Downloads}",
    "targetFolder": "{Downloads}\\_Archive\\{yyyy}-{MM}",
    "conditions": [ { "field": "AgeDays", "op": "GreaterThan", "value": "30" } ],
    "autoApply": false
  },
  {
    "name": "Big installers",
    "match": "All",
    "conditions": [
      { "field": "Name", "op": "Regex", "value": "(setup|install).*\\.(exe|msi)$" },
      { "field": "SizeMB", "op": "GreaterThan", "value": "50" }
    ],
    "action": "MoveToFolder",
    "targetFolder": "{Downloads}\\Installer"
  }
]
```

Remember that backslashes must be doubled in JSON (`"C:\\Temp"`).

## layoutProfiles

Paddock stores positions **per monitor setup**. The key is a signature of all connected monitors (device name,
resolution, position and scaling), e.g. `\\.\DISPLAY1=2560x1440@0,0*1.25;\\.\DISPLAY2=1920x1080@2560,0*1`.

```json
"layoutProfiles": {
  "\\\\.\\DISPLAY1=2560x1440@0,0*1.25": {
    "name": "1 Monitor (2560x1440)",
    "lastUsedUtc": "2026-10-18T09:12:44Z",
    "placements": {
      "5f0c2a7e9d4b4f1aa0c4f0d6c9e2b111": { "monitor": "\\\\.\\DISPLAY1", "x": 0.01, "y": 0.02, "width": 0.24, "height": 0.30 }
    }
  }
}
```

| Field | Description |
|---|---|
| `name` | Human-readable description of the setup (informational). |
| `lastUsedUtc` | Last time a paddock was placed in this setup. |
| `placements` | Map of paddock id → placement. |

### Placement

| Field | Description |
|---|---|
| `monitor` | Device name of the monitor (`\\.\DISPLAY1`). Empty or unknown = primary monitor. |
| `x`, `y`, `width`, `height` | Fractions (0..1) of that monitor's **work area** (screen minus taskbar). |

Resolution: exact profile for the current setup → otherwise the most similar profile (most monitors in common, then
most recently used) → otherwise the paddock's `defaultPlacement` → otherwise a cascade. Positions are always clamped
onto the screen and to a minimum size of 120×60 DIP. You normally never edit this section by hand.

## profiles and activeProfile

| Field | Type | Default | Description |
|---|---|---|---|
| `name` | string | `"Profile"` | Profile name, shown in the tray menu *Profile*. |
| `paddocks` | string[] | `[]` | Ids of the visible paddocks. Empty = all. |
| `hotkey` | string / null | `null` | Global hotkey that activates the profile, e.g. `"Ctrl+Alt+1"`. |
| `whenGaming` | bool | `false` | Activated automatically while a fullscreen game runs (see gaming mode). |
| `schedule` | object / null | `null` | Automatic time window: `days` (`"Mo-Fr"`, `"Sa,So"`, `"Mon-Fri"` – German or English short day names, comma-separated days or ranges), `from` and `to` (`"HH:mm"`). |

```json
"profiles": [
  { "name": "Arbeit", "paddocks": ["5f0c2a7e9d4b4f1aa0c4f0d6c9e2b111"], "hotkey": "Ctrl+Alt+1",
    "schedule": { "days": "Mo-Fr", "from": "08:00", "to": "17:00" } },
  { "name": "Gaming", "paddocks": ["<id of the games paddock>"], "hotkey": "Ctrl+Alt+2", "whenGaming": true }
],
"activeProfile": null
```

More in [builtin-plugins.md → Profiles](builtin-plugins.md#profiles).

## Path tokens

Wherever a path is configured (`folderPath`, `sourceFolder`, `targetFolder`, plugin settings that hold paths), Paddock
expands:

| Token | Resolves to |
|---|---|
| `{Downloads}` | Your Downloads folder |
| `{Desktop}` | Your desktop folder |
| `{Documents}` | Documents |
| `{Pictures}` | Pictures |
| `{Music}` | Music |
| `{Videos}` | Videos |
| `{Screenshots}` | Pictures\Screenshots (the Win+PrtScn folder) |

Tokens are resolved through the Windows known-folder API, so they are correct even if you moved e.g. Downloads to
another drive (where `%USERPROFILE%\Downloads` would be wrong). Tokens are case-insensitive. Environment variables
(`%USERPROFILE%`, `%OneDrive%`, …) are expanded too. Unknown tokens are left as they are.

Rule target folders additionally support the [date tokens](#date-tokens-in-targetfolder) `{yyyy}`, `{MM}`, `{dd}`.

## Hotkey syntax

`Modifier+Modifier+Key`, e.g. `Ctrl+Alt+F`, `Win+Shift+Space`, `Ctrl+Alt+1`.

- Modifiers: `Ctrl` (also `Strg`, `Control`), `Alt`, `Shift` (also `Umschalt`), `Win`. At least one is required.
- Key: a WPF `Key` name – letters `A`–`Z`, digits `0`–`9`, `F1`–`F24`, `Space`, `Home`, `PageUp`, `OemPlus`, ….
- If the combination is invalid or already taken by another program, Paddock shows a tray notification and logs it.

## Command-line switches

| Switch | Effect |
|---|---|
| `--config <dir>` | Use `<dir>` as data folder instead of `%APPDATA%\Paddock`. |
| `--portable` | Store data in `data\` next to `Paddock.exe`. Same as placing an (empty) `portable.txt` next to the exe. |
| `--keep-explorer-icons` | Do not hide Explorer's desktop icons (handy for trying Paddock). |
| `--language <de\|en\|auto>` | Language for this start, whatever the setting says. |
| `--autostart` | Used by *Start with Windows*: waits up to 30 s for Explorer's desktop before showing the paddocks. At every start, Paddock redirects an active autostart entry of an older or deleted `Paddock.exe` to itself – not with `--config`, `--portable` or `--render-test`. |
| `--render-test <dir>` | Test aid: renders every paddock to `<dir>\<title>.png` and exits. No tray, hotkeys or mouse hooks, Explorer's icons are left alone; may run next to a normal instance. |
| `--render-delay <s>` | Seconds to wait before rendering in render-test mode (1–600, default 5). |
| `--desktop <dir>` | Test aid: use `<dir>` instead of the user's and public desktop. |
| `--downloads <dir>` | Test aid: use `<dir>` for `{Downloads}`. |

Only one Paddock instance runs per user; starting it a second time does nothing.

## Backups, snapshots and recovery

- Every save is **atomic** (written to `config.json.tmp`, then replaced) and the previous file is copied to
  `backups\config-yyyyMMdd-HHmmss-fff.json`. The newest `backupCount` backups are kept.
- **Snapshots** (tray → *Backup* → *Create snapshot …*) are saved as `backups\snapshot-<timestamp>-<label>.json` and never
  pruned.
- **Restore** (tray → *Restore backup …*): the current state is backed up first, then the chosen file is loaded.
- **Corrupted config at start**: the broken file is copied to `config.json.<timestamp>.broken`, then the newest readable
  backup is loaded (or defaults, if none is readable). You get a notification.
- **Config of a newer Paddock** (higher `schemaVersion`): it is not damaged, so it is neither replaced nor copied. Paddock shows a
  message and quits; start the newer version. The same happens if such a file appears while Paddock runs.
- **Intact `.broken` files**: up to 0.8.0, an older Paddock took the config of a newer one for damaged. If Paddock finds such a file
  that it can read, it offers once to restore it (the current state is backed up first). Either way the file is moved to
  `backups\snapshot-<timestamp>-recovered.json`.

## Complete example

```json
{
  "schemaVersion": 3,
  "settings": {
    "hideDesktopIcons": true,
    "attachMode": "Desktop",
    "quickHideOnDoubleClick": true,
    "rightDragCreatesPaddock": true,
    "searchHotkey": "Ctrl+Alt+F",
    "quickHideHotkey": "Ctrl+Alt+H",
    "iconSize": 0,
    "snapGrid": 8,
    "screenMargin": 0,
    "paddockSpacing": 0,
    "rollupOnHover": true,
    "backupCount": 20,
    "cleanupIntervalMinutes": 30,
    "theme": {
      "background": "#B0202020",
      "titleBackground": "#D0181818",
      "foreground": "#FFF2F2F2",
      "accent": "#FF4CC2FF",
      "cornerRadius": 8
    },
    "gamingMode": { "enabled": true, "hidePaddocks": true, "pauseWidgets": true }
  },
  "paddocks": [
    { "id": "11111111111111111111111111111111", "title": "Programme", "kind": "Items", "sort": "Name",
      "defaultPlacement": { "monitor": "", "x": 0.01, "y": 0.02, "width": 0.24, "height": 0.30 } },
    { "id": "22222222222222222222222222222222", "title": "Desktop", "kind": "Items", "isCatchAll": true,
      "defaultPlacement": { "monitor": "", "x": 0.01, "y": 0.66, "width": 0.24, "height": 0.32 } },
    { "id": "33333333333333333333333333333333", "title": "Downloads", "kind": "Folder", "folderPath": "{Downloads}",
      "sort": "Modified", "defaultPlacement": { "monitor": "", "x": 0.75, "y": 0.02, "width": 0.24, "height": 0.40 } }
  ],
  "rules": [
    { "name": "Shortcuts → Programs", "conditions": [ { "field": "Kind", "op": "Equals", "value": "Shortcut" } ],
      "action": "AssignToPaddock", "targetPaddockId": "11111111111111111111111111111111" }
  ],
  "layoutProfiles": {},
  "profiles": []
}
```
