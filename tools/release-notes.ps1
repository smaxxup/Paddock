<#
  Writes the section of one version in CHANGELOG.md to a file, as text for the GitHub release.

  Usage:  powershell -ExecutionPolicy Bypass -File tools\release-notes.ps1 -Version 0.7.0 -OutFile notes.md
#>
param([Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$OutFile)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$OutFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)

$notes = [Collections.Generic.List[string]]::new()
$found = $false
foreach ($line in Get-Content (Join-Path $repo 'CHANGELOG.md') -Encoding UTF8) {
    if ($found -and $line -match '^(## |\[[^\]]+\]: )') { break } # next version, or the links at the end of the file
    if ($line -match "^## \[$([regex]::Escape($Version))\]") { $found = $true; continue }
    if (-not $found) { continue }
    # GitHub shows every line break of a release text, so the wrapped lines of a paragraph or list item are joined.
    $last = $notes.Count - 1
    if ($last -ge 0 -and $line.Trim() -and $notes[$last] -and $notes[$last] -notmatch '^#' -and $line -notmatch '^\s*([-*#]|\d+\.) ?') {
        $notes[$last] += ' ' + $line.Trim()
    } else {
        $notes.Add($line)
    }
}
$text = ($notes -join "`n").Trim()
if (-not $text) { throw "CHANGELOG.md has no section [$Version]." }
[IO.File]::WriteAllText($OutFile, "$text`n") # UTF-8 without BOM
Write-Host "Release notes for $Version written to $OutFile"
