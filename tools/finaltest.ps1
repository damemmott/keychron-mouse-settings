Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct POINTF { public int X; public int Y; }
public struct RECTF { public int Left, Top, Right, Bottom; }
public class UiF {
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINTF p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINTF p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECTF r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  public static IntPtr Find(uint pid, string title) {
    IntPtr found = IntPtr.Zero;
    EnumWindows(delegate(IntPtr h, IntPtr l) {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p != pid) return true;
      System.Text.StringBuilder t = new System.Text.StringBuilder(256); GetWindowText(h, t, 256);
      if (t.ToString() == title) { found = h; return false; }
      return true;
    }, IntPtr.Zero);
    return found;
  }
}
"@
[UiF]::SetProcessDPIAware() | Out-Null

$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'dist\KeychronDpi.exe'
$diag = Join-Path $root 'dist\kbd-diag.exe'
$fail = 0

Get-Process KeychronDpi -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 900

Start-Process $exe | Out-Null
Start-Sleep -Seconds 3
$proc = Get-Process KeychronDpi | Select-Object -First 1
$h = $proc.MainWindowHandle
[UiF]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
Start-Sleep -Milliseconds 500

function Click-Client([int]$x, [int]$y, [switch]$Right) {
    $pt = New-Object POINTF
    $pt.X = $x; $pt.Y = $y
    [UiF]::ClientToScreen($h, [ref]$pt) | Out-Null
    if ([UiF]::GetAncestor([UiF]::WindowFromPoint($pt), 2) -ne $h) { Write-Host "  (nothing under $x,$y)"; return $false }
    [UiF]::SetCursorPos($pt.X, $pt.Y) | Out-Null
    Start-Sleep -Milliseconds 150
    $down = if ($Right) { 0x0008 } else { 0x0002 }
    $up = if ($Right) { 0x0010 } else { 0x0004 }
    [UiF]::mouse_event($down, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 70
    [UiF]::mouse_event($up, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 200
    return $true
}
function Press([byte]$vk) { [UiF]::keybd_event($vk, 0, 0, [UIntPtr]::Zero); [UiF]::keybd_event($vk, 0, 2, [UIntPtr]::Zero) }
function Type-Text([string]$t) { foreach ($c in $t.ToCharArray()) { Press ([byte][char]$c); Start-Sleep -Milliseconds 60 } }
function Get-Dpi {
    $line = (& $diag) -join ' '
    # kbd-diag opens the same HID device; give the app time to recover before
    # the next interaction so a transient read failure cannot disable the UI.
    Start-Sleep -Milliseconds 2500
    if ($line -match '(\d+) DPI') { return [int]$Matches[1] }
    return -1
}
function Check([string]$what, [int]$got, [int]$want) {
    if ($got -eq $want) { Write-Host "PASS  $what = $got" }
    else { Write-Host "FAIL  $what = $got (expected $want)"; $script:fail++ }
}
function Capture([string]$name) {
    $r = New-Object RECTF
    [UiF]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc()
    [UiF]::PrintWindow($h, $dc, 2) | Out-Null
    $g.ReleaseHdc($dc)
    $out = Join-Path $env:TEMP ("keychron-{0}.png" -f $name)
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose()
    $bmp.Dispose()
    Write-Host $out
}

Write-Host '=== battery detection ==='
$line = (& $diag) -join ' '
if ($line -match 'battery (\d+)%') {
    $batt = [int]$Matches[1]
    if ($batt -ge 0 -and $batt -le 100) { Write-Host "PASS  battery reported = $batt%" }
    else { Write-Host "FAIL  battery out of range: $batt"; $script:fail++ }
} else {
    Write-Host "FAIL  no battery reading in: $line"; $script:fail++
}

Write-Host '=== presets ==='
Click-Client 288 198 | Out-Null
Start-Sleep -Milliseconds 2200
Check 'preset 3,200' (Get-Dpi) 3200

Click-Client 366 198 | Out-Null
Start-Sleep -Milliseconds 2200
Check 'preset 6,400' (Get-Dpi) 6400

Write-Host '=== typed entry ==='
Click-Client 120 62 | Out-Null
Start-Sleep -Milliseconds 350
Type-Text '2400'
Press 0x0D
Start-Sleep -Milliseconds 2200
Check 'typed 2400 + Enter' (Get-Dpi) 2400

Write-Host '=== right-click saves current DPI ==='
Click-Client 366 198 -Right | Out-Null
Start-Sleep -Milliseconds 1200
$saved = (Get-ItemProperty 'HKCU:\Software\KeychronDpi').Preset4
Check 'preset 5 saved' $saved 2400
Check 'device unchanged' (Get-Dpi) 2400

Write-Host '=== slider drag ==='
$pt = New-Object POINTF
$pt.X = 103; $pt.Y = 126
[UiF]::ClientToScreen($h, [ref]$pt) | Out-Null
[UiF]::SetCursorPos($pt.X, $pt.Y) | Out-Null
Start-Sleep -Milliseconds 150
[UiF]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 120
foreach ($x in 110..200) { if ($x % 10 -ne 0) { continue }
    $p2 = New-Object POINTF; $p2.X = $x; $p2.Y = 126
    [UiF]::ClientToScreen($h, [ref]$p2) | Out-Null
    [UiF]::SetCursorPos($p2.X, $p2.Y) | Out-Null
    Start-Sleep -Milliseconds 50
}
[UiF]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 2200
Check 'slider ~18,900' (Get-Dpi) 18900

Write-Host '=== restore 1600 ==='
Click-Client 210 198 | Out-Null
Start-Sleep -Milliseconds 2200
Check 'preset 1,600' (Get-Dpi) 1600
Set-ItemProperty 'HKCU:\Software\KeychronDpi' -Name Preset4 -Value 6400 -Type DWord

Write-Host '=== start-with-windows toggle ==='
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$before = (Get-ItemProperty $run -ErrorAction SilentlyContinue).KeychronDpi
Click-Client 38 254 | Out-Null
Start-Sleep -Milliseconds 500
$afterOne = (Get-ItemProperty $run -ErrorAction SilentlyContinue).KeychronDpi
Write-Host "  before : $before"
Write-Host "  click 1: $afterOne"
# State-independent: the entry must flip on the first click and come back
# exactly as it started on the second, whatever it started as.
if ("$before" -ne "$afterOne") { Write-Host 'PASS  toggle flips the Run entry' } else { Write-Host 'FAIL  toggle flips the Run entry'; $script:fail++ }
if ("$afterOne" -eq '' -or "$afterOne" -match 'KeychronDpi\.exe') { Write-Host 'PASS  Run entry is a value the app writes' } else { Write-Host "FAIL  Run entry is a value the app writes (got '$afterOne')"; $script:fail++ }

Click-Client 38 254 | Out-Null
Start-Sleep -Milliseconds 500
$afterTwo = (Get-ItemProperty $run -ErrorAction SilentlyContinue).KeychronDpi
Write-Host "  click 2: $afterTwo"
if ("$before" -eq "$afterTwo") { Write-Host 'PASS  toggle restores the Run entry' } else { Write-Host 'FAIL  toggle restores the Run entry'; $script:fail++ }

Write-Host '=== close hides to tray, second launch reopens ==='
[UiF]::PostMessage($h, 0x0112, [IntPtr]0xF060, [IntPtr]::Zero) | Out-Null
Start-Sleep -Milliseconds 900
$hidden = -not [UiF]::IsWindowVisible($h)
$alive = -not $proc.HasExited
Write-Host "  after close: visible=$(-not $hidden) running=$alive"
if ($hidden -and $alive) { Write-Host 'PASS  close hides, keeps running' } else { Write-Host 'FAIL  close'; $script:fail++ }

$second = Start-Process $exe -PassThru
Start-Sleep -Seconds 2
$second.Refresh()
$visible = [UiF]::IsWindowVisible($h)
Write-Host "  after second launch: second exited=$($second.HasExited) visible=$visible"
if ($second.HasExited -and $visible) { Write-Host 'PASS  second launch reopens first window' } else { Write-Host 'FAIL  second launch'; $script:fail++ }

Start-Sleep -Milliseconds 600
Capture 'final' | Out-Null

Write-Host ''
if ($fail -eq 0) { Write-Host 'ALL TESTS PASSED' } else { Write-Host "$fail TEST(S) FAILED" }
exit $fail
