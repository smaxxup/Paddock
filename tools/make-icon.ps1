# Draws the Paddock icon (two stacked paddocks, the front one with a title bar) and writes
# src/Paddock.App/Assets/Paddock.ico. Every size is drawn on its own pixel grid instead of scaled down,
# so 16 px stays crisp. Run again after changing the design: powershell -File tools\make-icon.ps1
param([string]$Out = (Join-Path $PSScriptRoot '..\src\Paddock.App\Assets\Paddock.ico'),
      [string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$back = [Drawing.Color]::FromArgb(255, 20, 140, 130)
$front = [Drawing.Color]::FromArgb(255, 45, 212, 191)
$bar = [Drawing.Color]::FromArgb(255, 12, 78, 72)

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

function Draw([int]$size) {
    $bmp = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $u = $size / 64.0                      # design grid: 64 x 64 units
    $r = [Math]::Max(1.5, 9 * $u)
    $gap = [Math]::Max(1.0, 3.5 * $u)       # transparent ring between the boxes, visible on any background

    $g.FillPath((New-Object Drawing.SolidBrush $back), (RoundRect (2 * $u) (3 * $u) (40 * $u) (36 * $u) $r))
    # Cut the outline of the front box out of the back box.
    $g.CompositingMode = 'SourceCopy'
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::Transparent)),
        (RoundRect (19 * $u - $gap) (21 * $u - $gap) (43 * $u + 2 * $gap) (40 * $u + 2 * $gap) ($r + $gap)))
    $g.CompositingMode = 'SourceOver'
    $frontPath = RoundRect (19 * $u) (21 * $u) (43 * $u) (40 * $u) $r
    $g.FillPath((New-Object Drawing.SolidBrush $front), $frontPath)
    # Title bar: the top of the front box, clipped to its rounded corners.
    $g.SetClip($frontPath)
    $g.FillRectangle((New-Object Drawing.SolidBrush $bar), [float](19 * $u), [float](21 * $u), [float](43 * $u), [float]([Math]::Max(3, 11 * $u)))
    $g.ResetClip()
    $g.Dispose()
    return $bmp
}

# 32-bit DIB entry (what older loaders, the resource compiler and NotifyIcon handle best); PNG only for 256 px.
function DibBytes([Drawing.Bitmap]$bmp) {
    $s = $bmp.Width
    $ms = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $ms
    $w.Write([int]40); $w.Write([int]$s); $w.Write([int]($s * 2)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    for ($y = $s - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $s; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
    $w.Write((New-Object byte[] ($maskRow * $s)))   # AND mask unused with alpha; all zero
    $w.Flush()
    return $ms.ToArray()
}

$images = foreach ($s in $sizes) {
    $bmp = Draw $s
    if ($s -ge 256) {
        $ms = New-Object IO.MemoryStream
        $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
        , $ms.ToArray()
    } else {
        , (DibBytes $bmp)
    }
    $bmp.Dispose()
}

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [IO.File]::Create($Out)
$w = New-Object IO.BinaryWriter $fs
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$images[$i].Length); $w.Write([int]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write([byte[]]$img) }   # without the cast PowerShell picks Write(bool)
$w.Flush(); $fs.Dispose()
"Icon geschrieben: $(Resolve-Path $Out)"

if ($Preview) {
    # Sheet with every size on a dark and a light background, for checking the design.
    $sheet = New-Object Drawing.Bitmap 760, 360
    $g = [Drawing.Graphics]::FromImage($sheet)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 32, 32, 32))), 0, 0, 760, 180)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 243, 243, 243))), 0, 180, 760, 180)
    foreach ($row in 0, 1) {
        $x = 12
        foreach ($s in $sizes) {
            $bmp = Draw $s
            if ($s -ge 256) { $g.DrawImage($bmp, $x, [int](180 * $row + 10), 160, 160) }
            else { $g.DrawImageUnscaled($bmp, $x, [int](180 * $row + 90 - $s / 2)) }
            $x += [Math]::Min($s, 160) + 18
            $bmp.Dispose()
        }
    }
    $g.Dispose()
    $sheet.Save($Preview, [Drawing.Imaging.ImageFormat]::Png)
    "Vorschau: $Preview"
}
