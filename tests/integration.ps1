<#
  Paddock integration tests. Runs isolated instances (own config, own test desktop, render-test mode without
  hooks/hotkeys/tray), so a normally running Paddock and the real desktop are not touched.

  Usage:  powershell -ExecutionPolicy Bypass -File tests\integration.ps1 [-Exe Paddock.exe] [-Part basics|robust|plugins|views|idle|windows]
  Without -Part the first five, independent parts run at the same time, each with its own folder below %TEMP%\paddock-it.
  The last one, "windows", runs alone afterwards: for about 40 seconds it switches between real windows and shows the
  desktop (Win+D), so leave mouse and keyboard alone.
#>
param([string]$Exe, [ValidateSet("", "basics", "robust", "plugins", "views", "idle", "windows")][string]$Part = "")

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path $env:TEMP "paddock-it"
$results = [System.Collections.Generic.List[object]]::new()

if (-not $Exe) {
    $Exe = Join-Path $root "bin\Paddock.exe"
    Write-Host "Baue Paddock nach $root\bin ..."
    dotnet build (Join-Path $repo "src\Paddock.App") -v q -nologo -o (Join-Path $root "bin") | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen" }
    & (Join-Path $repo "tools\build-plugins.ps1") -OutDir (Join-Path $root "bin\plugins") | Out-Null
}

if (-not $Part) {
    function Start-Part([string]$p) {
        $log = Join-Path $root "$p.log"
        New-Item -ItemType Directory $root -Force | Out-Null
        $process = Start-Process powershell -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err" `
            -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Exe `"$Exe`" -Part $p"
        $null = $process.Handle # keeps ExitCode readable after the process has ended
        [pscustomobject]@{ Process = $process; Log = $log }
    }
    $script:sum = 0
    function Wait-Part($run) {
        $run.Process.WaitForExit()
        Get-Content $run.Log, "$($run.Log).err"
        $script:sum += [math]::Abs($run.Process.ExitCode)
    }
    $runs = "basics", "robust", "plugins", "views", "idle" | ForEach-Object { Start-Part $_ }
    foreach ($run in $runs) { Wait-Part $run }
    Wait-Part (Start-Part "windows")
    exit $sum
}
$root = Join-Path $root $Part

function Reset-Env {
    Remove-Item $root\desk, $root\desk-offline, $root\downloads, $root\downloads-offline, $root\cfg, $root\render -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory "$root\desk", "$root\downloads", "$root\cfg" -Force | Out-Null
    Set-Content "$root\downloads\Setup.zip" "x"
}

# A widget DLL whose dependency is missing (its base class lives in another DLL that is not in the plugin folder).
function New-BrokenPlugin {
    $dep = Join-Path $root "plugin-dep\PluginDep.dll"
    New-Item -ItemType Directory (Split-Path $dep), "$root\cfg\plugins\Kaputt" -Force | Out-Null
    Add-Type -TypeDefinition 'namespace PluginDep { public class Base { } }' -OutputAssembly $dep -OutputType Library
    Add-Type -TypeDefinition 'namespace Kaputt { public class Widget : PluginDep.Base { } }' -ReferencedAssemblies $dep `
        -OutputAssembly "$root\cfg\plugins\Kaputt\Kaputt.dll" -OutputType Library
}

# Builds the sample plugin and installs it the way its README describes.
function Install-SamplePlugin {
    dotnet build (Join-Path $repo "samples\Paddock.SamplePlugin") -c Release -v q -nologo -o "$root\sample" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Build des Beispiel-Plugins fehlgeschlagen" }
    New-Item -ItemType Directory "$root\cfg\plugins\Clock" -Force | Out-Null
    Copy-Item "$root\sample\*" "$root\cfg\plugins\Clock" -Recurse -Exclude Paddock.Plugins.Abstractions.dll
}

function New-Shortcut([string]$name, [string]$target) {
    $ws = New-Object -ComObject WScript.Shell
    $lnk = $ws.CreateShortcut("$root\desk\$name.lnk"); $lnk.TargetPath = $target; $lnk.Save()
}

function New-TestDesktop {
    New-Shortcut "Notepad" "$env:WINDIR\notepad.exe"
    New-Shortcut "Paint" "$env:WINDIR\system32\mspaint.exe"
    New-Shortcut "Rechner" "$env:WINDIR\system32\calc.exe"
    Set-Content "$root\desk\Rechnung.pdf" "x"; Set-Content "$root\desk\Brief.docx" "x"
    Set-Content "$root\desk\Foto.png" "x"; Set-Content "$root\desk\Archiv.zip" "x"
    New-Item -ItemType Directory "$root\desk\Projekt" | Out-Null
    Set-Content "$root\desk\versteckt.txt" "x"; (Get-Item "$root\desk\versteckt.txt").Attributes = 'Hidden'
}

# Starts a render-test instance; $During runs while it is up (after $WaitBefore seconds).
# The checks compare German texts; "" leaves the language to config.json and Windows.
function Invoke-Paddock([int]$Delay = 5, [scriptblock]$During = $null, [int]$WaitBefore = 2, [string]$Language = "de") {
    $args = "--config `"$root\cfg`" --desktop `"$root\desk`" --downloads `"$root\downloads`" --keep-explorer-icons --render-test `"$root\render`" --render-delay $Delay"
    if ($Language) { $args += " --language $Language" }
    $startups = { @(Get-Content "$root\cfg\paddock.log" -Encoding UTF8 -ErrorAction SilentlyContinue | Where-Object { $_ -match 'Start bis erstes Bild' }).Count }
    $before = & $startups
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process $Exe -ArgumentList $args -PassThru
    $sample = $null
    if ($During) {
        # A fixed wait is not enough on a busy PC: the config watcher only exists once startup has finished.
        while ((& $startups) -le $before -and $sw.Elapsed.TotalSeconds -lt 20) { Start-Sleep -Milliseconds 200 }
        Start-Sleep -Seconds $WaitBefore
        & $During $p
    }
    if (-not $p.WaitForExit(($Delay + 30) * 1000)) { $p.Kill(); throw "Paddock hat sich nicht beendet" }
    $log = Get-Content "$root\cfg\paddock.log" -Encoding UTF8 -ErrorAction SilentlyContinue
    $counts = @{}
    foreach ($l in $log) { if ($l -match 'render-test: (.+?) \d+x\d+ DIP, (\d+) Elemente') { $counts[$Matches[1]] = [int]$Matches[2] } }
    [pscustomobject]@{ ExitCode = $p.ExitCode; Counts = $counts; Log = $log; Seconds = $sw.Elapsed.TotalSeconds }
}

