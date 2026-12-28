$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectangle([float]$X, [float]$Y, [float]$Width, [float]$Height, [float]$Radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = 2 * $Radius
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc(($X + $Width - $diameter), $Y, $diameter, $diameter, 270, 90)
    $path.AddArc(($X + $Width - $diameter), ($Y + $Height - $diameter), $diameter, $diameter, 0, 90)
    $path.AddArc($X, ($Y + $Height - $diameter), $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

$root = Split-Path $PSScriptRoot -Parent
$target = Join-Path $root 'desktop/UsbRelay/Assets/usb-relay.ico'
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = [System.Collections.Generic.List[byte[]]]::new()
$tile = New-RoundedRectangle 0 0 48 48 11
$pc = New-RoundedRectangle 8 12 18 13 2.5
$phone = New-RoundedRectangle 31 11 10 17 3
$cable = New-Object System.Drawing.Drawing2D.GraphicsPath
$cable.AddLine(17, 26, 17, 30)
$cable.AddBezier(17, 30, 17, 34, 19, 36, 23, 36)
$cable.AddLine(23, 36, 30, 36)
$cable.AddBezier(30, 36, 34, 36, 36, 34, 36, 30)
$cable.AddLine(36, 30, 36, 28)
$blue = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(11, 92, 173))
$white = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), 3
$white.StartCap = $white.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
try {
    foreach ($size in $sizes) {
        $bitmap = New-Object System.Drawing.Bitmap $size, $size
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $memory = New-Object System.IO.MemoryStream
        try {
            $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $graphics.Clear([System.Drawing.Color]::Transparent)
            $graphics.ScaleTransform(($size / 48.0), ($size / 48.0))
            $graphics.FillPath($blue, $tile)
            $graphics.DrawPath($white, $pc)
            $graphics.FillPath([System.Drawing.Brushes]::White, $phone)
            $graphics.DrawPath($white, $cable)
            $bitmap.Save($memory, [System.Drawing.Imaging.ImageFormat]::Png)
            $images.Add($memory.ToArray())
        } finally {
            $memory.Dispose()
            $graphics.Dispose()
            $bitmap.Dispose()
        }
    }
    $file = [System.IO.File]::Create($target)
    $writer = [System.IO.BinaryWriter]::new($file)
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $dimension = [byte]($sizes[$i] % 256)
            $writer.Write($dimension)
            $writer.Write($dimension)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([uint32]$images[$i].Length)
            $writer.Write([uint32]$offset)
            $offset += $images[$i].Length
        }
        foreach ($image in $images) {
            $writer.Write($image)
        }
    } finally { $writer.Dispose() }
} finally {
    $white.Dispose()
    $blue.Dispose()
    $cable.Dispose()
    $phone.Dispose()
    $pc.Dispose()
    $tile.Dispose()
}
