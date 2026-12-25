<#
  Builds the Stream Deck plugin package (double-click installs it in the Stream Deck app).

  Usage:  powershell -ExecutionPolicy Bypass -File tools\pack-streamdeck.ps1 [-OutDir <folder>]
  Output: dist\Paddock-StreamDeck-<version>.streamDeckPlugin
  Needs Node.js/npm for the one dependency (ws, version pinned in streamdeck\package-lock.json).
#>
param([string]$OutDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist'))
$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot -Parent) 'streamdeck'
$plugin = Join-Path $root 'io.github.smaxxup.paddock.sdPlugin'
$version = (Get-Content (Join-Path $plugin 'manifest.json') -Raw | ConvertFrom-Json).Version -replace '\.0$', ''

Push-Location $root
try {
    # Exactly the locked versions, no install scripts.
    npm ci --omit=dev --ignore-scripts --no-audit --no-fund | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'npm ci fehlgeschlagen' }
    npm test | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Plugin-Tests fehlgeschlagen' }
}
finally { Pop-Location }

# The Stream Deck app runs bin/plugin.js with its own Node.js; require("ws") resolves to bin/node_modules.
$modules = Join-Path $plugin 'bin\node_modules'
Remove-Item $modules -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $modules | Out-Null
Copy-Item (Join-Path $root 'node_modules\ws') (Join-Path $modules 'ws') -Recurse

# A .streamDeckPlugin file is a zip with the .sdPlugin folder at its root.
New-Item -ItemType Directory $OutDir -Force | Out-Null
$target = Join-Path $OutDir "Paddock-StreamDeck-$version.streamDeckPlugin"
Remove-Item $target -Force -ErrorAction SilentlyContinue
Get-ChildItem $plugin -Recurse -Include '*.log' | Remove-Item -Force
# Own zip writer: Compress-Archive of Windows PowerShell 5.1 stores "\" in entry names, which the zip format forbids.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($target, [IO.Compression.ZipArchiveMode]::Create)
try {
    $base = Split-Path $plugin -Parent
    foreach ($file in Get-ChildItem $plugin -Recurse -File) {
        $entry = $file.FullName.Substring($base.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
    }
}
finally { $archive.Dispose() }
Write-Host "Stream-Deck-Plugin: $target ($([math]::Round((Get-Item $target).Length / 1KB)) KB)"
