<#
  Builds the widget plugins below plugins\ into one folder per plugin, ready to be used by Paddock.

  Usage:  powershell -ExecutionPolicy Bypass -File tools\build-plugins.ps1 -OutDir <folder of Paddock.exe>\plugins [-ZipDir <folder>]
  -ZipDir additionally writes one installable package per plugin (Settings -> Plugins -> install a plugin).
#>
param([Parameter(Mandatory)][string]$OutDir, [string]$ZipDir, [string]$ArtifactsPath)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)

$options = @('-c', 'Release', '-v', 'q', '-nologo', "-p:PluginsDir=$OutDir", '-p:DebugType=none')
if ($ArtifactsPath) { $options += '--artifacts-path', $ArtifactsPath } # never shares obj\ with a build in the source tree
dotnet build (Join-Path $repo 'plugins\Plugins.slnx') @options
if ($LASTEXITCODE -ne 0) { throw 'Build der Plugins fehlgeschlagen' }

if ($ZipDir) {
    New-Item -ItemType Directory $ZipDir -Force | Out-Null
    foreach ($folder in Get-ChildItem $OutDir -Directory) {
        $manifest = Get-Content (Join-Path $folder.FullName 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        Compress-Archive -Path (Join-Path $folder.FullName '*') -DestinationPath (Join-Path $ZipDir "Paddock-Plugin-$($manifest.id)-$($manifest.version).zip") -Force
    }
}
