# Builds KeychronDpi.exe (tray app) and kbd-diag.exe (console diagnostics).
# Requires only the .NET Framework 4.x compiler that ships with Windows.

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot

try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) {
        $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    }
    if (-not (Test-Path $csc)) {
        throw 'Could not find the .NET Framework C# compiler (csc.exe).'
    }

    New-Item -ItemType Directory -Force -Path 'dist' | Out-Null

    # ---- icon ------------------------------------------------------------
    Add-Type -AssemblyName System.Drawing

    function New-RoundedRect([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
        $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
        $d = $r * 2
        $path.AddArc([float]$x, [float]$y, [float]$d, [float]$d, 180, 90)
        $path.AddArc([float]($x + $w - $d), [float]$y, [float]$d, [float]$d, 270, 90)
        $path.AddArc([float]($x + $w - $d), [float]($y + $h - $d), [float]$d, [float]$d, 0, 90)
        $path.AddArc([float]$x, [float]($y + $h - $d), [float]$d, [float]$d, 90, 90)
        $path.CloseFigure()
        return $path
    }

    function New-IconBitmap([int]$size) {
        $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)

        $s = $size / 64.0
        $blue = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 91, 140, 255))
        $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)

        $pad = 2 * $s
        $bg = New-RoundedRect $pad $pad ($size - 2 * $pad) ($size - 2 * $pad) (15 * $s)
        $g.FillPath($blue, $bg)

        $body = New-RoundedRect (23 * $s) (12 * $s) (18 * $s) (40 * $s) (9 * $s)
        $g.FillPath($white, $body)

        $wheel = New-RoundedRect (30 * $s) (18 * $s) (4 * $s) (10 * $s) (2 * $s)
        $g.FillPath($blue, $wheel)

        $g.Dispose()
        return $bmp
    }

    # A PNG-compressed ICO keeps the alpha channel; Icon.Save() flattens it.
    $sizes = @(16, 24, 32, 48, 256)
    $images = @()
    foreach ($s in $sizes) {
        $bmp = New-IconBitmap $s
        $ms = [System.IO.MemoryStream]::new()
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $images += [pscustomobject]@{ Size = $s; Data = $ms.ToArray() }
        $bmp.Dispose()
        $ms.Dispose()
    }

    $stream = [System.IO.File]::Create((Join-Path $PSScriptRoot 'app.ico'))
    $writer = [System.IO.BinaryWriter]::new($stream)
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $dim = if ($image.Size -ge 256) { 0 } else { $image.Size }
        $writer.Write([byte]$dim)
        $writer.Write([byte]$dim)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$image.Data.Length)
        $writer.Write([UInt32]$offset)
        $offset += $image.Data.Length
    }
    foreach ($image in $images) {
        $writer.Write($image.Data)
    }
    $writer.Close()
    $stream.Dispose()
    # ---- compile ---------------------------------------------------------
    $refs = @(
        '/r:System.dll',
        '/r:System.Core.dll',
        '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll',
        '/r:System.Web.Extensions.dll'
    )
    $sources = Get-ChildItem -Path 'src' -Filter '*.cs' | ForEach-Object { $_.FullName }

    Write-Host 'Building dist\KeychronDpi.exe ...'
    & $csc /nologo /target:winexe /optimize+ /platform:anycpu `
        "/out:$(Join-Path $PSScriptRoot 'dist\KeychronDpi.exe')" `
        "/win32icon:$(Join-Path $PSScriptRoot 'app.ico')" `
        "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')" `
        @refs @sources
    if ($LASTEXITCODE -ne 0) { throw 'Main build failed.' }

    Write-Host 'Building dist\kbd-diag.exe ...'
    & $csc /nologo /target:exe /optimize+ /platform:anycpu /define:DIAG `
        "/out:$(Join-Path $PSScriptRoot 'dist\kbd-diag.exe')" `
        @refs @sources
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostics build failed.' }

    Write-Host ''
    Get-ChildItem dist | ForEach-Object {
        Write-Host ('  {0}  {1:N0} KB' -f $_.Name, ($_.Length / 1KB))
    }
}
finally {
    Pop-Location
}
