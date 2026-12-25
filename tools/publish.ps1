<#
  Builds a folder (and zip) that can be handed to testers: a self-contained Paddock.exe (no .NET install needed),
  a safe-start shortcut and a short readme in English and German.

  Usage:  powershell -ExecutionPolicy Bypass -File tools\publish.ps1
  Output: dist\Paddock-<version>\  and  dist\Paddock-<version>-win-x64.zip
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
[xml]$proj = Get-Content (Join-Path $repo 'src\Paddock.App\Paddock.App.csproj')
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$name = "Paddock-$version"
$dist = Join-Path $repo 'dist'
$out = Join-Path $dist $name
$zip = Join-Path $dist "$name-win-x64.zip"

# The folder is replaced: never do that to a Paddock that is running from it.
$running = Get-Process Paddock -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out\*" }
if ($running) { throw "Paddock läuft gerade aus $out. Bitte erst beenden oder <Version> erhöhen." }
Remove-Item $out, $zip -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $out -Force | Out-Null

Write-Host "Veröffentliche Paddock $version ..."
# Widget plugins: one folder each below plugins\, switched off until a paddock uses them.
$pluginLog = Join-Path $dist '.build-plugins.log'
$plugins = Start-Process powershell -PassThru -NoNewWindow -RedirectStandardOutput $pluginLog -ArgumentList (
    "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'build-plugins.ps1')`" -OutDir `"$(Join-Path $out 'plugins')`" " +
    "-ArtifactsPath `"$(Join-Path $dist '.build-plugins')`"")
$null = $plugins.Handle # keeps ExitCode readable after the process has ended
# Own artifacts path: never shares obj/ with a 'dotnet run' in the source tree.
# ReadyToRun: precompiled code, starts ~30 % faster (measured 2.8-4.2 s -> 2.1-2.3 s to the first frame).
dotnet publish (Join-Path $repo 'src\Paddock.App') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true -p:DebugType=none `
    --artifacts-path (Join-Path $dist '.build') -o $out -v q -nologo
$appExit = $LASTEXITCODE
$plugins.WaitForExit()
if ($appExit -ne 0) { throw "dotnet publish fehlgeschlagen" }
if ($plugins.ExitCode -ne 0) { Get-Content $pluginLog; throw "Build der Plugins fehlgeschlagen" }
Remove-Item $pluginLog
Get-ChildItem $out -Include *.pdb, *.xml -Recurse | Remove-Item -Force  # debug symbols, API docs: not needed by testers

Copy-Item (Join-Path $repo 'LICENSE'), (Join-Path $repo 'THIRD-PARTY-NOTICES.md') $out

if (Get-Command npm -ErrorAction SilentlyContinue) {
    & (Join-Path $PSScriptRoot 'pack-streamdeck.ps1') -OutDir (Join-Path $out 'Stream Deck')
} else {
    Write-Warning 'npm nicht gefunden – das Stream-Deck-Plugin fehlt in diesem Paket.'
}

Set-Content (Join-Path $out 'Paddock testen - try it (icons stay visible).cmd') -Encoding ASCII -Value @'
@echo off
rem Starts Paddock without hiding the normal desktop icons, to try it safely.
rem Startet Paddock, ohne die normalen Desktopsymbole auszublenden - zum gefahrlosen Ausprobieren.
start "" "%~dp0Paddock.exe" --keep-explorer-icons
'@

Set-Content (Join-Path $out 'README.txt') -Encoding UTF8 -Value @"
Paddock $version – desktop organizer for Windows 10/11
====================================================

START
  Double-click Paddock.exe. No installation and no .NET needed.
  To try it safely, start "Paddock testen - try it (icons stay visible).cmd" first: the normal desktop icons
  stay visible then.

  Windows may show "Windows protected your PC" (SmartScreen) because the file is not signed:
  "More info" -> "Run anyway".

  The language follows Windows: German on a German Windows, otherwise English. To choose it yourself:
  Settings -> General -> Sprache / Language.

HOW TO USE IT (in short)
  - Paddock icon at the bottom right in the notification area: right-click opens the menu (new paddocks, widgets,
    settings, profiles, exit).
  - New paddock: drag a rectangle on the empty desktop with the RIGHT mouse button.
  - Move: drag the title. Resize: drag an edge or corner. Double-click the title to roll it up.
  - Drag files from one paddock to another. Right-click a file = the normal Explorer menu.
  - Del deletes (recycle bin), F2 renames, Ctrl+mouse wheel changes the icon size.
  - Double-click the empty desktop to hide or show all paddocks.
  - Search: Ctrl+Alt+F.

PLUGINS (WIDGETS)
  Settings -> Plugins: switch on Homelab, Home Assistant, Bambu Lab, JSON data, Calendar and Games. Then choose
  "New widget" in the tray menu. Plugins that are switched off are not loaded. If you never need them, you can also
  delete their folders below "plugins".

COMING FROM ANOTHER ORGANIZER
  Tray menu -> Backup -> "Import from another organizer ...": takes over its boxes including the icons, if Paddock
  knows the format. Then quit the other program and switch off its autostart.

STREAM DECK
  Double-click the *.streamDeckPlugin file in the folder "Stream Deck". Paddock must be running to use the keys.
  Without the plugin: Stream Deck action "Open" with  Paddock.exe --toggle  (or --search, --profile "Name",
  --collapse "Title").

EXIT
  Right-click the Paddock icon in the notification area -> Exit. The normal desktop icons come back.
  If Paddock crashes and the desktop icons are missing: Task Manager -> "Windows Explorer" -> Restart.

DATA AND REMOVAL
  Settings: %APPDATA%\Paddock (config.json, backups, paddock.log).
  To remove: switch off "Start with Windows", exit Paddock, delete this folder and %APPDATA%\Paddock.

Paddock collects no data and sends nothing to the internet (except widgets you set up yourself and
the update check, if you switch it on).
"@

Set-Content (Join-Path $out 'LIES-MICH.txt') -Encoding UTF8 -Value @"
Paddock $version – Desktop-Organizer für Windows 10/11
=====================================================

STARTEN
  Paddock.exe doppelklicken. Es ist keine Installation und kein .NET nötig.
  Zum gefahrlosen Ausprobieren zuerst "Paddock testen - try it (icons stay visible).cmd" starten:
  dann bleiben die normalen Desktopsymbole sichtbar.

  Windows zeigt eventuell "Der Computer wurde durch Windows geschützt" (SmartScreen), weil die Datei
  nicht signiert ist: "Weitere Informationen" -> "Trotzdem ausführen".

  Die Sprache richtet sich nach Windows (Deutsch, sonst Englisch). Fest wählen: Einstellungen -> Allgemein.

BEDIENUNG (Kurzfassung)
  - Paddock-Symbol unten rechts im Infobereich: Rechtsklick öffnet das Menü (neue Paddocks, Widgets,
    Darstellung, Profile, Beenden).
  - Neues Paddock: mit gedrückter RECHTER Maustaste auf dem freien Desktop ein Rechteck ziehen.
  - Verschieben: Titel ziehen. Größe: Rand oder Ecke ziehen. Doppelklick auf den Titel klappt ein.
  - Dateien zwischen Paddocks hin- und herziehen. Rechtsklick auf eine Datei = normales Explorer-Menü.
  - Entf löscht (Papierkorb), F2 benennt um, Strg+Mausrad ändert die Symbolgröße.
  - Doppelklick auf den freien Desktop blendet alle Paddocks aus/ein.
  - Suche: Strg+Alt+F.

PLUGINS (WIDGETS)
  Einstellungen -> Plugins: Homelab, Home Assistant, Bambu Lab, JSON-Daten, Kalender und Spiele einschalten.
  Danach im Tray-Menü "Neues Widget" wählen. Ausgeschaltete Plugins werden nicht geladen. Wer sie nie braucht,
  kann ihren Ordner unter "plugins" auch löschen.

VON EINEM ANDEREN ORGANIZER UMSTEIGEN
  Tray-Menü -> Sicherung -> "Aus anderem Organizer importieren ...": übernimmt dessen Boxen samt Symbolen, wenn Paddock
  das Format kennt. Danach das andere Programm beenden und dessen Autostart ausschalten.

STREAM DECK
  Im Ordner "Stream Deck" die Datei *.streamDeckPlugin doppelklicken – die Stream-Deck-App installiert
  das Plugin. Danach gibt es dort die Kategorie "Paddock": Ein/Aus, Suche, Profil, Paddock ein-/ausklappen
  und Widget-Werte live auf der Taste. Paddock muss dafür laufen.
  Ohne Plugin geht es auch: Stream-Deck-Aktion "Öffnen" mit  Paddock.exe --toggle  (oder --search,
  --profile "Name", --collapse "Titel").

BEENDEN
  Rechtsklick auf das Paddock-Symbol im Infobereich -> Beenden. Die normalen Desktopsymbole kommen zurück.
  Falls Paddock abstürzt und die Desktopsymbole fehlen: Task-Manager -> "Windows-Explorer" -> Neu starten.

DATEN UND ENTFERNEN
  Einstellungen: %APPDATA%\Paddock (config.json, Backups, paddock.log).
  Entfernen: Paddock beenden, diesen Ordner und %APPDATA%\Paddock löschen.
  Falls "Mit Windows starten" aktiviert war, vorher im Tray-Menü wieder abschalten.

FEHLER MELDEN
  Bitte kurz beschreiben, was du gemacht hast und was passiert ist, und die Datei
  %APPDATA%\Paddock\paddock.log mitschicken.

Paddock sammelt keine Daten und sendet nichts ins Internet (außer Widgets, die du selbst
einrichtest, und der Update-Prüfung, falls du sie einschaltest).
"@

Compress-Archive -Path $out -DestinationPath $zip -Force
$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Fertig:"
Write-Host "  Ordner: $out"
Write-Host "  ZIP:    $zip ($size MB)"
