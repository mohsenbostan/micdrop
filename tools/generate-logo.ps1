# Generates the MicDrop pixel-art logo:
#   assets/micdrop.ico  (multi-res, PNG-compressed frames: 16..256)
#   assets/logo.png     (256x256, for README)
# Pure GDI+ (System.Drawing) — no external tools. Run with Windows PowerShell.

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root "assets"
New-Item -ItemType Directory -Force $assets | Out-Null

# 16x16 pixel-art microphone mascot (silver grille + googly eyes + red body).
$rows = @(
  "....oooooooo....",
  "..ooSSSSSSSSoo..",
  ".oSSSSSSSSSSSSo.",
  ".oSSWWSSSSWWSSo.",
  ".oSSWpSSSSWpSSo.",
  ".oSSSSSSSSSSSSo.",
  ".oSssSssSssSsSo.",
  ".oSSSSSSSSSSSSo.",
  "..ooSSSSSSSSoo..",
  "....obbbbbbo....",
  "....obbddbbo....",
  "....obbbbbbo....",
  "....obbbbbbo....",
  "...oobbbbbboo...",
  "..obbbbbbbbbbo..",
  "..oooooooooooo.."
)

function PixelColor([char]$c) {
  switch -CaseSensitive ([string]$c) {
    'o' { [System.Drawing.Color]::FromArgb(255, 0x14, 0x16, 0x1C) }
    'S' { [System.Drawing.Color]::FromArgb(255, 0xCD, 0xD6, 0xE3) }
    's' { [System.Drawing.Color]::FromArgb(255, 0x9A, 0xA6, 0xBA) }
    'W' { [System.Drawing.Color]::FromArgb(255, 0xFF, 0xFF, 0xFF) }
    'p' { [System.Drawing.Color]::FromArgb(255, 0x14, 0x16, 0x1C) }
    'b' { [System.Drawing.Color]::FromArgb(255, 0xFF, 0x5A, 0x5F) }
    'd' { [System.Drawing.Color]::FromArgb(255, 0xC2, 0x3B, 0x3F) }
    default { [System.Drawing.Color]::FromArgb(0, 0, 0, 0) }
  }
}

# base 16x16 bitmap
$base = New-Object System.Drawing.Bitmap 16, 16, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
for ($y = 0; $y -lt 16; $y++) {
  $line = $rows[$y]
  for ($x = 0; $x -lt 16; $x++) {
    $base.SetPixel($x, $y, (PixelColor $line[$x]))
  }
}

function Scale([System.Drawing.Bitmap]$src, [int]$size) {
  $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
  $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
  $g.DrawImage($src, 0, 0, $size, $size)
  $g.Dispose()
  return $bmp
}

# README png
$png256 = Scale $base 256
$png256.Save((Join-Path $assets "logo.png"), [System.Drawing.Imaging.ImageFormat]::Png)

# build multi-res ICO with PNG-compressed frames
$sizes = 16, 24, 32, 48, 64, 128, 256
$frames = @()
foreach ($s in $sizes) {
  $bmp = Scale $base $s
  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $frames += , @{ size = $s; bytes = $ms.ToArray() }
  $ms.Dispose(); $bmp.Dispose()
}

$icoPath = Join-Path $assets "micdrop.ico"
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0)                 # reserved
$bw.Write([UInt16]1)                 # type = icon
$bw.Write([UInt16]$frames.Count)     # count
$offset = 6 + (16 * $frames.Count)
foreach ($f in $frames) {
  $dim = if ($f.size -ge 256) { 0 } else { $f.size }
  $bw.Write([byte]$dim)              # width
  $bw.Write([byte]$dim)              # height
  $bw.Write([byte]0)                 # palette
  $bw.Write([byte]0)                 # reserved
  $bw.Write([UInt16]1)               # planes
  $bw.Write([UInt16]32)              # bpp
  $bw.Write([UInt32]$f.bytes.Length) # bytes in res
  $bw.Write([UInt32]$offset)         # offset
  $offset += $f.bytes.Length
}
foreach ($f in $frames) { $bw.Write($f.bytes) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()

Write-Host "wrote $icoPath and assets/logo.png"
