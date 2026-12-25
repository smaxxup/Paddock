# Paddock for Stream Deck

Control Paddock from an Elgato Stream Deck and show widget values live on the keys.

| Action | Key shows | Press |
|---|---|---|
| **Paddocks ein/aus** | whether paddocks are visible | hide / show all paddocks (like `Ctrl+Alt+H`) |
| **Suche** | – | open Paddock's search (like `Ctrl+Alt+F`) |
| **Profil wechseln** | profile name, lit while it is active | switch to that profile (or *Alle Paddocks*) |
| **Paddock ein-/ausklappen** | paddock title, rolled up or not | roll that paddock up / down |
| **Widget-Wert** | a value from a widget paddock, coloured by its state, with a progress bar where it fits | – |

Widget values come from the widgets you already have in Paddock – JSON data (Proxmox, Uptime Kuma, …), Homelab
checks, Bambu Lab (status, progress, remaining time, temperatures) and Home Assistant. The plugin needs
no tokens or addresses of its own.

## Install

1. Start Paddock (0.3.6 or newer).
2. Double-click `Paddock-StreamDeck-<version>.streamDeckPlugin` (in the `Stream Deck` folder of the Paddock download,
   or attached to the GitHub release). The Stream Deck app installs it.
3. Drag actions from the *Paddock* category onto keys. For profile, paddock and value keys pick the entry in the
   settings below the keys; the lists come from the running Paddock.

If Paddock is not running, keys show *Paddock aus* and come back on their own when it starts.

**Without the plugin:** the Stream Deck action *System → Öffnen* (open) can run `Paddock.exe --toggle`
(or `--search`, `--profile "Name"`, `--collapse "Title"`), see [docs/remote-control.md](../docs/remote-control.md).

## How it works

The plugin runs inside the Stream Deck app (Node.js) and talks to Paddock over a local named pipe that only your
Windows user can open – no network port, no internet access. Paddock sends the current state when something changes
(at most once a second); key images are drawn as SVG.

## Development

```powershell
cd streamdeck
npm ci --ignore-scripts      # the only dependency: ws (pinned in package-lock.json)
npm test                     # key rendering, escaping, pipe name

# End to end without a Stream Deck: plays the Stream Deck app, starts the real plugin, presses keys.
$env:PADDOCK_CONTROL_PIPE = "Paddock-e2e"     # isolated pipe, so a running Paddock is not touched
Paddock.exe --config <test dir> --render-test <dir> --render-delay 60
node tools\e2e.js

powershell -File ..\tools\pack-streamdeck.ps1  # → dist\Paddock-StreamDeck-<version>.streamDeckPlugin
powershell -File ..\tools\make-streamdeck-images.ps1   # after changing icons
```

For live development, link the folder into the Stream Deck app: `npx @elgato/cli link io.github.smaxxup.paddock.sdPlugin`.
