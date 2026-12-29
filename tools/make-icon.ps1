# Малює іконку браузера: сонце над обрієм. Результат — src/Obriy/Assets/obriy.ico та docs/icon.png.
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
function New-Frame([int]$s) {
    $bmp = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $pad = [Math]::Max(0.5, $s * 0.03)
    $rect = New-Object Drawing.RectangleF $pad, $pad, ($s - 2 * $pad), ($s - 2 * $pad)
    $disc = New-Object Drawing.Drawing2D.GraphicsPath
    $disc.AddEllipse($rect)
    $sky = New-Object Drawing.Drawing2D.LinearGradientBrush $rect, ([Drawing.Color]::FromArgb(44, 63, 99)), ([Drawing.Color]::FromArgb(238, 154, 85)), 90
    $g.FillPath($sky, $disc)
    $sun = $s * 0.42
    $sunBrush = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 224, 163))
    $g.FillEllipse($sunBrush, ($s - $sun) / 2, $s * 0.60 - $sun / 2, $sun, $sun)
    # «Земля» — нижня частина диска
    $land = New-Object Drawing.Region $disc
    $land.Intersect((New-Object Drawing.RectangleF 0, ($s * 0.62), $s, $s))
    $landBrush = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(20, 33, 43))
    $g.FillRegion($landBrush, $land)
    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    , $ms.ToArray()
}
$sizes = 256, 64, 48, 32, 24, 16
$frames = foreach ($s in $sizes) { , (New-Frame $s) }
$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = [byte]($sizes[$i] % 256)
    $w.Write($d); $w.Write($d); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$frames[$i].Length); $w.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f) }
[IO.File]::WriteAllBytes("$root\src\Obriy\Assets\obriy.ico", $out.ToArray())
New-Item -ItemType Directory -Force "$root\docs" | Out-Null
[IO.File]::WriteAllBytes("$root\docs\icon.png", [byte[]]$frames[0])
