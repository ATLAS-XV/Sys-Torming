# Draws app.ico: a storm cloud and its bolt. ASCII only. Run again only when the drawing changes.
param([string]$To = (Join-Path $PSScriptRoot 'app.ico'), [string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

function Get-Frame([int]$n) {
    # small sizes get a bolder drawing, so that it stays clear
    $small = $n -le 24
    $plate = 'M 8,8 L 198,8 248,58 248,248 58,248 8,198 Z'
    $bar = if ($small) { 'M 30,98 L 30,70 56,48 88,48 106,28 156,28 176,48 206,56 224,76 224,98 Z' } else { 'M 40,102 L 40,78 62,58 92,58 110,36 152,36 172,56 200,64 216,82 216,102 Z' }
    $bolt = if ($small) { 'M 122,112 L 74,176 116,176 100,238 186,156 138,156 164,112 Z' } else { 'M 126,114 L 82,172 118,172 102,232 178,154 138,154 162,114 Z' }
    $v = New-Object Windows.Media.DrawingVisual
    $d = $v.RenderOpen()
    $d.PushTransform((New-Object Windows.Media.ScaleTransform ($n / 256), ($n / 256)))
    $ink = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString('#161000'))
    $volt = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString('#FFC400'))
    $d.DrawGeometry($volt, $null, [Windows.Media.Geometry]::Parse($plate))
    $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse($bar))
    $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse($bolt))
    $d.Close()
    $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $n, $n, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $b.Render($v)
    , $b
}

function Get-Png($b) {
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
    $m = New-Object IO.MemoryStream
    $e.Save($m)
    , $m.ToArray()
}

# 32-bit picture, upside down, followed by an empty mask: what every part of Windows can read
function Get-Bmp($b) {
    $n = $b.PixelWidth
    $c = New-Object Windows.Media.Imaging.FormatConvertedBitmap $b, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $px = New-Object byte[] ($n * $n * 4)
    $c.CopyPixels($px, $n * 4, 0)
    $m = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $m
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2)); $w.Write([int16]1); $w.Write([int16]32)
    1..6 | ForEach-Object { $w.Write([int]0) }
    for ($y = $n - 1; $y -ge 0; $y--) { $w.Write($px, $y * $n * 4, $n * 4) }
    $w.Write((New-Object byte[] ([int]([math]::Ceiling($n / 32) * 4) * $n)))
    , $m.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$parts = @{}
foreach ($n in $sizes) { $f = Get-Frame $n; $parts[$n] = if ($n -eq 256) { Get-Png $f } else { Get-Bmp $f } }
$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
foreach ($n in $sizes) {
    $w.Write([byte]($n % 256)); $w.Write([byte]($n % 256)); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]$parts[$n].Length); $w.Write([int]$at)
    $at += $parts[$n].Length
}
foreach ($n in $sizes) { $w.Write([byte[]]$parts[$n]) }
[IO.File]::WriteAllBytes($To, $out.ToArray())
if ($Preview) { [IO.File]::WriteAllBytes($Preview, (Get-Png (Get-Frame 256))); [IO.File]::WriteAllBytes("$Preview.16.png", (Get-Png (Get-Frame 16))) }
"drew $To"
