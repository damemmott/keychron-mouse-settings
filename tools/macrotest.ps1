Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct Pm2 { public int X; public int Y; }
public struct Rm2 { public int Left, Top, Right, Bottom; }
public class MTab {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref Pm2 p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Pm2 p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rm2 r);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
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
[MTab]::SetProcessDPIAware() | Out-Null

$exe = 'C:\Users\amemm\Documents\Default Project\KeychronDpi\dist\KeychronDpi.exe'
$json = Join-Path $env:APPDATA 'KeychronDpi\profiles.json'
$fail = 0

function Assert([string]$what, [bool]$ok) {
    if ($ok) { Write-Host "PASS  $what" } else { Write-Host "FAIL  $what" -ForegroundColor Red; $script:fail++ }
}

function Get-Window {
    $p = Get-Process KeychronDpi -ErrorAction Stop | Select-Object -First 1
    return [MTab]::Find([uint32]$p.Id, 'Keychron DPI')
}

function Click([int]$x, [int]$y) {
    $h = $script:win
    $pt = New-Object Pm2; $pt.X = $x; $pt.Y = $y
    [MTab]::ClientToScreen($h, [ref]$pt) | Out-Null
    if ([MTab]::GetAncestor([MTab]::WindowFromPoint($pt), 2) -ne $h) { Write-Host "  (miss at $x,$y)"; return $false }
    [MTab]::SetCursorPos($pt.X, $pt.Y) | Out-Null
    Start-Sleep -Milliseconds 160
    [MTab]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 70
    [MTab]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 260
    return $true
}

function Press([byte]$vk) {
    [MTab]::keybd_event($vk, 0, 0, [UIntPtr]::Zero)
    [MTab]::keybd_event($vk, 0, 2, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 70
}

function Send-Text([string]$text) {
    foreach ($c in $text.ToCharArray()) {
        $ch = [string]$c
        # Virtual keys for letters are the uppercase ASCII codes; everything
        # else people type in a name shares its ASCII value.
        if ($ch -cmatch '^[a-z]$') { $ch = $ch.ToUpper() }
        Press ([byte][char]$ch)
        Start-Sleep -Milliseconds 60
    }
}

function Focus-App {
    for ($i = 0; $i -lt 5; $i++) {
        [MTab]::SetForegroundWindow($script:win) | Out-Null
        Start-Sleep -Milliseconds 250
        if ([MTab]::GetForegroundWindow() -eq $script:win) { return $true }
        # Windows only lets a foreground process hand off focus; a key press
        # grants us the right for the next call.
        [MTab]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
        [MTab]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 250
    }
    return $false
}

function Shot([string]$name) {
    Start-Sleep -Milliseconds 600
    $r = New-Object Rm2
    [MTab]::GetWindowRect($script:win, [ref]$r) | Out-Null
    $w = $r.Right - $r.Left; $ht = $r.Bottom - $r.Top
    $bmp = New-Object System.Drawing.Bitmap $w, $ht
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $dc = $g.GetHdc()
    [MTab]::PrintWindow($script:win, $dc, 2) | Out-Null
    $g.ReleaseHdc($dc)
    $out = Join-Path $env:TEMP ("keychron-{0}.png" -f $name)
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host ("shot {0} -> {1}" -f $name, $out)
}

# ------------------------------------------------------------------ start
Get-Process KeychronDpi -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 800
if (Test-Path $json) { Copy-Item $json "$json.pre-test" -Force }
Start-Process $exe | Out-Null
Start-Sleep -Seconds 4

$script:win = Get-Window
if ($script:win -eq [IntPtr]::Zero) { Write-Host 'no window'; exit 1 }
[MTab]::SetWindowPos($script:win, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
[MTab]::SetForegroundWindow($script:win) | Out-Null
Start-Sleep -Milliseconds 700

# ------------------------------------------------------- open the macro tab
Assert 'macro tab is clickable' ((Click 315 325) -eq $true)
Start-Sleep -Milliseconds 500

# ------------------------------------------------------------ create a macro
Assert 'New macro creates one' ((Click 51 229) -eq $true)
Start-Sleep -Milliseconds 500

# ------------------------------------------------------------------ naming
Assert 'app has focus for typing' (Focus-App)
Assert 'name box is reachable' ((Click 300 87) -eq $true)
Start-Sleep -Milliseconds 300
[MTab]::keybd_event(0x11, 0, 0, [UIntPtr]::Zero)
Press 0x41
[MTab]::keybd_event(0x11, 0, 2, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 200   # Ctrl+A
Send-Text 'suite test'
Shot 'macro-typed'
Click 282 156 | Out-Null                                 # commit on leave
Start-Sleep -Milliseconds 400

# -------------------------------------------------------------- add steps
Assert 'add delay' ((Click 353 225) -eq $true)
Assert 'add left click' ((Click 206 251) -eq $true)
Assert 'add right click' ((Click 296 251) -eq $true)
Start-Sleep -Milliseconds 500
Shot 'macro-steps'

$data = Get-Content $json -Raw | ConvertFrom-Json
$macro = $data.Profiles[$data.Active].Macros[0]
Assert 'macro name persisted' ($macro.Name -eq 'suite test')
Assert 'five steps stored' ($macro.Steps.Count -eq 5)

# ---------------------------------------------------------------- recording
Assert 'record starts' ((Click 201 225) -eq $true)
Start-Sleep -Milliseconds 400
Send-Text 'hi'
Press 0x1B                                        # Esc stops recording
Start-Sleep -Milliseconds 700
Shot 'macro-recorded'

$data = Get-Content $json -Raw | ConvertFrom-Json
$macro = $data.Profiles[$data.Active].Macros[0]
Assert 'recording appended four key steps' ($macro.Steps.Count -eq 9)

# ------------------------------------------------------- restart + reload
Get-Process KeychronDpi -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 900
Start-Process $exe | Out-Null
Start-Sleep -Seconds 4
$script:win = Get-Window
[MTab]::SetWindowPos($script:win, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002) | Out-Null
[MTab]::SetForegroundWindow($script:win) | Out-Null
Start-Sleep -Milliseconds 700
Click 315 325 | Out-Null
Start-Sleep -Milliseconds 600
Shot 'macro-after-restart'

# ---------------------------------------------------------------- cleanup
Assert 'app has focus for the click' (Focus-App)
Assert 'list item is clickable' ((Click 86 104) -eq $true)
Start-Sleep -Milliseconds 400
Shot 'macro-selected'
Click 120 229 | Out-Null                              # Delete
Start-Sleep -Milliseconds 500

$data = Get-Content $json -Raw | ConvertFrom-Json
Assert 'macro deleted' ($data.Profiles[$data.Active].Macros.Count -eq 0)
Shot 'macro-clean'

if (Test-Path "$json.pre-test") { Remove-Item "$json.pre-test" -Force }

Write-Host ''
if ($fail -eq 0) { Write-Host 'MACRO TEST: all passed' } else { Write-Host "MACRO TEST: $fail failed" -ForegroundColor Red }
exit $fail
