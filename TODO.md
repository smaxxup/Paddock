# TODO

## To try by hand (not covered by automated tests)

- [ ] Drop a file from another folder on the empty desktop → it appears in the paddock chosen for its type.
- [ ] Kill Paddock in Task Manager, start it again, quit it via the tray menu → Explorer's icons are back.
- [ ] *Rules & cleanup …* → *Move selected*, also to another drive.
- [ ] Restart Explorer; connect and disconnect a monitor; monitors with different scaling.
- [ ] Release zip on a fresh Windows 10 and Windows 11 without .NET.
- [ ] Stream Deck plugin on a real device.
- [ ] Widgets with real devices and launchers, see "Widgets" below.

## Later

- [ ] `global.json` to pin the .NET SDK.
- [ ] Show the version in the tray tooltip.

## Widgets

- [x] Homelab (ping/HTTP/TCP, CPU/RAM, notes)
- [x] Games (Steam / Epic / GOG) – Epic/GOG untested on a machine with those launchers
- [x] Calendar (ICS)
- [x] Tasks (Markdown checklist)
- [x] Recent files
- [x] Bambu Lab printer (LAN MQTT) – tested against a local test broker, not a real printer yet
- [x] Home Assistant (WebSocket, live, toggle/press) – tested against a fake Home Assistant, not a real instance yet
- [x] Data widget (JSON API) with value picker, templates and certificate pinning
- [x] Script (own PowerShell/Python/… scripts)
- [x] System usage (CPU, RAM, GPU) – tested with one NVIDIA card, not yet with AMD, Intel or several cards
- [x] Media control – tested against a silent test player, not yet with Spotify and browsers
- [ ] Shelf widget – park files from several folders, then drag them all out together
  - Stores only paths; never moves, copies or deletes a file itself. Missing files are greyed out.
  - Remove single entries, clear all, optionally clear after dragging out.
  - Check first: `PaddockWindow` refuses drops on widgets, so the view must accept and handle them itself.
