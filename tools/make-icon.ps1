# Generates app.ico (multi-resolution, PNG-compressed frames) for AccountVault.
# Uses Windows PowerShell 5.1 and System.Drawing only.
param(
    [string]$Output = (Join-Path (Split-Path -Parent $PSScriptRoot) 'app.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedPath {
    param([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [single](2 * $R)
    $p.AddArc($X, $Y, $d, $d, 180, 90)
    $p.AddArc(($X + $W - $d), $Y, $d, $d, 270, 90)
    $p.AddArc(($X + $W - $d), ($Y + $H - $d), $d, $d, 0, 90)
    $p.AddArc($X, ($Y + $H - $d), $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = New-Object System.Collections.Generic.List[byte[]]

foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform([single]($size / 256.0), [single]($size / 256.0))

    # Deep blue rounded tile.
    $bgPath = New-RoundedPath 12 12 232 232 54
    $rect = New-Object System.Drawing.RectangleF -ArgumentList 12, 12, 232, 232
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush -ArgumentList $rect, ([System.Drawing.Color]::FromArgb(255, 24, 52, 82)), ([System.Drawing.Color]::FromArgb(255, 7, 16, 32)), ([single]48)
    $g.FillPath($bg, $bgPath)

    # Teal / violet light blooms, clipped to the tile.
    $g.SetClip($bgPath)
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse([single]68, [single]-58, [single]260, [single]260)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush -ArgumentList $glowPath
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(80, 108, 240, 197)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 108, 240, 197))
    $g.FillPath($pgb, $glowPath)
    $glow2 = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow2.AddEllipse([single]-70, [single]132, [single]230, [single]230)
    $pgb2 = New-Object System.Drawing.Drawing2D.PathGradientBrush -ArgumentList $glow2
    $pgb2.CenterColor = [System.Drawing.Color]::FromArgb(62, 102, 185, 255)
    $pgb2.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 102, 185, 255))
    $g.FillPath($pgb2, $glow2)
    $g.ResetClip()

    $edge = New-Object System.Drawing.Pen -ArgumentList ([System.Drawing.Color]::FromArgb(70, 255, 255, 255)), ([single]2)
    $g.DrawPath($edge, $bgPath)

    # Shield outline.
    $shield = New-Object System.Drawing.Drawing2D.GraphicsPath
    $shield.StartFigure()
    $shield.AddBezier([single]128, [single]42, [single]104, [single]56, [single]80, [single]62, [single]58, [single]66)
    $shield.AddBezier([single]58, [single]66, [single]55, [single]112, [single]64, [single]148, [single]84, [single]181)
    $shield.AddBezier([single]84, [single]181, [single]98, [single]200, [single]113, [single]212, [single]128, [single]220)
    $shield.AddBezier([single]128, [single]220, [single]143, [single]212, [single]158, [single]200, [single]172, [single]181)
    $shield.AddBezier([single]172, [single]181, [single]192, [single]148, [single]201, [single]112, [single]198, [single]66)
    $shield.AddBezier([single]198, [single]66, [single]176, [single]62, [single]152, [single]56, [single]128, [single]42)
    $shield.CloseFigure()

    # Very subtle shield fill.
    $fillBrush = New-Object System.Drawing.SolidBrush -ArgumentList ([System.Drawing.Color]::FromArgb(34, 108, 240, 197))
    $g.FillPath($fillBrush, $shield)
    $shieldPen = New-Object System.Drawing.Pen -ArgumentList ([System.Drawing.Color]::FromArgb(255, 108, 240, 197)), ([single]10)
    $shieldPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPath($shieldPen, $shield)

    # Keyhole inside the shield.
    $keyBrush = New-Object System.Drawing.SolidBrush -ArgumentList ([System.Drawing.Color]::FromArgb(255, 108, 240, 197))
    $g.FillEllipse($keyBrush, [single]108, [single]88, [single]40, [single]40)
    $keyPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $keyPath.AddPolygon(@(
        (New-Object System.Drawing.PointF -ArgumentList 120, 120),
        (New-Object System.Drawing.PointF -ArgumentList 136, 120),
        (New-Object System.Drawing.PointF -ArgumentList 144, 164),
        (New-Object System.Drawing.PointF -ArgumentList 112, 164)
    ))
    $g.FillPath($keyBrush, $keyPath)

    $keyBrush.Dispose()
    $keyPath.Dispose()
    $fillBrush.Dispose()
    $shieldPen.Dispose()
    $shield.Dispose()
    $edge.Dispose()
    $bg.Dispose()
    $pgb.Dispose()
    $pgb2.Dispose()
    $glowPath.Dispose()
    $glow2.Dispose()
    $bgPath.Dispose()
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$outDir = Split-Path -Parent $Output
if ($outDir -and -not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Path $outDir | Out-Null
}
$stream = [System.IO.File]::Create($Output)
$writer = New-Object System.IO.BinaryWriter -ArgumentList $stream
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $writer.Write([byte]$dim)
    $writer.Write([byte]$dim)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$frames[$i].Length)
    $writer.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($frame in $frames) {
    $writer.Write($frame)
}
$writer.Dispose()
$stream.Dispose()
Write-Host ("Wrote {0} ({1} bytes, {2} frames)" -f $Output, (Get-Item -LiteralPath $Output).Length, $sizes.Count)
