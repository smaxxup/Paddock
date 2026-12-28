# Paddock user guide

Paddock organizes your Windows desktop with translucent boxes called **paddocks**. This guide is for everyday users –
no programming knowledge needed.

*Deutsche Version: [../de/Anleitung.md](../de/Anleitung.md)*

> The user interface follows the display language of Windows: German on a German Windows, English on any other. You can
> choose the language yourself in tray menu → *Settings …* → *General* → *Sprache / Language*.

## Contents

1. [What Paddock does](#1-what-paddock-does)
2. [Installation](#2-installation)
3. [First start](#3-first-start)
4. [Working with paddocks](#4-working-with-paddocks)
5. [Working with icons](#5-working-with-icons)
6. [Keyboard and mouse reference](#6-keyboard-and-mouse-reference)
7. [The tray menu](#7-the-tray-menu)
8. [The paddock menu](#8-the-paddock-menu)
9. [Folder paddocks](#9-folder-paddocks)
10. [Rules and cleanup](#10-rules-and-cleanup)
11. [Icon size](#11-icon-size)
12. [Search](#12-search)
13. [Hide everything](#13-hide-everything)
14. [Layouts for different monitor setups](#14-layouts-for-different-monitor-setups)
15. [Widgets, profiles and gaming mode](#15-widgets-profiles-and-gaming-mode)
16. [Snapshots and backups](#16-snapshots-and-backups)
17. [Portable mode](#17-portable-mode)
18. [Troubleshooting](#18-troubleshooting)
19. [Uninstalling](#19-uninstalling)

---

## 1. What Paddock does

- It puts **boxes** on your desktop that collect your desktop icons – e.g. "Programs", "Documents", "Projects".
- New files are **sorted automatically** by rules (for example: all shortcuts go into "Programs").
- A paddock can also show **any folder** live (e.g. your Downloads) – a *folder paddock*.
- A paddock can show a **widget**: server status, calendar, to-do list, games and more.
- **Double-click** on the empty desktop hides all paddocks; double-click again brings them back.
- **Ctrl+Alt+F** finds any file on your desktop in a second.

Paddock is safe for Windows Explorer: it runs as its own program and only *hides* Explorer's own icons while it runs.
When you quit Paddock, everything looks exactly as before.

## 2. Installation

1. Download the latest `Paddock-<version>-win-x64.zip` from the project's **Releases** page on GitHub.
2. Extract the zip into a folder of your choice, for example `C:\Users\<you>\AppData\Local\Programs\Paddock`
   (type `%LOCALAPPDATA%\Programs` into the Explorer address bar to get there).
3. Double-click `Paddock.exe`.

Notes:

- No installation and no administrator rights are needed. .NET does not have to be installed – it is included.
- Windows **SmartScreen** may say "Windows protected your PC" because the program is not code-signed. Click
  *More info* → *Run anyway*.
- If you use another desktop organizer program, **quit it first**. Two organizers at the same time get in each other's way.
- Requirements: Windows 10 or Windows 11, 64-bit.

## 3. First start

On the first start Paddock creates a starter layout:

| Paddock | Content |
|---|---|
| **Programs** | All shortcuts from your desktop |
| **Documents** | PDF, Word, Excel, PowerPoint, text and OpenDocument files |
| **Desktop** | Everything else – this is the *catch-all paddock* |
| **Downloads** | A live view of your Downloads folder (folder paddock) |

At the same time Explorer's own desktop icons are hidden – your files are now shown inside the paddocks. Nothing has
been moved or changed: the files are still on your desktop, Paddock just displays them differently.

A Paddock icon appears in the notification area (bottom right, next to the clock; it may be hidden behind the ^ arrow).
**Right-click** it to open the main menu.

Tip: to start Paddock automatically, choose tray menu → *Settings …* → *Start with Windows*.

## 4. Working with paddocks

**Create a paddock**
- Hold the **right mouse button** on an empty spot of the desktop and drag a rectangle. Release, enter a name, done.
- or tray menu → *New paddock*,
- or right-click a paddock → *New paddock* → *For desktop items*. The new one is placed next to it.

A normal right-click on the empty desktop still opens Windows' desktop menu.

**Move** – drag the title bar. Paddocks snap to a fine grid and to the edges of other paddocks. Hold **Alt** while
dragging to place freely. You can drag paddocks to another monitor. *Settings → Appearance → Distances* sets a
fixed margin to the screen edges and the spacing between paddocks.

**Resize** – drag the right edge, the bottom edge or the bottom-right corner.

**Roll up** – double-click the title bar or click the small arrow button on the right of the title. Only the title
bar remains. When you move the mouse over a rolled-up paddock it unrolls temporarily and rolls up again shortly after
the mouse leaves.

**Rename, colour, delete** – right-click the title bar (see [the paddock menu](#8-the-paddock-menu)).
Deleting a paddock never deletes files: its icons simply appear in the catch-all paddock again.

**Catch-all paddock** – one paddock can be the *catch-all paddock*. It receives every desktop item that is
not sorted anywhere else. Without a catch-all paddock, unsorted items are not shown at all – so keep one.

## 5. Working with icons

| Action | Result |
|---|---|
| Double-click an icon | Opens it |
| Ctrl + double-click | Shows the file in Explorer |
| Click, Ctrl+click, Shift+click | Select one / several icons |
| Right-click an icon | The normal Windows context menu (open with, send to, properties, …) plus *Show in Explorer* and *Remove from this paddock* |
| Drag an icon into another paddock | Moves it there **for display only** – the file stays on the desktop |
| Drop an icon onto another icon | Inserts it at that position (manual order) |
| Drag files from Explorer into a paddock | **Moves** the files onto your desktop and shows them in that paddock. Hold **Ctrl** to **copy** instead. |
| Drag an icon out of a paddock into an Explorer window | Normal Windows behaviour (move on the same drive, copy to another drive) |

*Remove from this paddock* puts the item back into the catch-all paddock.

If you manually drag an icon into a paddock, this always wins over the automatic rules.

## 6. Keyboard and mouse reference

Click an icon in a paddock first, then:

| Key | Action |
|---|---|
| **Enter** | Open selected items |
| **Ctrl+Enter** | Show in Explorer |
| **Del** | Move to the recycle bin |
| **Shift+Del** | Delete permanently (with confirmation) |
| **F2** | Rename |
| **Ctrl+A** | Select all in this paddock |
| **Ctrl+C / Ctrl+X** | Copy / cut (works together with Explorer) |
| **Ctrl+V** | Paste into this paddock (files are placed on the desktop or, for a folder paddock, into its folder) |
| **Arrow keys** | Move the selection |
| **Esc** | Clear the selection |
| **Ctrl + mouse wheel** | Bigger / smaller icons in this paddock |

Anywhere:

| Shortcut / gesture | Action |
|---|---|
| **Ctrl+Alt+F** | Search |
| **Ctrl+Alt+H** | Hide / show all paddocks |
| Double-click on the empty desktop | Hide / show all paddocks |
| Right-drag on the empty desktop | Create a new paddock |
| Double-click the tray icon | Search |
| **Alt** while moving / resizing | No snapping |

The hotkeys can be changed in tray → *Settings …* → *Hotkeys*: click the field and press the new combination.

## 7. The tray menu

Right-click the Paddock icon in the notification area:

| Entry | Meaning |
|---|---|
| *Search* | Open the search (Ctrl+Alt+F) |
| *Hide/show paddocks* | Hide / show all paddocks (Ctrl+Alt+H) |
| *New paddock* | New paddock for desktop items |
| *New folder paddock …* | New folder paddock – you pick a folder |
| *New widget ▸* | New widget paddock (e.g. Homelab) |
| *Profile* | Switch between profiles (see [section 15](#15-widgets-profiles-and-gaming-mode)) |
| *Rules & cleanup …* | Rules overview and cleanup preview |
| *Backup ▸* | *Create snapshot …*, *Restore backup …* and *Import from another organizer …* (see [section 16](#16-snapshots-and-backups)) |
| *Settings …* | Settings window, see below |
| *Exit* | Quit Paddock – Explorer's icons come back |

If the update check is switched on and a new version exists, the menu starts with *Update available: Paddock x.y.z …*;
a click opens the download page. Nothing is downloaded automatically.

**The settings window** has these tabs:

| Tab | Contents |
|---|---|
| *General* | Language, start with Windows, hide Explorer's desktop icons, double-click hides, right-drag creates a paddock, unroll on hover, daily update check (off by default) |
| *Appearance* | Icon size for all paddocks, snap grid, spacing to the screen edges and between paddocks, colours, corners and light/dark |
| *Hotkeys* | Search and hide/show – click the field and press the combination; Delete removes it |
| *Gaming mode* | Detect fullscreen, hide paddocks, pause widgets |
| *Plugins* | Switch widget plugins on and off, install and remove them, see [section 15](#15-widgets-profiles-and-gaming-mode) |
| *Advanced* | Desktop attach mode, number of backups, cleanup interval, config file and data folder, log for troubleshooting |

## 8. The paddock menu

Right-click a paddock's title bar or an empty area inside it:

| Entry | Meaning |
|---|---|
| *Rename …* | Rename |
| *Color* | Background colour: Default, Graphite, Blue, Green, Purple, Red, Light, Invisible |
| *Sort by* | Manual, Name, Type, Date modified |
| *View* | Folder paddocks only: *Icons* or *List* (name, date, size) |
| *Icon size* | Icon size for this paddock, or *Same as all paddocks* |
| *Adjust height automatically* | Automatic height: follows the content, at most down to the next paddock or the screen edge. Dragging the lower edge switches it off. Not for widgets |
| *Roll up / Unroll* | Roll up / unroll |
| *Collect file types automatically …* | Choose file types that go into this paddock by themselves, see [Assign file types](#assign-file-types-to-a-paddock) |
| *Catch-all paddock (everything unsorted)* | Make this the catch-all paddock |
| *Choose folder … / Open in Explorer / Back to the root folder* | Folder paddocks only |
| *Edit widget …* | Widgets only: edit the widget's settings |
| *New paddock* | Create a new paddock next to this one |
| *Delete paddock …* | Delete this paddock (files are never deleted) |

## 9. Folder paddocks

A folder paddock shows the contents of any folder – live, so new files appear immediately.

- Create one via tray menu → *New folder paddock …* and choose the folder.
- **Double-click a subfolder** to open it inside the paddock; the **back arrow** in the title bar goes up again.
  *Back to the root folder* returns to the start folder.
- Dropping files onto a folder paddock **moves** them into that folder (Ctrl = copy).
- Del, F2, copy/paste work like in Explorer.
- **Show as a list:** right-click the title bar → *View* → *List*. Each row shows name, date and size; narrow
  paddocks leave out date and size.

The starter layout contains a folder paddock for your Downloads folder. It works even if you moved Downloads to another drive.

## 10. Rules and cleanup

### Sorting rules

Rules decide which paddock a desktop item appears in. They only change the **display** – files are never touched.
The starter layout has two rules:

- *Shortcuts → Programs*: all shortcuts go into "Programs".
- *Documents*: PDF, Office and text files go into "Documents".

Order of precedence:
1. Items you dragged into a paddock by hand,
2. the first rule that matches,
3. the catch-all paddock.

#### Assign file types to a paddock

For example, to have every picture and PDF you drop on the empty desktop appear in one particular paddock:

1. Right-click the paddock's title → *Collect file types automatically …*.
2. Tick what should go there – any number of groups (pictures, videos, archives, …) or, behind the arrow, single
   extensions. Enter anything that is not listed under *More extensions*.
3. *Apply*.

The choice also applies to matching files that are already on the desktop. Files you sorted by hand stay where they are.
Each file type belongs to one paddock: if it was assigned to another one, it is removed there. Folder paddocks and
widgets do not have this option.

#### Rules with other conditions

Rules can check the **name**, **file extension**, **kind** (file, folder, shortcut), **age** in days and **size** in MB.
Such rules are currently edited in `config.json` (tray → *Settings …* → *Advanced* → *Edit configuration file*); changes take effect as soon as you
save the file. More examples are in [configuration.md → rules](../configuration.md#rules).

Example – all pictures of the last 14 days in a paddock "Screenshots":

```json
{
  "name": "New pictures",
  "match": "All",
  "conditions": [
    { "field": "Extension", "op": "In", "value": "png,jpg,webp" },
    { "field": "AgeDays", "op": "LessThan", "value": "14" }
  ],
  "action": "AssignToPaddock",
  "targetPaddockId": "<id of the paddock from config.json>"
}
```

### Cleanup rules

Cleanup rules **really move files**, e.g. "move downloads older than 30 days into `Downloads\_Archive\2026-03`".

- Open tray → *Rules & cleanup …*. The window lists all rules and – for cleanup rules – a preview of every file that
  would be moved and where to.
- Untick files you want to keep, then click *Move selected* and confirm.
- Existing files at the destination are **never overwritten**; such files are skipped.
- The target may be on another drive. The original is only removed once the copy is complete.
- The starter rule *Archive old downloads* is **switched off** by default. Enable it in
  `config.json` (`"enabled": true`) if you want it.
- If a cleanup rule has `"autoApply": true`, Paddock runs it automatically every 30 minutes (configurable) and shows a
  notification afterwards. Try a rule with the preview first.

Target folders can contain date placeholders: `{yyyy}` (year), `{MM}` (month), `{dd}` (day) – taken from the file's
last modification date – and folder placeholders such as `{Downloads}`, `{Desktop}`, `{Documents}`, `{Pictures}`, `{Music}`,
`{Videos}` and `{Screenshots}`. They stay correct even if you moved those folders.

## 11. Icon size

- **For all paddocks:** tray menu → *Settings …* → *Appearance* → *Icon size*. *Same as the desktop* follows the icon size you
  chose for the Windows desktop; or pick Small 32, Medium 48, Large 64, Very large 96, Huge 128 pixels.
- **For one paddock:** hold **Ctrl** and turn the **mouse wheel** over the paddock, or right-click it → *Icon size*.
  *Same as all paddocks* removes the paddock's own size again.

Icons are always loaded in the exact size your monitor needs, so they stay sharp at any display scaling.

## 12. Search

Press **Ctrl+Alt+F** (or double-click the tray icon). Type part of a name – letters do not have to be adjacent,
"wrdrep" finds "Word Report.docx".

- **Arrow keys** choose a result, **Enter** opens it, **Ctrl+Enter** shows it in Explorer, **Esc** closes the search.
- The search covers everything shown in your paddocks (including the current folder of folder paddocks).

## 13. Hide everything

Want a clean desktop for a screenshot or a presentation? **Double-click on an empty spot of the desktop** or press
**Ctrl+Alt+H**: all paddocks disappear. Do the same again to bring them back.

The double-click can be switched off in tray → *Settings …*.

## 14. Layouts for different monitor setups

Paddock remembers the position of your paddocks **separately for every monitor setup** – for example laptop alone,
laptop with a docking station, or with a projector.

- When you plug a monitor in or out, the layout belonging to that setup is restored automatically.
- For a setup Paddock has never seen, it uses the most similar known layout.
- Positions are stored relative to the screen size, so paddocks never end up outside the visible area, even after a
  resolution change.

You do not have to do anything – just arrange the paddocks once in each setup.

## 15. Widgets, profiles and gaming mode

**Widgets** are paddocks that show information instead of icons:

| Widget | Shows |
|---|---|
| Homelab | Whether your devices and servers are reachable, CPU/RAM, notes |
| System usage | How busy the processor, memory and graphics card of this PC are, with history |
| JSON data | Values from web services such as Proxmox, Uptime Kuma, Pi-hole |
| Script | Output of your own script, e.g. in PowerShell or Python |
| Media control | What is playing, with cover and buttons for previous, play/pause and next |
| Home Assistant | Live sensors; lights, switches and scenes with a click |
| Bambu Lab | Printer status in your home network: progress, remaining time, temperatures, AMS |
| Games | Your installed Steam / Epic / GOG games; double-click to play |
| Calendar | Upcoming appointments from Outlook or Google, with a *Join* button for online meetings |
| Tasks | A to-do list you can tick off |
| Recently used | Recently used files |

*Tasks* and *Recently used* are always available. The others are **plugins**: switch on what you need in *Settings … → Plugins*
and press *Apply*. Plugins that are off are not loaded and make no connections. *Install plugin …* adds a
plugin from a zip file – only use sources you trust, because plugins run with your full user rights. If you switch off or
remove a plugin, its paddocks stay with their settings and continue when it is back.

Create a widget via the tray menu and change its settings by right-clicking its title → *Edit widget …*.
All settings are explained in [builtin-plugins.md](../builtin-plugins.md).

**Profiles** are named sets of paddocks, for example *Work* with your project paddocks and calendar, and
*Gaming* with only the games widget. Switch via tray menu → *Profile*, with a hotkey, or automatically by time of day.

**Gaming mode**: when you start a game or presentation in fullscreen, Paddock hides the paddocks (or switches to your
gaming profile) and pauses all widgets, so nothing costs performance. Afterwards everything comes back.

## 16. Snapshots and backups

Paddock saves every change automatically and keeps the **last 20 versions** as backups.

- **Snapshot:** tray → *Backup* → *Create snapshot …*, give it a name (e.g. "before reorganizing"). Snapshots are kept forever.
- **Restore:** tray → *Backup* → *Restore backup …* and pick a backup or snapshot. Your current state is backed up first,
  so you can always go back.
- If the configuration file ever gets damaged, Paddock automatically loads the newest intact backup and tells you.
  The damaged file is kept as `.broken`.
- If you start an older Paddock after a newer one, it cannot read the settings. It says so, quits and changes nothing. Start the
  newer version.
- If an older version once set intact settings aside as damaged, Paddock offers once to restore them.
- **Switching from another desktop organizer:** tray → *Backup* → *Import from another organizer …*. If Paddock knows the
  format, it reads the current layout (or a backup file you pick) and lists all boxes to choose from. Titles, positions,
  sizes, folder views and which icon sits in which box are taken over, in the same order. Flat boxes get a little
  taller so the labels fit. Paddock makes a snapshot first; the other program is not changed. Quit it afterwards and
  turn off its autostart.

All data is in `%APPDATA%\Paddock` (type this into the Explorer address bar). The `backups` folder contains the backups.

## 17. Portable mode

To run Paddock from a USB stick or keep everything in one folder:

- create an empty file named `portable.txt` next to `Paddock.exe`.

Paddock then stores its configuration, backups and log in a `data` folder next to `Paddock.exe` instead of
`%APPDATA%\Paddock`.

## 18. Troubleshooting

**My desktop icons are gone!**
Paddock only hides Explorer's icons while it runs. If Paddock was terminated abnormally (crash, killed in Task Manager)
they may stay hidden. Fix:
1. Start Paddock again and quit it via tray → *Exit*, **or**
2. open Task Manager (Ctrl+Shift+Esc), find **Windows Explorer**, right-click → **Restart**.

Your files were never deleted – they are still in your desktop folder.

**I want to try Paddock without hiding the Windows icons.**
Untick tray → *Settings …* → *Hide Explorer's desktop icons*, or start Paddock with `Paddock.exe --keep-explorer-icons`.

**A file is missing from the paddocks.**
Without a catch-all paddock, items that no rule and no manual sorting claims are not shown. Right-click a paddock →
*Catch-all paddock (everything unsorted)*. Hidden and system files are never shown (like in Explorer by default).

**A hotkey does not work.**
Another program already uses it. Paddock shows a notification at start. Pick another combination in tray →
*Settings …* → *Hotkeys*.

**Paddocks appear above my windows or vanish with Win+D.**
Please report this (see below). It helps a lot to switch on tray → *Settings …* → *Advanced* → *Log the window order* first and to
wait until it happens again; the log then shows what moved the paddocks (window classes, no window titles). As a workaround set
`"attachMode": "BottomMost"` in the settings section of the configuration.

**Nothing happens when I start Paddock.**
Paddock is probably already running – look for its icon in the notification area (also behind the ^ arrow). Only one
instance runs at a time.

**Notification "config.json is invalid".**
You saved a configuration with a typing error. Paddock keeps working with the previous settings. Fix the file, or
restore a backup via the tray menu.

**Reporting a problem**
Please open an issue on GitHub and include your Windows version, display scaling, monitor setup and the relevant part
of the log file `%APPDATA%\Paddock\paddock.log`. Check the log for personal file names before posting.

## 19. Uninstalling

1. Tray → *Settings …* → untick *Start with Windows*.
2. Tray → *Exit*.
3. Delete the program folder and, if you want to remove your settings too, `%APPDATA%\Paddock`.

Paddock does not write anything else to your system. Autostart is a task in the Windows Task Scheduler
(*Paddock Autostart-…*) or, where tasks are not allowed, a registry entry; step 1 removes either.
