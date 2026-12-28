# Widgets, profiles and gaming mode

Paddock comes with these widgets. `tasks` and `recent` are part of the program. The others are plugins in the folder
`plugins` next to `Paddock.exe`: switch them on in *Settings … → Plugins*. A plugin that a paddock already uses is on
by itself; one that is off is not even loaded.

Each widget lives in its own paddock (`"kind": "Plugin"`); its id goes into
`pluginId` and its settings into `pluginSettings`. You can edit the settings via right-click on the paddock title →
*Edit widget …* or directly in `config.json`.

*Jeder Abschnitt endet mit einer kurzen deutschen Zusammenfassung.*

- [homelab – server checks and system stats](#homelab)
- [system-usage – CPU, memory and graphics card](#system-usage)
- [json – values from any JSON API](#json)
- [script – output of your own script](#script)
- [media – what is playing](#media)
- [bambu – Bambu Lab printer](#bambu)
- [homeassistant – Home Assistant](#homeassistant)
- [games – game launcher](#games)
- [calendar – upcoming events](#calendar)
- [tasks – Markdown checklist](#tasks)
- [recent – recently used files](#recent)
- [Profiles](#profiles)
- [Gaming mode](#gaming-mode)

General notes:

- Intervals have sensible minimums; very small values are raised.
- All network requests run in the background; the desktop never freezes because a server is slow.
- While gaming mode is active (or the paddock is hidden), widgets are paused and make no requests.
- Settings marked as **secret** are stored encrypted with Windows DPAPI for the current Windows user. A secret typed
  into `config.json` by hand as plain text is encrypted the next time the widget starts. Other values,
  including URLs and HTTP headers you type in, are stored as plain text in `config.json` – that is why the json
  widget has a separate `secret` setting. Keep that in mind before sharing your config.

---

## homelab

Reachability checks for your servers and devices, plus local CPU/RAM usage and free-text notes.

```json
{
  "showSystemStats": true,
  "probeIntervalSeconds": 30,
  "targets": [
    { "name": "NAS",      "kind": "ping", "address": "192.168.1.10",                 "timeoutMs": 2000 },
    { "name": "Nextcloud","kind": "http", "address": "https://cloud.example.com/status.php", "timeoutMs": 2000 },
    { "name": "SSH Pi",   "kind": "tcp",  "address": "pi.local:22",                   "timeoutMs": 2000 }
  ],
  "notes": ""
}
```

| Setting | Description |
|---|---|
| `showSystemStats` | Show CPU and RAM usage of this PC. |
| `probeIntervalSeconds` | Seconds between checks (minimum 5). |
| `targets[].name` | Label (the address is shown if empty). |
| `targets[].kind` | `ping` (ICMP echo; slow above 150 ms), `http` (GET request; status codes below 400 count as up, slow above 1000 ms), `tcp` (TCP connect; slow above 300 ms). |
| `targets[].address` | `ping`: host name or IP. `http`: full URL. `tcp`: `host:port`. |
| `targets[].timeoutMs` | Timeout per check. |
| `notes` | Free text shown below the checks. |

Each target shows a coloured dot: green = up, yellow = slow, red = down, grey = pending.

**Deutsch:** Prüft per Ping, HTTP oder TCP, ob Geräte im Heimnetz erreichbar sind (grün/gelb/rot), zeigt CPU- und
RAM-Auslastung des PCs und eigene Notizen. `kind` ist `ping`, `http` oder `tcp`; `address` ist Host/IP, URL bzw.
`host:port`.

---

## system-usage

How busy the processor, memory and graphics card of this PC are: percentage, bar and a line with the last 60 readings.

```json
{
  "showCpu": true,
  "showRam": true,
  "showGpu": true,
  "showHistory": true,
  "intervalSeconds": 2,
  "warnAt": 80,
  "critAt": 95
}
```

| Setting | Description |
|---|---|
| `showCpu`, `showRam`, `showGpu` | What is shown. For one paddock per value, add the widget several times and leave only one of them on. |
| `showHistory` | Show the history line (always 0 to 100 %, two minutes at the default interval). |
| `intervalSeconds` | Seconds between two readings (minimum 1). |
| `warnAt`, `critAt` | Percentage from which a value turns yellow or red. |

The graphics card's load comes from the same Windows counters as in Task Manager, so it works with NVIDIA, AMD and Intel without
extra tools: the busiest engine (3D, copy, video, …) counts. Used and total graphics memory appear next to it if the card has
its own memory. Several cards get a line each; hover over a line for the name of the hardware. Needs Windows 10, version 1709 or
later. The CPU value is the share of time the processor was busy; Task Manager also takes the clock speed into account and can
therefore show a different number.

Like every widget it pauses in [gaming mode](#gaming-mode) and starts a new history afterwards. To watch the load while a game
runs, e.g. on a second monitor, switch off both `hidePaddocks` and `pauseWidgets` there.

**Deutsch:** Zeigt, wie stark Prozessor, Arbeitsspeicher und Grafikkarte dieses PCs ausgelastet sind, mit Balken und Verlaufslinie.
Mit `showCpu`, `showRam` und `showGpu` lässt sich jeder Wert abschalten – wer je ein eigenes Paddock möchte, legt das Widget
mehrmals an und lässt jeweils nur einen Wert eingeschaltet. Funktioniert mit Grafikkarten aller Hersteller; der belegte
Grafikspeicher erscheint nur bei Karten mit eigenem Speicher. Im Spielmodus pausiert das Widget; wer die Werte
auch beim Spielen sehen will, schaltet dort `hidePaddocks` und `pauseWidgets` aus.

---

## json

Shows values from any HTTP endpoint that returns JSON – no code required. Ideal for status APIs of self-hosted services.

**Setting it up:** right-click the paddock title → *Edit widget …*. Pick a template (Proxmox VE, Uptime Kuma,
Glances, Pi-hole v5) or type the address, enter the secret, click *Fetch and show values*. The dialog lists every
value of the response with its path; a click adds it. For each shown value you set a label, format, unit, yellow/red
thresholds (`> 80`, `< 1`), texts for raw values (`1=online, 0=offline`) and the history line, with a live preview.
Everything below is what the dialog writes into `config.json`.

```json
{
  "url": "https://example.com/api/status",
  "secret": "",
  "headers": { "Authorization": "Bearer {secret}" },
  "intervalSeconds": 60,
  "allowSelfSigned": false,
  "certFingerprint": "",
  "items": [
    {
      "label": "Temperatur",
      "path": "$.data.temp",
      "format": "{0:0.0}",
      "unit": "°C",
      "warnAbove": null,
      "critAbove": null,
      "warnBelow": null,
      "critBelow": null,
      "sparkline": false,
      "map": null
    }
  ]
}
```

| Setting | Description |
|---|---|
| `url` | Endpoint (GET). May contain `{secret}`. |
| `secret` | **Secret**, stored encrypted (Windows DPAPI, current user). Insert it with the placeholder `{secret}` into `url` or any `headers` value, so tokens never end up in `config.json` as plain text. |
| `headers` | Optional request headers, e.g. `"Authorization": "Bearer {secret}"`. Values may contain `{secret}`. |
| `intervalSeconds` | Seconds between requests (at least 10). |
| `allowSelfSigned` | Accept a self-signed HTTPS certificate (Proxmox, NAS web interfaces, …). The certificate seen on the first request is pinned in `certFingerprint`; if the server later presents a different one, nothing is sent and the widget shows a warning. Certificates from a public CA are accepted as usual. |
| `certFingerprint` | SHA-256 of the pinned certificate, filled automatically. In the dialog, *Fetch* asks before accepting a changed certificate. |
| `items[].label` | Text shown in front of the value. |
| `items[].path` | Where the value is in the JSON, see [path syntax](#path-syntax). |
| `items[].format` | .NET composite format for numbers, e.g. `{0:0.0}`, `{0:N0}`, `{0:P1}` (percent of a 0…1 value), or `bytes` (→ `12,7 GB`) / `duration` (seconds → `3 T 4 Std`). Empty = up to two decimals. |
| `items[].unit` | Unit appended to the value, separated by a space (`"°C"` → `21.5 °C`). |
| `items[].warnAbove`, `critAbove` | Numeric thresholds: value above → warning (yellow) / critical (red). `null` = off. |
| `items[].warnBelow`, `critBelow` | Same for values below a threshold. |
| `items[].sparkline` | Draw a small history chart of the value (numeric values only; history is kept while Paddock runs). |
| `items[].map` | Texts for raw values, e.g. `{ "1": "online", "0": "offline" }`. Booleans are matched as `true` / `false`. The thresholds still use the raw number, so `"critBelow": 1` turns *offline* red. |

Value handling:

- JSON numbers are formatted with `format` and checked against the thresholds.
- Strings are shown unchanged. If a string contains a number (`"21.5"`, as Home Assistant returns its states), the
  thresholds and the sparkline still work, and `format` is applied when one is set.
- `true` / `false` are shown as *ja* / *nein*; objects and arrays as compact JSON.
- If the path does not exist, the line shows `–` with a warning.
- As soon as an item has at least one threshold, values inside the range are shown green (ok).

Never paste a token directly into `headers` or `url` – put it into `secret` and reference it with `{secret}`.

Security:

- Requests that carry credentials (the `{secret}`, any header, or `user:password@` in the address) are only sent over
  HTTPS, or over plain HTTP to home-network addresses (private IP ranges, `localhost`, `.local`, `.lan`, `.internal`, `.fritz.box`, `pi.hole`,
  single-label host names).
- Redirects are not followed, so a header with an API key never reaches another server; the widget shows where the
  server wanted to redirect to.
- Responses are limited to 4 MB and 20 seconds; the secret is never written to `paddock.log`.

### Example: Proxmox VE

Create an API token (*Datacenter → Permissions → API Tokens*, untick *Privilege Separation* or give the token the
role *PVEAuditor*), then use the *Proxmox VE* template:

```json
{
  "url": "https://proxmox:8006/api2/json/nodes/pve/status",
  "secret": "root@pam!paddock=<token uuid>",
  "headers": { "Authorization": "PVEAPIToken={secret}" },
  "allowSelfSigned": true,
  "items": [
    { "label": "CPU", "path": "$.data.cpu", "format": "{0:P0}", "warnAbove": 0.7, "critAbove": 0.9, "sparkline": true },
    { "label": "RAM", "path": "$.data.memory.used", "format": "bytes" },
    { "label": "Laufzeit", "path": "$.data.uptime", "format": "duration" }
  ]
}
```

`cpu` is a fraction (0.25 = 25 %), so its thresholds are fractions too.

### Path syntax

| Syntax | Meaning | Example |
|---|---|---|
| `$` | The root of the document | `$` |
| `.name` | Property | `$.data.temp` |
| `name` | The leading `$.` is optional | `data.temp` |
| `[0]` | Array element (0-based) | `$.results[0].value` |
| `[-1]` | Negative index counts from the end (`[-1]` = last element) | `$.history[-1].value` |
| `['key with space']` or `["key"]` | Property whose name contains spaces or special characters | `$.uptimeList['1_24']` |

Paths can be combined freely: `$.sensors[2]['last value'].c`.

### Example: Uptime Kuma

Uptime Kuma's public **status page** API needs no token. Create a status page (slug e.g. `home`), then:

```json
{
  "url": "https://kuma.example.com/api/status-page/heartbeat/home",
  "headers": {},
  "intervalSeconds": 60,
  "items": [
    { "label": "NAS uptime 24 h", "path": "$.uptimeList['1_24']", "format": "{0:P2}", "warnBelow": 0.99, "critBelow": 0.95 },
    { "label": "Web uptime 24 h", "path": "$.uptimeList['2_24']", "format": "{0:P2}", "warnBelow": 0.99, "critBelow": 0.95 },
    { "label": "NAS", "path": "$.heartbeatList['1'][-1].status", "critBelow": 1, "map": { "1": "online", "0": "offline" } }
  ]
}
```

The number before `_24` is the monitor id (visible in the monitor's URL in Uptime Kuma). `[-1]` picks the latest
heartbeat; its `status` is `1` when the monitor is up.

### Example: Pi-hole

Pi-hole v6 (`/api/stats/summary`):

```json
{
  "url": "http://pi.hole/api/stats/summary",
  "headers": {},
  "intervalSeconds": 60,
  "items": [
    { "label": "Queries today", "path": "$.queries.total", "format": "{0:N0}" },
    { "label": "Blocked",       "path": "$.queries.percent_blocked", "format": "{0:0.0}", "unit": "%" }
  ]
}
```

The v6 API requires a session when a web password is set. Sessions expire, which a static header cannot handle; either
allow unauthenticated read access from your LAN, or use the [script](#script) widget with a script that logs in.

Pi-hole v5 (`/admin/api.php`):

```json
{
  "url": "http://pi.hole/admin/api.php?summaryRaw&auth={secret}",
  "secret": "<API token from Settings → API>",
  "intervalSeconds": 60,
  "items": [
    { "label": "Blocked today", "path": "$.ads_blocked_today", "format": "{0:N0}" },
    { "label": "Blocked",       "path": "$.ads_percentage_today", "format": "{0:0.0}", "unit": "%" }
  ]
}
```

### Example: Home Assistant

Create a **long-lived access token** in Home Assistant (your profile → *Security* → *Long-lived access tokens*), then
query a single entity with `/api/states/<entity_id>`:

```json
{
  "url": "http://homeassistant.local:8123/api/states/sensor.outdoor_temperature",
  "secret": "<long-lived token>",
  "headers": { "Authorization": "Bearer {secret}" },
  "intervalSeconds": 60,
  "items": [
    { "label": "Outside", "path": "$.state", "unit": "°C", "warnAbove": 30, "critAbove": 35, "sparkline": true },
    { "label": "Humidity", "path": "$.attributes.humidity", "unit": "%" }
  ]
}
```

Home Assistant returns `state` as a string, so it is shown as delivered (no `format`), while thresholds and the
sparkline still work because the string contains a number. Remember to replace `°C` if your sensor uses another unit.

One json widget queries one URL. For several entities create several widgets, or use a template sensor.

**Deutsch:** Zeigt Werte aus einer beliebigen JSON-Schnittstelle an, ohne Programmierung. Einrichtung per Rechtsklick
auf den Titel → *Widget bearbeiten …*: Vorlage wählen (Proxmox, Uptime Kuma, Glances, Pi-hole v5) oder Adresse
eintragen, *Abrufen* klicken und die gewünschten Werte aus der Liste anklicken. Pro Wert lassen sich Beschriftung,
Format (`{0:P0}`, `bytes`, `duration`, …), Einheit, Gelb-/Rot-Schwellen (`> 80`, `< 1`), Texte (`1=online, 0=offline`)
und eine Verlaufskurve einstellen. Tokens gehören in das Geheimnis (verschlüsselt gespeichert) und werden mit
`{secret}` in Adresse oder Header eingesetzt; mit Zugangsdaten wird nur über HTTPS oder im Heimnetz abgefragt,
Weiterleitungen werden nicht verfolgt. Selbstsignierte Zertifikate (Proxmox, NAS) lassen sich erlauben – das
Zertifikat wird beim ersten Abruf gemerkt.

---

## script

Runs a command periodically and shows what it prints. Anything you can script, you can put on the desktop.

Right-click the title → *Edit widget …* → *Choose script …* fills in the right command for `.ps1`, `.py`, `.js`, `.bat` and
`.cmd` files; *Try it now* runs it and shows its output. A new widget runs nothing until you have chosen something. Click the
status line at the bottom of the widget to run the script at once.

```json
{
  "command": "powershell",
  "arguments": "-NoProfile -File C:\\scripts\\status.ps1",
  "intervalSeconds": 60,
  "timeoutSeconds": 20
}
```

| Setting | Description |
|---|---|
| `command` | Executable, e.g. `powershell`, `pwsh`, `python`, or a full path. Environment variables are replaced here and in `arguments`. |
| `arguments` | Command-line arguments. Stored as plain text: don't put passwords or tokens here. |
| `intervalSeconds` | Seconds between runs, at least 5. A run that takes longer is never started twice. |
| `timeoutSeconds` | The process and everything it started is stopped if it runs longer (1 to 600). |

The script runs hidden, with your user rights, and must print **JSON to stdout** in one of two forms:

```json
{ "items": [ { "label": "Backup", "value": "OK", "state": "ok", "detail": "vor 2 h" } ] }
```

| Field | Description |
|---|---|
| `label` | Name of the line. |
| `value` | Value text. |
| `state` | Optional. Green: `ok`, `up`, `good`, `green`. Yellow: `warn`, `warning`, `slow`, `yellow`. Red: `crit`, `critical`, `error`, `down`, `red`. Case-insensitive; anything else = no colour. |
| `detail` | Tooltip of the line. Optional. |
| `progress` | Optional, 0 to 1: shows a bar below the line. |

or free text:

```json
{ "text": "free text" }
```

Output that is not valid JSON (or JSON in neither form) is shown as **plain text** (up to 2000 characters), so a broken
script is visible instead of silently showing nothing. If the script ends with an exit code other than 0, the widget shows the code
and the first line of stderr next to the last values. Output is read as UTF-8, or else in the code page of the console.
Save a `.ps1` with umlauts as *UTF-8 with BOM*; Windows PowerShell misreads it otherwise.

### PowerShell example

`C:\scripts\status.ps1`:

```powershell
$items = @()

# Last successful backup: newest file in a backup folder
$last = Get-ChildItem 'D:\Backups' -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($last) {
    $age = (Get-Date) - $last.LastWriteTime
    $state = if ($age.TotalHours -lt 26) { 'ok' } elseif ($age.TotalHours -lt 72) { 'warn' } else { 'crit' }
    $items += @{ label = 'Backup'; value = $last.LastWriteTime.ToString('g'); state = $state; detail = ('vor {0:0} h' -f $age.TotalHours) }
} else {
    $items += @{ label = 'Backup'; value = 'none'; state = 'crit' }
}

# Free space on C:
$c = Get-PSDrive C
$freeGb = [math]::Round($c.Free / 1GB)
$items += @{ label = 'C: free'; value = "$freeGb GB"; state = $(if ($freeGb -gt 50) { 'ok' } elseif ($freeGb -gt 15) { 'warn' } else { 'crit' }) }

@{ items = $items } | ConvertTo-Json -Depth 4 -Compress
```

### Python example

```json
{ "command": "python", "arguments": "C:\\scripts\\status.py", "intervalSeconds": 300, "timeoutSeconds": 20 }
```

`C:\scripts\status.py`:

```python
import json, shutil, urllib.request

items = []

total, used, free = shutil.disk_usage("C:\\")
free_gb = free // 2**30
items.append({"label": "C: free", "value": f"{free_gb} GB",
              "state": "ok" if free_gb > 50 else "warn" if free_gb > 15 else "crit"})

try:
    with urllib.request.urlopen("https://example.com/health", timeout=5) as r:
        items.append({"label": "Website", "value": str(r.status), "state": "ok" if r.status == 200 else "warn"})
except Exception as e:
    items.append({"label": "Website", "value": "down", "state": "crit", "detail": str(e)[:60]})

print(json.dumps({"items": items}))
```

> Scripts run with your full user rights. Only configure scripts you wrote or trust.

**Deutsch:** Führt in einem Intervall ein eigenes Programm/Skript aus (PowerShell, Python, …) und zeigt dessen Ausgabe.
Das Skript schreibt JSON nach stdout: entweder `{"items":[{"label":…,"value":…,"state":"ok|warn|crit","detail":…}]}`
(auch `up`/`down`/`warning`/`error`/`green`/`yellow`/`red`) oder `{"text":"freier Text"}`. Andere Ausgaben werden als
Klartext angezeigt, damit Fehler sichtbar sind. Läuft es länger als `timeoutSeconds`, wird es beendet. Am einfachsten über
*Widget bearbeiten …* → *Skript auswählen …*; *Jetzt ausprobieren* zeigt die Ausgabe. Zugangsdaten gehören nicht in die Argumente.

---

## media

What is playing on this PC, with cover, title, artist, a time bar and buttons for previous, play/pause and next. It works with
every player that reports to Windows – Spotify, browsers, the Windows media player and many others; the same ones
that appear in the volume flyout. No sign-in and no network access.

```json
{ "showCover": true, "showProgress": true }
```

| Setting | Description |
|---|---|
| `showCover` | Show the cover, if the player provides one. |
| `showProgress` | Show the time bar. Live streams have none. |

If several players are open, the widget follows the one Windows considers current. Click the player's name (*Spotify ›*) to
switch to the next one. Buttons the player does not support are greyed out. Needs Windows 10, version 1809 or later.

**Deutsch:** Zeigt, was gerade läuft (Spotify, Browser, Medienwiedergabe, …), mit Cover, Zeitleiste und Knöpfen für Zurück,
Wiedergabe/Pause und Weiter. Bei mehreren Playern wechselt ein Klick auf den Namen des Players zum nächsten. Keine
Anmeldung, kein Netzwerkzugriff.

---

## bambu

Live status of a Bambu Lab printer (X1, P1, A1 series) in your local network – no Bambu account, no cloud.

```json
{ "host": "192.168.1.50", "serial": "01P00A000000000", "accessCode": "", "notifyOnFinish": true }
```

| Setting | Description |
|---|---|
| `host` | IP address of the printer. |
| `serial` | Serial number (printer screen → Settings → Device, or Bambu Studio → Device). |
| `accessCode` | LAN access code from the printer screen. Stored encrypted (DPAPI, current Windows user). |
| `notifyOnFinish` | Notification when a print finishes or fails. |
| `certFingerprint` | Filled in automatically: SHA-256 of the printer's certificate, remembered on the first successful connection. Clear it after resetting the printer. |

Shows state, progress, job name, layer, remaining time and estimated end, speed level, nozzle/bed/chamber temperature
and the loaded AMS filament colours (active slot highlighted). Paddock connects to the printer's MQTT interface
(TLS, port 8883, user `bblp`), subscribes to `device/<serial>/report` and requests the full state with `pushall`.
It only reads status and never sends print commands.

The printer uses a self-signed certificate that no certificate authority can vouch for, so Paddock pins it on first use:
the fingerprint seen at the first successful login is stored in `certFingerprint`, and from then on Paddock only
connects to a printer presenting exactly that certificate. If another one shows up, the connection is refused during
the TLS handshake – before the access code is sent – and the widget explains what happened. After a factory reset of
the printer (new certificate), clear `certFingerprint` in the widget settings.

**Deutsch:** Druckerstatus im Heimnetz (IP, Seriennummer, LAN-Zugangscode). Liest nur, sendet keine Befehle. Das
Zertifikat des Druckers wird beim ersten Verbinden gemerkt; meldet sich später ein anderes, verbindet Paddock nicht
und sendet den Zugangscode nicht. Nach dem Zurücksetzen des Druckers `certFingerprint` leeren.

## homeassistant

Entities from [Home Assistant](https://www.home-assistant.io/): sensors update live, lights, switches and scenes can be
operated with a click.

Setup: right-click the paddock title → *Edit widget …*. Enter the address and a **long-lived access token**
(in Home Assistant click your **user name at the bottom left** of the sidebar – not *Settings* – → tab *Security* →
scroll down to *Long-lived access tokens* → *Create token*; directly: `http://<your-ha>:8123/profile/security`). The
token is shown only once, copy it right away. Click
*Verbinden und Entitäten laden* and tick the entities you want. The list is grouped by area and searchable;
diagnostic/configuration, hidden and disabled entities are only shown with *Technische Entitäten*.

```json
{
  "url": "http://homeassistant.local:8123",
  "token": "",
  "entities": ["light.office", "sensor.office_temperature", "switch.coffee", "scene.movie_night"],
  "groupByArea": true
}
```

| Setting | Description |
|---|---|
| `url` | Address of Home Assistant. A copied dashboard URL works too (only scheme, host and port are used). |
| `token` | Long-lived access token. **Secret:** stored encrypted (DPAPI, current Windows user). Only sent over `https://`, or over plain `http://` to addresses in your home network. |
| `entities` | Entity ids in display order. |
| `groupByArea` | Group the rows by Home Assistant area. |

What a click does:

| Entities | Click | Mouse wheel |
|---|---|---|
| `light`, `switch`, `input_boolean`, `fan`, `humidifier`, `automation`, `cover` (blinds, shutters) | toggle on/off (open/close) | lights with brightness: ±10 % while the pointer is over the switch |
| `scene`, `script` | activate / run | – |
| `button`, `input_button` | press | – |
| everything else (sensors, `binary_sensor`, `climate`, `person`, …) | display only | – |

**Locks, alarm panels and garage doors/gates are deliberately display-only** – a misclick on the desktop must never
open the front door.

Paddock uses Home Assistant's WebSocket API: one connection, live updates via `subscribe_entities` (no polling),
automatic reconnect (5 s … 2 min). While the paddock is hidden or gaming mode is active the connection is closed.
Values are translated and shown with units (`21.4 °C`, `Open`, `Locked`). Area names need the registries
(`config/*_registry/list`); if the token's user may not read them, the rows are simply not grouped.

**Deutsch:** Home-Assistant-Entitäten live anzeigen und Lichter, Schalter, Szenen per Klick bedienen (Mausrad über dem
Schalter dimmt). Adresse und langlebigen Zugriffstoken eintragen, verbinden, Entitäten anhaken. Schlösser,
Alarmanlagen und Garagentore sind absichtlich nur Anzeige.

## games

Lists installed games with their covers. A click starts the game through its store client.

```json
{
  "sources": ["steam", "epic", "gog"],
  "sort": "lastPlayed",
  "showCovers": true,
  "max": 0
}
```

| Setting | Description |
|---|---|
| `sources` | Which libraries to scan: `steam`, `epic`, `gog`. |
| `sort` | `lastPlayed` or `name`. |
| `showCovers` | Show cover images (otherwise a compact list). |
| `max` | Maximum number of games; `0` = all. |

Games are launched via the respective client (Steam, Epic Games Launcher, GOG Galaxy), so overlays, cloud saves and
updates work as usual. Only locally installed games are listed; no account login is needed.

**Deutsch:** Zeigt installierte Spiele aus Steam, Epic und GOG mit Cover; ein Klick startet das Spiel über den
jeweiligen Store-Client. Sortierung nach zuletzt gespielt oder Name, `max` begrenzt die Anzahl (0 = alle).

---

## calendar

Shows upcoming events from one or more ICS (iCalendar) feeds.

```json
{
  "feeds": ["https://outlook.office365.com/owa/calendar/…/calendar.ics", "C:\\path\\calendar.ics"],
  "days": 3,
  "max": 8,
  "intervalMinutes": 15
}
```

| Setting | Description |
|---|---|
| `feeds` | ICS URLs or local `.ics` files. **Secret:** stored encrypted (DPAPI, current Windows user), because a published or "secret address" link gives anyone who has it read access to the whole calendar. |
| `days` | How many days ahead to show. |
| `max` | Maximum number of events. |
| `intervalMinutes` | How often the feeds are downloaded. |

Where to get an ICS link:

- **Outlook / Microsoft 365:** Outlook on the web → *Settings* → *Calendar* → *Shared calendars* → *Publish a
  calendar* → choose the calendar and "Can view all details" → copy the **ICS** link.
- **Google Calendar:** *Settings* → your calendar → *Integrate calendar* → **Secret address in iCal format**.

If an event contains a Microsoft Teams, Zoom or Google Meet link, a **Join** button opens it.

> ICS links are secret – anyone with the link can read your calendar. Paddock therefore stores them encrypted
> (Windows DPAPI, current user); an address typed into `config.json` by hand is encrypted when the widget starts.

**Deutsch:** Zeigt die nächsten Termine aus ICS-Kalendern (Outlook „Kalender veröffentlichen“ → ICS-Link, Google
„Privatadresse im iCal-Format“) oder lokalen `.ics`-Dateien. Enthält ein Termin einen Teams-, Zoom- oder Meet-Link,
erscheint ein „Beitreten“-Knopf. ICS-Links sind geheim zu halten.

---

## tasks

A to-do list stored as a Markdown checklist file.

```json
{ "file": "{Documents}\\Paddock-Aufgaben.md", "hideDone": false }
```

| Setting | Description |
|---|---|
| `file` | Path of the Markdown file. Supports path tokens like `{Documents}`. Created if it does not exist. |
| `hideDone` | Hide checked items. The button "Erledigte entfernen" deletes them from the file. |

The file uses standard Markdown task syntax, so you can also edit it in any editor, sync it with OneDrive/Nextcloud
or keep it in Obsidian:

```markdown
- [ ] Renew domain
- [x] Update NAS firmware
- [ ] Order printer toner
```

In the widget you can tick and untick items and add new ones. Other lines in the file are left untouched.

**Deutsch:** Aufgabenliste als Markdown-Datei (`- [ ] Eintrag`). Im Widget lassen sich Einträge abhaken und neue
hinzufügen; die Datei kann parallel in jedem Editor bearbeitet werden.

---

## recent

Shows the files you used most recently.

```json
{ "max": 20, "extensions": ".docx,.xlsx,.pptx,.pdf" }
```

| Setting | Description |
|---|---|
| `max` | Number of files shown. |
| `extensions` | Comma-separated list of extensions to include. Empty = all files. |

Click opens the file; the list is built from Windows' own record of recently used files.

**Deutsch:** Zeigt zuletzt verwendete Dateien, optional gefiltert nach Endungen (leer = alle). Ein Klick öffnet die Datei.

---

## Profiles

Profiles are named sets of visible paddocks – for example *Work*, *Gaming*, *Evening*.

```json
"profiles": [
  {
    "name": "Arbeit",
    "paddocks": ["<paddock id>", "<paddock id>"],
    "hotkey": "Ctrl+Alt+1",
    "whenGaming": false,
    "schedule": { "days": "Mo-Fr", "from": "08:00", "to": "17:00" }
  },
  { "name": "Gaming", "paddocks": ["<id of the games paddock>"], "hotkey": "Ctrl+Alt+2", "whenGaming": true }
],
"activeProfile": null
```

| Field | Description |
|---|---|
| `name` | Name shown in the tray menu. |
| `paddocks` | Ids of the paddocks visible in this profile (see `paddocks[].id`). Empty = all paddocks. |
| `hotkey` | Optional global hotkey to switch to this profile. |
| `whenGaming` | Activate automatically while a fullscreen game runs. |
| `schedule` | Optional time window in which the profile is active automatically. `days`: e.g. `"Mo-Fr"`, `"Sa,So"`, `"Mon-Fri"`; `from` / `to`: `"HH:mm"`. |

Switching: tray menu → **Profile** lists all profiles plus "all paddocks". The choice is stored as `activeProfile`.
`activeProfile: null` means all paddocks are visible – unless a scheduled profile's time window applies.
Hidden paddocks keep their position and their widgets are paused.

**Deutsch:** Profile sind benannte Sätze sichtbarer Paddocks (z. B. Arbeit, Gaming, Abend). Umschalten über das
Tray-Menü **Profil** oder per Hotkey; optional automatisch nach Zeitplan (`schedule`) oder beim Spielen
(`whenGaming`). `activeProfile: null` = alle Paddocks sichtbar.

---

## Gaming mode

```json
"settings": {
  "gamingMode": { "enabled": true, "hidePaddocks": true, "pauseWidgets": true }
}
```

When a fullscreen game or presentation is detected on a monitor:

- if a profile with `whenGaming: true` exists, it is activated;
- otherwise, if `hidePaddocks` is on, all paddocks are hidden;
- if `pauseWidgets` is on, all widgets stop polling (no network or CPU use).

When the fullscreen application ends, the previous state is restored and widgets refresh once.

| Field | Default | Description |
|---|---|---|
| `enabled` | `true` | Detect fullscreen games/presentations. |
| `hidePaddocks` | `true` | Hide paddocks while gaming (unless a `whenGaming` profile exists). |
| `pauseWidgets` | `true` | Pause widget polling while gaming. |

**Deutsch:** Der Spielmodus erkennt Vollbild-Spiele und -Präsentationen. Dann wird ein Profil mit `whenGaming: true`
aktiviert, sonst werden die Paddocks ausgeblendet (`hidePaddocks`), und Widgets pausieren (`pauseWidgets`). Nach dem
Beenden ist alles wieder wie vorher.
