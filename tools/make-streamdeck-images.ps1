# Images of the Stream Deck plugin: plugin and category icon as PNG (drawn like the app icon, see make-icon.ps1),
# action icons and default key images as SVG. Run again after changing the design.
param([string]$Out = (Join-Path $PSScriptRoot '..\streamdeck\io.github.smaxxup.paddock.sdPlugin\imgs'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null

function RoundRect([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = [float](2 * $r)
    $p.AddArc([float]$x, [float]$y, $d, $d, 180, 90)
    $p.AddArc([float]($x + $w - $d), [float]$y, $d, $d, 270, 90)
    $p.AddArc([float]($x + $w - $d), [float]($y + $h - $d), $d, $d, 0, 90)
    $p.AddArc([float]$x, [float]($y + $h - $d), $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

# The logo on a 64-unit grid; $mono draws it white for the category icon.
function Logo([int]$size, [bool]$mono, [string]$file) {
    $bmp = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $u = $size / 64.0; $r = [Math]::Max(1.5, 9 * $u); $gap = [Math]::Max(1.0, 3.5 * $u)
    $back = if ($mono) { [Drawing.Color]::FromArgb(150, 255, 255, 255) } else { [Drawing.Color]::FromArgb(255, 20, 140, 130) }
    $front = if ($mono) { [Drawing.Color]::White } else { [Drawing.Color]::FromArgb(255, 45, 212, 191) }
    $bar = if ($mono) { [Drawing.Color]::FromArgb(255, 200, 200, 200) } else { [Drawing.Color]::FromArgb(255, 12, 78, 72) }
    $g.FillPath((New-Object Drawing.SolidBrush $back), (RoundRect (2 * $u) (3 * $u) (40 * $u) (36 * $u) $r))
    $g.CompositingMode = 'SourceCopy'
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::Transparent)), (RoundRect (19 * $u - $gap) (21 * $u - $gap) (43 * $u + 2 * $gap) (40 * $u + 2 * $gap) ($r + $gap)))
    $g.CompositingMode = 'SourceOver'
    $frontPath = RoundRect (19 * $u) (21 * $u) (43 * $u) (40 * $u) $r
    $g.FillPath((New-Object Drawing.SolidBrush $front), $frontPath)
    if (-not $mono) {
        $g.SetClip($frontPath)
        $g.FillRectangle((New-Object Drawing.SolidBrush $bar), [float](19 * $u), [float](21 * $u), [float](43 * $u), [float]([Math]::Max(3, 11 * $u)))
        $g.ResetClip()
    }
    $g.Dispose()
    $bmp.Save((Join-Path $Out $file), [Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

Logo 256 $false 'plugin.png'
Logo 512 $false 'plugin@2x.png'
Logo 28 $true 'category.png'
Logo 56 $true 'category@2x.png'

# Action list icons: white line art on transparent, 20 × 20 grid (Stream Deck tints them itself).
$actions = @{
    'action-toggle'  = '<rect x="2" y="3" width="10" height="9" rx="2.5" fill="none" stroke="white" stroke-width="1.6"/><rect x="7" y="8" width="11" height="9" rx="2.5" fill="white"/><line x1="2" y1="18" x2="18" y2="2" stroke="white" stroke-width="1.6" stroke-linecap="round"/>'
    'action-search'  = '<circle cx="8.5" cy="8.5" r="5.5" fill="none" stroke="white" stroke-width="2"/><line x1="12.6" y1="12.6" x2="17.5" y2="17.5" stroke="white" stroke-width="2.4" stroke-linecap="round"/>'
    'action-profile' = '<circle cx="10" cy="6.5" r="3.5" fill="white"/><path d="M3 18 Q3 11.5 10 11.5 Q17 11.5 17 18 Z" fill="white"/>'
    'action-collapse' = '<rect x="2.5" y="3.5" width="15" height="13" rx="2.5" fill="none" stroke="white" stroke-width="1.6"/><rect x="2.5" y="3.5" width="15" height="4" rx="2" fill="white"/>'
    'action-value'   = '<polyline points="2,15 7,9 11,12 18,4" fill="none" stroke="white" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/><line x1="2" y1="18" x2="18" y2="18" stroke="white" stroke-width="1.4"/>'
}
foreach ($name in $actions.Keys) {
    Set-Content -Path (Join-Path $Out "$name.svg") -Encoding ascii -Value "<svg xmlns=`"http://www.w3.org/2000/svg`" width=`"20`" height=`"20`" viewBox=`"0 0 20 20`">$($actions[$name])</svg>"
}

# Default key images (shown until the plugin draws the live state), 144 × 144 grid, transparent background.
$logoSvg = '<g transform="translate(36 22) scale(1.1)"><rect x="2" y="3" width="40" height="36" rx="9" fill="rgb(20,140,130)"/><rect x="15.5" y="17.5" width="50" height="47" rx="12.5" fill="rgb(0,0,0)"/><rect x="19" y="21" width="43" height="40" rx="9" fill="rgb(45,212,191)"/><path d="M19 32 V30 Q19 21 28 21 H53 Q62 21 62 30 V32 Z" fill="rgb(12,78,72)"/></g>'
$keys = @{
    'key-toggle'  = $logoSvg
    'key-search'  = '<circle cx="64" cy="62" r="30" fill="none" stroke="rgb(45,212,191)" stroke-width="10"/><line x1="86" y1="84" x2="110" y2="108" stroke="rgb(45,212,191)" stroke-width="12" stroke-linecap="round"/>'
    'key-profile' = '<circle cx="72" cy="52" r="20" fill="rgb(45,212,191)"/><path d="M34 112 Q34 80 72 80 Q110 80 110 112 Z" fill="rgb(45,212,191)"/>'
    'key-collapse' = '<rect x="30" y="34" width="84" height="70" rx="10" fill="rgb(45,212,191)"/><path d="M30 44 Q30 34 40 34 H104 Q114 34 114 44 V48 H30 Z" fill="rgb(12,78,72)"/>'
    'key-value'   = '<polyline points="22,104 54,66 80,86 122,38" fill="none" stroke="rgb(45,212,191)" stroke-width="10" stroke-linejoin="round" stroke-linecap="round"/>'
}
foreach ($name in $keys.Keys) {
    Set-Content -Path (Join-Path $Out "$name.svg") -Encoding ascii -Value "<svg xmlns=`"http://www.w3.org/2000/svg`" width=`"144`" height=`"144`" viewBox=`"0 0 144 144`">$($keys[$name])</svg>"
}
"Bilder geschrieben: $(Resolve-Path $Out)"
