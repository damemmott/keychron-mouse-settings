Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public struct RECTS { public int Left, Top, Right, Bottom; }
public class Cap {
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECTS r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
"@
[Cap]::SetProcessDPIAware() | Out-Null

$root = Split-Path $PSScriptRoot -Parent
Get-Process KeychronDpi -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 900
Set-ItemProperty 'HKCU:\Software\KeychronDpi' -Name Preset4 -Value 6400 -Type DWord
Start-Process "$root\dist\KeychronDpi.exe" | Out-Null
Start-Sleep -Seconds 4

$p = Get-Process KeychronDpi | Select-Object -First 1
$h = $p.MainWindowHandle
[Cap]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
Start-Sleep -Milliseconds 500

$r = New-Object RECTS
[Cap]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Right - $r.Left
$ht = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap $w, $ht
$g = [System.Drawing.Graphics]::FromImage($bmp)
$dc = $g.GetHdc()
[Cap]::PrintWindow($h, $dc, 2) | Out-Null
$g.ReleaseHdc($dc)
New-Item -ItemType Directory -Force -Path "$root\docs" | Out-Null
$out = "$root\docs\screenshot.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()
[Cap]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
Write-Host "$out  (${w}x${ht})"