function Check([string]$name, [bool]$ok, [string]$detail = "") {
    $results.Add([pscustomobject]@{ Test = $name; Ergebnis = $(if ($ok) { "OK" } else { "FEHLER" }); Detail = $detail })
}

function Paddock-Id([string]$title) {
    (Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json).paddocks | Where-Object title -eq $title | Select-Object -ExpandProperty id
}

if ($Part -eq "basics") {
# --- T1: first start, default rules sort the test desktop -------------------------------------------
Reset-Env; New-TestDesktop
$r = Invoke-Paddock
$c = $r.Counts
Check "Start + saubere Beendigung" ($r.ExitCode -eq 0) "Exitcode $($r.ExitCode), $([math]::Round($r.Seconds,1)) s"
Check "Standardkonfiguration angelegt" (Test-Path "$root\cfg\config.json")
Check "Regel: Verknüpfungen → Programme" ($c['Programme'] -eq 3) "Programme=$($c['Programme'])"
Check "Regel: Dokumente (.pdf/.docx)" ($c['Dokumente'] -eq 2) "Dokumente=$($c['Dokumente'])"
Check "Sammel-Paddock bekommt den Rest, versteckte Dateien nicht" ($c['Desktop'] -eq 3) "Desktop=$($c['Desktop']) (erwartet Foto.png, Archiv.zip, Projekt)"
Check "Keine Fehler im Log" (-not ($r.Log -match '\[ERROR\]')) (($r.Log -match '\[ERROR\]') -join ' | ')
Check "Ordner-Paddock zeigt den Test-Ordner, nicht die echten Downloads" ($c['Downloads'] -eq 1) "Downloads=$($c['Downloads'])"
Check "Alle Icons geladen" (-not ($r.Log -match 'ohne Icon: [1-9]')) (($r.Log -match 'ohne Icon: [1-9]') -join ' | ')

# --- T2: live file changes are picked up (FileSystemWatcher, debounced) --------------------------------
$r = Invoke-Paddock -Delay 7 -During {
    Set-Content "$root\desk\Neu.pdf" "x"
    Remove-Item "$root\desk\Paint.lnk"
    Rename-Item "$root\desk\Archiv.zip" "Archiv2.zip"
}
$c = $r.Counts
Check "Live: neue Datei erscheint" ($c['Dokumente'] -eq 3) "Dokumente=$($c['Dokumente'])"
Check "Live: gelöschte Datei verschwindet" ($c['Programme'] -eq 2) "Programme=$($c['Programme'])"
Check "Live: umbenannte Datei bleibt sichtbar" ($c['Desktop'] -eq 3) "Desktop=$($c['Desktop'])"

# --- T3: manual assignment beats rules and is stored --------------------------------------------------
$cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
($cfg.paddocks | Where-Object title -eq 'Dokumente').items = @("$root\desk\Notepad.lnk")
$cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
$r = Invoke-Paddock
Check "Manuelle Zuordnung schlägt Regel" ($r.Counts['Dokumente'] -eq 4 -and $r.Counts['Programme'] -eq 1) "Dokumente=$($r.Counts['Dokumente']), Programme=$($r.Counts['Programme'])"

# --- T4: hand-editing config.json while running is applied live ----------------------------------------
$programmeId = Paddock-Id 'Programme'; $dokumenteId = Paddock-Id 'Dokumente'
$r = Invoke-Paddock -Delay 8 -During {
    $cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $rule = [pscustomobject]@{ name = "Bilder"; enabled = $true; match = "all"; action = "assignToPaddock"; targetPaddockId = $programmeId
        conditions = @([pscustomobject]@{ field = "extension"; op = "in"; value = "png" }) }
    # Same shape as the rules written by "Dateitypen automatisch aufnehmen".
    $types = [pscustomobject]@{ name = "Dateitypen"; enabled = $true; match = "any"; action = "assignToPaddock"; targetPaddockId = $dokumenteId
        conditions = @([pscustomobject]@{ field = "kind"; op = "in"; value = "Folder" }, [pscustomobject]@{ field = "extension"; op = "in"; value = ".mp4,.mkv" }) }
    $cfg.rules = @($rule, $types) + @($cfg.rules)
    $cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
    Start-Sleep -Milliseconds 1500
    Set-Content "$root\desk\Film.mp4" "x"
}
Check "Handänderung an config.json wird live übernommen" (($r.Log -match 'neu geladen').Count -ge 1 -and $r.Counts['Programme'] -eq 2) "Programme=$($r.Counts['Programme']) (Rechner + Foto.png)"
Check "Dateitypen: neue Datei landet live im gewählten Paddock" ($r.Counts['Dokumente'] -eq 6) "Dokumente=$($r.Counts['Dokumente']) (4 + Projekt + Film.mp4)"

}
if ($Part -eq "robust") {
Reset-Env; New-TestDesktop
$null = Invoke-Paddock -Delay 1 # creates the default configuration
# --- T5: broken JSON while running is rejected, app keeps working ---------------------------------------
$before = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8
$r = Invoke-Paddock -Delay 6 -During { Set-Content "$root\cfg\config.json" "{ kaputt" -Encoding utf8 }
Check "Kaputte Handänderung: Warnung, Paddock läuft weiter" ($r.ExitCode -eq 0 -and ($r.Log -match 'config.json ungültig').Count -ge 1) ""

# --- T6: broken config at startup recovers from backup ---------------------------------------------------
Set-Content "$root\cfg\config.json" "{ kaputt" -Encoding utf8
$r = Invoke-Paddock
Check "Kaputte config.json beim Start → Backup geladen" (($r.Log -match 'beschädigt').Count -ge 1 -and $r.Counts.Count -ge 4) "$($r.Counts.Count) Paddocks"
Check "Defekte Datei als .broken gesichert" ((Get-ChildItem "$root\cfg\*.broken").Count -ge 1)

# --- T6b: a config.json written by a newer Paddock stays untouched, at startup and while running ---------------
$good = [IO.File]::ReadAllText("$root\cfg\config.json")
$newer = $good -replace '"schemaVersion": \d+', '"schemaVersion": 99' -replace '"AssignToPaddock"', '"TeleportToPaddock"'
function Broken-Count { @(Get-ChildItem "$root\cfg\*.broken").Count }
$broken = Broken-Count
$r = Invoke-Paddock -Delay 6 -During { [IO.File]::WriteAllText("$root\cfg\config.json", $newer) }
Check "Neuere config.json im Betrieb: beendet sich, Datei bleibt" ($r.ExitCode -eq 1 -and [IO.File]::ReadAllText("$root\cfg\config.json") -ceq $newer) "Exitcode $($r.ExitCode)"
$r = Invoke-Paddock -Delay 2
Check "Neuere config.json beim Start: beendet sich, Datei bleibt" ($r.ExitCode -eq 1 -and [IO.File]::ReadAllText("$root\cfg\config.json") -ceq $newer) "Exitcode $($r.ExitCode)"
Check "Neuere config.json gilt nicht als beschädigt" ((Broken-Count) -eq $broken -and @($r.Log -match 'neueren Paddock-Version').Count -ge 2) "$(Broken-Count) .broken"
[IO.File]::WriteAllText("$root\cfg\config.json", $good)

# --- T7: invalid rules and a broken plugin don't break anything; the sample plugin works beside them ---------
$cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$cfg.rules = @([pscustomobject]@{ name = "Kaputt"; enabled = $true; match = "all"; action = "assignToPaddock"; targetPaddockId = "gibtsnicht"
    conditions = @([pscustomobject]@{ field = "name"; op = "regex"; value = "([unclosed" }) }) + @($cfg.rules)
$cfg.paddocks = @($cfg.paddocks) + @([pscustomobject]@{ id = "uhr"; title = "Uhr"; kind = "plugin"; pluginId = "clock"
    pluginSettings = [pscustomobject]@{ format = "%"; showDate = "vielleicht" } })   # both invalid: the widget must cope
$cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
New-BrokenPlugin
Install-SamplePlugin
$r = Invoke-Paddock
Check "Ungültige Regel (Regex, Ziel fehlt) wird ignoriert" ($r.ExitCode -eq 0 -and $r.Counts['Programme'] -ge 1) ""
Check "Defektes Plugin: Warnung, Paddock startet trotzdem" ($r.ExitCode -eq 0 -and ($r.Log -match 'Kaputt.dll nicht geladen').Count -ge 1) ""
$clock = $r.Log -match 'Plugin geladen: clock .*selbst installiert' -and $r.Log -match '\[clock\] .*not a valid time format' -and $r.Counts.ContainsKey('Uhr')
Check "Beispiel-Plugin: geladen, Widget läuft trotz ungültiger Einstellungen" ($clock -and -not ($r.Log -match '\[ERROR\].*clock')) (($r.Log -match 'clock') -join ' | ')

# --- T8: desktop folder not reachable (network share, unplugged drive): manual assignments survive ----------
$cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
($cfg.paddocks | Where-Object title -eq 'Dokumente').items = @("$root\desk\Notepad.lnk", "$root\desk\gibtsnicht.txt")
$cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
function Assigned { @((Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json).paddocks | Where-Object title -eq 'Dokumente' | ForEach-Object items) }
Rename-Item "$root\desk" "desk-offline"
$r = Invoke-Paddock -Delay 2
Check "Desktop nicht erreichbar: Zuordnungen bleiben" (@(Assigned).Count -eq 2) "$(@(Assigned).Count) von 2"
Rename-Item "$root\desk-offline" "desk"
$r = Invoke-Paddock -Delay 2
Check "Desktop wieder da: nur gelöschte Dateien werden vergessen" (@(Assigned).Count -eq 1 -and @(Assigned)[0] -like '*Notepad.lnk') "$(Assigned)"

# --- T8b: folder paddock on a drive that is connected only after the start (Paddock starts right at logon) -----
Rename-Item "$root\downloads" "downloads-offline"
$r = Invoke-Paddock -Delay 12 -During { Rename-Item "$root\downloads-offline" "downloads" }
Check "Ordner erscheint erst nach dem Start → wird nachgeladen" ($r.Counts['Downloads'] -eq 1) "Downloads=$($r.Counts['Downloads'])"

}
if ($Part -eq "plugins") {
# --- T8b: plugins are loaded only when needed, can be switched off, and don't block their files ----------------
function Edit-Config([scriptblock]$change) {
    $cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $cfg = & $change $cfg
    $cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
}
function Widget([string]$id) { [pscustomobject]@{ id = "w-$id"; title = "W-$id"; kind = "plugin"; pluginId = $id; pluginSettings = [pscustomobject]@{} } }
function New-Log { Remove-Item "$root\cfg\paddock.log*" -ErrorAction SilentlyContinue }
$own = "bambu", "calendar", "games", "homeassistant", "homelab", "json", "media", "script", "system-usage"

Reset-Env; New-TestDesktop
$r = Invoke-Paddock -Delay 1
Check "Plugins: erster Start lädt keins" (-not ($r.Log -match 'Plugin geladen|nicht geladen'))

New-Log
Edit-Config { param($c) $c.paddocks = @($c.paddocks) + @(($own + "tasks", "recent") | ForEach-Object { Widget $_ }); ($c.paddocks | Where-Object pluginId -eq "tasks").pluginSettings = [pscustomobject]@{ file = "$root\aufgaben.md" }; $c }
$r = Invoke-Paddock -Delay 4
$missing = $own | Where-Object { -not ($r.Log -match "Plugin geladen: $_ ") }
$problems = @($r.Log -match '\[(WARN|ERROR)\]|läuft nicht')
Check "Plugins: benutzte laufen von selbst, ohne Schalter" (-not $missing -and -not $problems -and $r.Counts.ContainsKey('W-homelab')) "fehlt: $($missing -join ', ') $($problems -join ' | ')"

# One switched off, one added while running.
New-Log
Edit-Config { param($c) $c.paddocks = @($c.paddocks | Where-Object pluginId -ne 'games'); $c.settings | Add-Member -NotePropertyName plugins -NotePropertyValue ([pscustomobject]@{ bambu = $false }) -Force; $c }
$r = Invoke-Paddock -Delay 6 -During { Edit-Config { param($c) $c.paddocks = @($c.paddocks) + @(Widget "games"); $c } }
$order = @($r.Log | Select-String 'Plugin geladen: games', 'neu geladen' | ForEach-Object { $_.Matches[0].Value })
Check "Plugins: ausgeschaltet heißt nicht geladen, das Paddock sagt warum" (-not ($r.Log -match 'Plugin geladen: bambu') -and $r.Log -match 'W-bambu.*läuft nicht: Bambu Lab ist ausgeschaltet')
Check "Plugins: neues Widget lädt sein Plugin im laufenden Betrieb" ($order.Count -ge 1 -and $order[0] -match 'games' -and $r.Counts.ContainsKey('W-games'))

# Installed by the user: files can be replaced and deleted while the plugin runs. Without plugin.json it loads like in older versions.
dotnet build (Join-Path $repo "samples\Paddock.SamplePlugin") -c Release -v q -nologo -o "$root\sample" --artifacts-path "$root\sample-build" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Build des Beispiel-Plugins fehlgeschlagen" }
New-Item -ItemType Directory "$root\cfg\plugins\clock" -Force | Out-Null
Copy-Item "$root\sample\*" "$root\cfg\plugins\clock" -Recurse -Exclude Paddock.Plugins.Abstractions.dll
New-Log
Edit-Config { param($c) $c.paddocks = @($c.paddocks | Where-Object kind -ne 'Plugin') + @(Widget "clock"); $c }
$script:gone = $false
$r = Invoke-Paddock -Delay 4 -WaitBefore 0 -During { Remove-Item "$root\cfg\plugins\clock" -Recurse -Force -ErrorAction SilentlyContinue; $script:gone = -not (Test-Path "$root\cfg\plugins\clock") }
Check "Plugins: selbst installiertes läuft und sperrt seine Dateien nicht" ($r.Log -match 'Plugin geladen: clock .*selbst installiert' -and $script:gone -and $r.Counts.ContainsKey('W-clock'))
New-Item -ItemType Directory "$root\cfg\plugins\Clock" -Force | Out-Null
Copy-Item "$root\sample\*" "$root\cfg\plugins\Clock" -Recurse -Exclude Paddock.Plugins.Abstractions.dll, plugin.json
New-Log
$r = Invoke-Paddock -Delay 1
Check "Plugins: DLL ohne plugin.json wie bisher" ($r.Log -match 'Plugin geladen: Paddock.SamplePlugin.dll' -and -not ($r.Log -match 'läuft nicht'))

}
if ($Part -eq "views") {
# --- T8c: folder paddock as a list ---------------------------------------------------------------------------
Reset-Env; New-TestDesktop
$null = Invoke-Paddock -Delay 1 # creates the default configuration
$cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$cfg.paddocks | Where-Object title -eq 'Downloads' | Add-Member -NotePropertyName view -NotePropertyValue 'List' -Force
$cfg.paddocks = @($cfg.paddocks) + @([pscustomobject]@{ title = "Homelab"; kind = "plugin"; pluginId = "homelab"
    defaultPlacement = [pscustomobject]@{ monitor = ""; x = 0.75; y = 0.45; width = 0.24; height = 0.3 } })
$cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
$r = Invoke-Paddock -Delay 3
Check "Listenansicht: Einträge und Icons, keine Fehler" ($r.Counts['Downloads'] -eq 1 -and -not ($r.Log[-12..-1] -match '\[ERROR\]|ohne Icon: [1-9]')) "Downloads=$($r.Counts['Downloads'])"

# Automatic height: one file, then many. Above the widget below it, the paddock must stop growing.
function Height([object]$run, [string]$title) { ($run.Log -match "render-test: $title \d+x" | Select-Object -Last 1) -replace '.*?\d+x(\d+) DIP.*', '$1' -as [int] }
$fixed = Height $r 'Downloads'
$cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$cfg.paddocks | Where-Object title -in 'Downloads', 'Desktop' | Add-Member -NotePropertyName autoHeight -NotePropertyValue $true -Force
$cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
$one = Height (Invoke-Paddock -Delay 3) 'Downloads'
$r = Invoke-Paddock -Delay 6 -During { 1..4 | ForEach-Object { Set-Content "$root\downloads\Datei$_.txt" "x" } }
$few = Height $r 'Downloads'
$r = Invoke-Paddock -Delay 6 -During { 5..90 | ForEach-Object { Set-Content "$root\downloads\Datei$_.txt" "x" } }
$many = Height $r 'Downloads'
Remove-Item "$root\downloads\Datei*.txt"
Check "Höhe automatisch: folgt dem Inhalt, auch live" ($one -lt $fixed -and $few -gt $one + 60 -and $many -gt $few) "fest $fixed, 1 Datei $one, 5 Dateien $few, 91 Dateien $many"
$placements = (Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json)
$id = @{}; $placements.paddocks | ForEach-Object { $id[$_.title] = $_.id }
$p = @($placements.layoutProfiles.PSObject.Properties)[0].Value.placements.($id['Downloads'])
Check "Höhe automatisch: endet am Paddock darunter" ($p.y + $p.height -le 0.4505) "unten bei $([math]::Round($p.y + $p.height, 3)), Homelab ab 0.45"

}
if ($Part -eq "idle") {
# --- T9: resources while idle ----------------------------------------------------------------------------
Reset-Env; New-TestDesktop
$script:res = $null
$r = Invoke-Paddock -Delay 12 -WaitBefore 6 -During {
    param($p)
    $p.Refresh(); $cpu1 = $p.TotalProcessorTime; Start-Sleep -Seconds 4; $p.Refresh()
    $script:res = [pscustomobject]@{ CpuPercent = ($p.TotalProcessorTime - $cpu1).TotalMilliseconds / 4000 / [Environment]::ProcessorCount * 100
        MB = [math]::Round($p.WorkingSet64 / 1MB) }
}
Check "Leerlauf-CPU < 1 %" ($script:res.CpuPercent -lt 1) ("{0:N2} % CPU" -f $script:res.CpuPercent)
Check "Arbeitsspeicher < 300 MB" ($script:res.MB -lt 300) "$($script:res.MB) MB"

# --- T11: English user interface, chosen by the setting -------------------------------------------------------
Reset-Env; New-TestDesktop
Set-Content "$root\cfg\config.json" '{ "schemaVersion": 2, "settings": { "language": "English" }, "paddocks": [ { "id": "t", "title": "T", "kind": "Plugin", "pluginId": "missing" } ] }' -Encoding utf8
$r = Invoke-Paddock -Delay 2 -Language ""
Check "Englisch per Einstellung" (($r.Log -match 'Start to first frame').Count -eq 1 -and ($r.Log -match 'is not installed').Count -ge 1) (@($r.Log -match 'is not')[0])
Reset-Env
$r = Invoke-Paddock -Delay 1 -Language "en"
Check "Erster Start auf Englisch: englische Titel" ($r.Counts.ContainsKey('Programs') -and $r.Counts.ContainsKey('Documents')) "$($r.Counts.Keys)"

}
if ($Part -eq "windows") {
# --- T10: a click on a paddock leaves all paddocks behind the open windows (takes the focus for a moment) ------
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class ZOrder {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    static List<IntPtr> All() { var all = new List<IntPtr>(); EnumWindows((h, l) => { all.Add(h); return true; }, IntPtr.Zero); return all; } // top to bottom
    /// Paddock windows of a process: visible and owned by another process (the desktop).
    public static IntPtr[] Paddocks(uint pid) {
        return All().FindAll(h => { uint p, o; GetWindowThreadProcessId(h, out p); var owner = GetWindow(h, 4);
            GetWindowThreadProcessId(owner, out o); return p == pid && owner != IntPtr.Zero && o != pid && IsWindowVisible(h); }).ToArray(); }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int max);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    /// Sends a broadcast (WM_DISPLAYCHANGE, TaskbarCreated) to the hidden message window of this Paddock only.
    public static bool Notify(uint pid, string message) {
        var target = All().Find(h => { uint p; GetWindowThreadProcessId(h, out p); if (p != pid) return false;
            var t = new System.Text.StringBuilder(64); GetWindowText(h, t, 64); return t.ToString() == "PaddockMessageWindow"; });
        return target != IntPtr.Zero && PostMessage(target, message == "display" ? 0x7Eu : RegisterWindowMessage(message), IntPtr.Zero, IntPtr.Zero); }
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
    public static void SetOwner(IntPtr h, IntPtr owner) { SetWindowLongPtr(h, -8, owner); }
    /// The window that owns the paddocks, i.e. the desktop.
    public static IntPtr Owner(IntPtr h) { return GetWindow(h, 4); }
    public static int CountAbove(IntPtr window, IntPtr[] others) {
        var all = All(); var at = all.IndexOf(window); return Array.FindAll(others, h => all.IndexOf(h) < at).Length; }
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    public static void Activate(IntPtr h) {
        // Windows lets only the program with the latest input change the foreground window: press an unassigned key.
        keybd_event(0xE8, 0, 0, IntPtr.Zero); keybd_event(0xE8, 0, 2, IntPtr.Zero); System.Threading.Thread.Sleep(30);
        uint pid; uint theirs = GetWindowThreadProcessId(GetForegroundWindow(), out pid), mine = GetCurrentThreadId();
        var attach = theirs != 0 && theirs != mine && AttachThreadInput(mine, theirs, true);
        try { SetForegroundWindow(h); } finally { if (attach) AttachThreadInput(mine, theirs, false); } }
}
'@
$script:z = "nicht gelaufen"
Reset-Env; New-TestDesktop
$r = Invoke-Paddock -Delay 6 -WaitBefore 1 -During {
    param($p)
    $form = New-Object System.Windows.Forms.Form -Property @{ Text = "Paddock-Test"; Width = 240; Height = 120; ShowInTaskbar = $false }
    function Wait-Windows { foreach ($i in 1..10) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 } }
    try {
        $form.Show(); [ZOrder]::Activate($form.Handle); Wait-Windows
        $pads = [ZOrder]::Paddocks($p.Id)
        $before = [ZOrder]::CountAbove($form.Handle, $pads)
        # Another program may take the focus just then, e.g. because someone is typing.
        foreach ($try in 1..5) { [ZOrder]::Activate($pads[-1]); Wait-Windows; if ([ZOrder]::GetForegroundWindow() -eq $pads[-1]) { break } }
        $script:z = "$($pads.Count) Paddocks, davor: $before, nach Klick: $([ZOrder]::CountAbove($form.Handle, $pads)), aktiv: $([ZOrder]::GetForegroundWindow() -eq $pads[-1])"
    } finally { $form.Close() }
}
Check "Klick auf ein Paddock: alle bleiben hinter offenen Fenstern" ($script:z -match '^([2-9]|\d\d) Paddocks, davor: 0, nach Klick: 0, aktiv: True$') $script:z

