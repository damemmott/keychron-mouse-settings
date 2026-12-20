Add-Type -AssemblyName System.Drawing
$ico = New-Object System.Drawing.Icon (Join-Path $PSScriptRoot '..\app.ico'), 32, 32
foreach ($size in 16, 32) {
    $src = New-Object System.Drawing.Icon (Join-Path $PSScriptRoot '..\app.ico'), $size, $size
    $bmp = $src.ToBitmap()
    $out = Join-Path $env:TEMP ("keychron-icon-{0}.png" -f $size)
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $src.Dispose()
    Write-Host $out
}
$ico.Dispose()
