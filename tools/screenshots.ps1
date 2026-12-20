Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct Ps { public int X; public int Y; }
public struct Rs { public int Left, Top, Right, Bottom; }
public class Shots {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref Ps p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Ps p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rs r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public static IntPtr Find(uint pid, string title) {
    IntPtr found = IntPtr.Zero;
    EnumWindows(delegate(IntPtr h, IntPtr l) {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p != pid) return true;
      StringBuilder t = new StringBuilder(256); GetWindowText(h, t, 256);
      if (t.ToString() == title) { found = h; return false; }
      return true;
    }, IntPtr.Zero);
    return found;
  }
}
"@
[Shots]::SetProcessDPIAware() | Out-Null

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class Count9 {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
  public static int MacroListCount(IntPtr root) {
    IntPtr found = IntPtr.Zero;
    EnumChildWindows(root, delegate(IntPtr h, IntPtr l) {
      StringBuilder c = new StringBuilder(256); GetClassName(h, c, 256);
      if (c.ToString().IndexOf("LISTBOX", StringComparison.OrdinalIgnoreCase) >= 0) { found = h; return false; }
      return true;
    }, IntPtr.Zero);
    if (found == IntPtr.Zero) return -1;
    return SendMessage(found, 0x018B, IntPtr.Zero, IntPtr.Zero).ToInt32();   // LB_GETCOUNT
  }
}
"@

# Captures docs\macros.png: the macro tab, with a sample macro in it when the
# store is empty. The sample is deleted again, so the run is a no-op for the
# user's own macros.
$root = Split-Path $PSScriptRoot -Parent
$json = Join-Path $env:APPDATA 'KeychronDpi\profiles.json'

$proc = Get-Process KeychronDpi -ErrorAction Stop | Select-Object -First 1
$h = [Shots]::Find([uint32]$proc.Id, 'Keychron DPI')
if ($h -eq [IntPtr]::Zero) { Write-Host 'form window not found'; exit 1 }

[Shots]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
[Shots]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 700

function Click([int]$x, [int]$y) {
    $pt = New-Object Ps; $pt.X = $x; $pt.Y = $y
    [Shots]::ClientToScreen($h, [ref]$pt) | Out-Null
    if ([Shots]::GetAncestor([Shots]::WindowFromPoint($pt), 2) -ne $h) { Write-Host "  miss at $x,$y"; return }
    [Shots]::SetCursorPos($pt.X, $pt.Y) | Out-Null
    Start-Sleep -Milliseconds 160
    [Shots]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 70
    [Shots]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 800
}

function Save([string]$path) {
    Start-Sleep -Milliseconds 1200
    # Nudge the window a pixel: forces a full re-composite, so the capture
    # cannot return a frame from before the last state change.
    $r = New-Object Rs
    [Shots]::GetWindowRect($h, [ref]$r) | Out-Null
    [Shots]::SetWindowPos($h, [IntPtr]::Zero, $r.Left, ($r.Top - 1), 0, 0, 0x0001 -bor 0x0004) | Out-Null
    Start-Sleep -Milliseconds 700
    [Shots]::GetWindowRect($h, [ref]$r) | Out-Null
    $w = $r.Right - $r.Left; $ht = $r.Bottom - $r.Top
    # Plain PrintWindow (WM_PRINT) walks the child windows and renders them,
    # where the DWM-based capture can return the previous frame.
    $bmp = New-Object System.Drawing.Bitmap $w, $ht
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc()
    [Shots]::PrintWindow($h, $dc, 0) | Out-Null
    $g.ReleaseHdc($dc)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    [Shots]::SetWindowPos($h, [IntPtr]::Zero, $r.Left, ($r.Top + 1), 0, 0, 0x0001 -bor 0x0004) | Out-Null
    Write-Host "$path  (${w}x${ht})"
}

Click 315 325        # Macros tab

$hasMacro = $false
if (Test-Path $json) {
    $data = Get-Content $json -Raw | ConvertFrom-Json
    $active = $data.Profiles[[int]$data.Active]
    if ($active -and $active.Macros -and @($active.Macros).Count -gt 0) { $hasMacro = $true }
}

$created = $false
if (-not $hasMacro) {
    Click 51 229      # New
    Click 353 225     # + 100 ms
    Click 206 251     # Left click
    $created = $true
    if (Test-Path $json) {
        $chk = Get-Content $json -Raw | ConvertFrom-Json
        Write-Host ("  macros after create: {0}" -f @($chk.Profiles[[int]$chk.Active].Macros).Count)
    }
    Write-Host ("  macro list count  : {0}" -f [Count9]::MacroListCount($h))
}

Save (Join-Path $root 'docs\macros.png')

if ($created) {
    # The new macro is the selected one, so Delete removes it directly.
    Click 120 229
}
Click 105 325        # leave the app on the DPI tab
[Shots]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
