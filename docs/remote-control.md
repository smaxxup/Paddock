# Remote control

A running Paddock can be controlled from shortcuts, scripts, AutoHotkey, the Stream Deck (with or without the
[plugin](../streamdeck/README.md)) or the task scheduler.

## Command line

Starting `Paddock.exe` again with one of these options hands the command to the running instance and exits:

| Option | Effect |
|---|---|
| `--toggle` | Hide / show all paddocks |
| `--show`, `--hide` | Show / hide all paddocks |
| `--search` | Open the search |
| `--profile "Name"` | Switch to a profile; `--profile` without a name shows all paddocks |
| `--collapse "Title"` | Roll a paddock up or down (title or id) |

If Paddock is not running, the option is ignored and Paddock simply starts. Errors (e.g. unknown profile) are written
to `paddock.log`.

**Deutsch:** Ein zweiter Start von `Paddock.exe` mit `--toggle`, `--show`, `--hide`, `--search`, `--profile "Name"`
oder `--collapse "Titel"` steuert das laufende Paddock – z. B. aus einer Verknüpfung oder der Stream-Deck-Aktion
*Öffnen*.

## Pipe protocol

For programs that want feedback (the Stream Deck plugin uses this): a named pipe `\\.\pipe\Paddock-<user name>`
(letters and digits of the Windows user name). Only the signed-in user can open it; there is no network listener.

One JSON object per line (UTF-8, `\n`). Every request may carry an `id`, which the answer repeats.

| Request | Answer |
|---|---|
| `{"cmd":"status"}` | `{"ok":true,"state":{…}}` |
| `{"cmd":"toggle"}`, `"show"`, `"hide"`, `"search"` | `{"ok":true,"state":{…}}` |
| `{"cmd":"profile","name":"Arbeit"}` (`null` = all paddocks) | `{"ok":true,…}` or `{"ok":false,"error":"…"}` |
| `{"cmd":"collapse","paddock":"Downloads"}` | as above |
| `{"cmd":"subscribe"}` | `{"ok":true,"state":{…}}`, then `{"event":"state","state":{…}}` on every change |

The state:

```json
{
  "version": "0.3.6",
  "hidden": false,
  "profile": "Arbeit",
  "profiles": ["Arbeit", "Gaming"],
  "paddocks": [{ "id": "…", "title": "Downloads", "kind": "Folder", "collapsed": false, "visible": true }],
  "values": [{ "id": "<paddock id>/$.data.cpu", "paddock": "Proxmox", "label": "CPU", "text": "23 %", "level": "ok", "progress": null }]
}
```

`level` is `none`, `ok`, `warning` or `critical`; `progress` is 0…1 where a widget has one (print job). Widget values
come from plugins that implement `IWidgetValues` (see [plugins.md](plugins.md)).

PowerShell example:

```powershell
$pipe = New-Object System.IO.Pipes.NamedPipeClientStream '.', "Paddock-$env:USERNAME", 'InOut'
$pipe.Connect(2000)
$w = New-Object System.IO.StreamWriter $pipe; $w.AutoFlush = $true
$r = New-Object System.IO.StreamReader $pipe
$w.WriteLine('{"cmd":"status"}'); ($r.ReadLine() | ConvertFrom-Json).state.values | Format-Table paddock, label, text
$pipe.Dispose()
```
