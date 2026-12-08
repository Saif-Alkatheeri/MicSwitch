# Draws the MicSwitch app icon and saves it as src/MicSwitch/Assets/MicSwitch.ico
# You only need this if you want to change the icon. Run:  powershell -File tools\make-icon.ps1
Add-Type -AssemblyName PresentationCore, WindowsBase

$out = Join-Path $PSScriptRoot "..\src\MicSwitch\Assets\MicSwitch.ico"
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()

foreach ($s in $sizes) {
    $v = New-Object System.Windows.Media.DrawingVisual
    $dc = $v.RenderOpen()
    $bg = New-Object System.Windows.Media.LinearGradientBrush(
        [System.Windows.Media.Color]::FromRgb(0x2B, 0x5C, 0xE6),
        [System.Windows.Media.Color]::FromRgb(0x4F, 0x8C, 0xFF), 90)
    $r = [System.Windows.Rect]::new(0, 0, $s, $s)
    $dc.DrawRoundedRectangle($bg, $null, $r, $s * 0.22, $s * 0.22)
    $dc.PushTransform([System.Windows.Media.TranslateTransform]::new($s * 0.18, $s * 0.16))
    $dc.PushTransform([System.Windows.Media.ScaleTransform]::new($s * 0.64 / 24, $s * 0.64 / 24))
    $white = [System.Windows.Media.Brushes]::White
    $pen = New-Object System.Windows.Media.Pen($white, 2.4)
    $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Round'
    $dc.DrawGeometry($white, $null, [System.Windows.Media.Geometry]::Parse("M12,3 a3,3 0 0 1 3,3 v5 a3,3 0 0 1 -6,0 v-5 a3,3 0 0 1 3,-3 z"))
    $dc.DrawGeometry($null, $pen, [System.Windows.Media.Geometry]::Parse("M6,11 a6,6 0 0 0 12,0 M12,17 v4 M9,21 h6"))
    $dc.Pop(); $dc.Pop()
    $dc.Close()

    $bmp = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($s, $s, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($v)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    $pngs += , $ms.ToArray()
}

# Write the .ico file (each size is stored as a PNG, supported since Windows Vista)
$fs = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()
Write-Host "Saved $out"