# --- T10b: whatever happens to the windows, the paddocks stay behind them (and visible on Win+D) ---------------
# Real windows, real desktop; the display change and the Explorer restart are only announced to this Paddock.
# Hiding and showing by command runs the same code as gaming mode and profiles (ApplyVisibility).
Reset-Env; New-TestDesktop
$null = Invoke-Paddock -Delay 1 # creates the default configuration
$cfg = Get-Content "$root\cfg\config.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$cfg.settings | Add-Member logWindowOrder $true -Force
$cfg | ConvertTo-Json -Depth 20 | Set-Content "$root\cfg\config.json" -Encoding utf8
$env:PADDOCK_CONTROL_PIPE = "paddock-it-windows-$PID"
$script:steps = [ordered]@{}
$r = Invoke-Paddock -Delay 28 -WaitBefore 1 -During {
    param($p)
    $forms = 1..2 | ForEach-Object { New-Object System.Windows.Forms.Form -Property @{ Text = "Paddock-Test $_"; Width = 500; Height = 400 } }
    $shell = New-Object -ComObject Shell.Application
    function Wait-Windows([int]$ms = 400) { for ($t = 0; $t -lt $ms; $t += 30) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 } }
    function Send-Command([string]$cmd) {
        $pipe = New-Object System.IO.Pipes.NamedPipeClientStream ".", $env:PADDOCK_CONTROL_PIPE, 'InOut'
        try {
            $pipe.Connect(3000)
            $bytes = [Text.Encoding]::UTF8.GetBytes("{`"cmd`":`"$cmd`"}`n"); $pipe.Write($bytes, 0, $bytes.Length); $pipe.Flush()
            $null = $pipe.ReadByte()
        } finally { $pipe.Dispose() }
    }
    # Paddocks in front of the test windows; the paddocks are looked up anew, a restart of Explorer creates new ones.
    function Record([string]$name) {
        $pads = [ZOrder]::Paddocks($p.Id)
        $above = ($forms | Where-Object { $_.WindowState -ne 'Minimized' } | ForEach-Object { [ZOrder]::CountAbove($_.Handle, $pads) } | Measure-Object -Maximum).Maximum
        $script:steps[$name] = [pscustomobject]@{ Paddocks = $pads.Count; Above = [int]$above }
        # Win+D: the paddocks must be visible, i.e. every window is minimized or behind them.
        $covering = @($forms | Where-Object { $_.WindowState -ne 'Minimized' -and [ZOrder]::CountAbove($_.Handle, $pads) -lt $pads.Count }).Count
        $script:steps[$name] | Add-Member Covering $covering
        $script:steps[$name] | Add-Member AboveDesktop ([ZOrder]::CountAbove($desktop, $pads))
    }
    try {
        foreach ($f in $forms) { $f.Show(); [ZOrder]::Activate($f.Handle); Wait-Windows }
        $desktop = [ZOrder]::Owner([ZOrder]::Paddocks($p.Id)[0])
        Record "Start"
        foreach ($i in 1..6) { [ZOrder]::Activate($forms[$i % 2].Handle); Wait-Windows 150 }
        Record "Fensterwechsel"
        foreach ($i in 1..2) { $forms[1].WindowState = 'Minimized'; Wait-Windows; $forms[1].WindowState = 'Normal'; Wait-Windows }
        Record "Minimieren und Wiederherstellen"
        foreach ($f in $forms) { $f.WindowState = 'Minimized' }; Wait-Windows
        foreach ($f in $forms) { $f.WindowState = 'Normal' }; Wait-Windows
        Record "Alle minimieren und wiederherstellen"
        [ZOrder]::Activate($desktop); Wait-Windows
        Record "Klick auf den Desktop"
        [ZOrder]::Activate($forms[0].Handle); Wait-Windows
        Record "Fenster nach Klick auf den Desktop"
        # Same owner as the paddocks, like Explorer's own dialogs for the desktop or those opened from a paddock's menu.
        foreach ($owner in @("Desktops", $desktop), @("Paddocks", [ZOrder]::Paddocks($p.Id)[0])) {
            $dialog = New-Object System.Windows.Forms.Form -Property @{ Text = "Paddock-Test"; Width = 240; Height = 120; ShowInTaskbar = $false }
            try {
                [ZOrder]::SetOwner($dialog.Handle, $owner[1])
                $dialog.Show(); [ZOrder]::Activate($dialog.Handle); Wait-Windows
                [ZOrder]::Activate($forms[0].Handle); Wait-Windows 200; [ZOrder]::Activate($dialog.Handle); Wait-Windows
                Record "Dialog des $($owner[0]) im Vordergrund"
            } finally { $dialog.Close() }
        }
        [ZOrder]::Activate($forms[0].Handle); Wait-Windows
        [ZOrder]::Activate($desktop); Wait-Windows; $forms[0].WindowState = 'Minimized'; Wait-Windows; $forms[0].WindowState = 'Normal'; Wait-Windows
        Record "Desktop aktiv, dann Wiederherstellen"
        Send-Command "hide"; Wait-Windows; Send-Command "show"; Wait-Windows
        Record "Aus- und Einblenden (Gaming-Modus, Profil)"
        [ZOrder]::Activate($desktop); Wait-Windows; Send-Command "hide"; Wait-Windows; Send-Command "show"; Wait-Windows
        Record "Aus- und Einblenden bei aktivem Desktop"
        [ZOrder]::Activate($forms[1].Handle); Wait-Windows
        $null = [ZOrder]::Notify($p.Id, "display"); Wait-Windows 1200
        Record "Display-Änderung"
        $null = [ZOrder]::Notify($p.Id, "TaskbarCreated"); Wait-Windows 1800
        Record "Explorer-Neustart"
        $shell.ToggleDesktop(); Wait-Windows 1200
        try { Record "Win+D" } finally { $shell.ToggleDesktop(); Wait-Windows 1200 }
        Record "Nach Win+D"
        $null = [ZOrder]::Notify($p.Id, "display"); [ZOrder]::Activate($forms[0].Handle); Wait-Windows 1200
        Record "Display-Änderung nach Win+D"
    } finally { foreach ($f in $forms) { $f.Close() } }
}
Remove-Item Env:PADDOCK_CONTROL_PIPE
$count = $script:steps["Start"].Paddocks
foreach ($step in $script:steps.GetEnumerator()) {
    $s = $step.Value
    $placed = if ($step.Key -eq "Win+D") { $s.Covering -eq 0 } else { $s.Above -eq 0 }
    Check "Reihenfolge: $($step.Key)" ($count -ge 2 -and $s.Paddocks -eq $count -and $s.AboveDesktop -eq $count -and $placed) "$($s.Above) von $($s.Paddocks) Paddocks vor den Fenstern, $($s.AboveDesktop) vor dem Desktop"
}
Check "Reihenfolge: alle Schritte gelaufen" ($script:steps.Count -eq 16) "$($script:steps.Count) von 16"
Check "Protokoll der Reihenfolge ohne Fenstertitel" (($r.Log -match 'Fensterreihenfolge: state:').Count -ge 5 -and -not ($r.Log -match 'Paddock-Test')) "$(@($r.Log -match 'Fensterreihenfolge').Count) Zeilen"

}

$results | Format-Table -AutoSize | Out-String -Width 200
$failed = @($results | Where-Object Ergebnis -ne 'OK').Count
Write-Host "$($results.Count - $failed)/$($results.Count) bestanden"
exit $failed
