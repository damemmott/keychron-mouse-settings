Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public struct Pd3 { public int X; public int Y; }
public class W9b {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out WR9 r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref Pd3 p);
  public struct WR9 { public int Left, Top, Right, Bottom; }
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

$proc = Get-Process KeychronDpi -ErrorAction Stop | Select-Object -First 1
$h = [W9b]::Find([uint32]$proc.Id, 'Keychron DPI')
Write-Host ("hwnd=0x{0:x}" -f $h.ToInt64())

$r = New-Object W9b+WR9
[W9b]::GetWindowRect($h, [ref]$r) | Out-Null
Write-Host ("window rect {0},{1} {2}x{3}" -f $r.Left, $r.Top, ($r.Right - $r.Left), ($r.Bottom - $r.Top))

$origin = New-Object Pd3; $origin.X = 0; $origin.Y = 0
[W9b]::ClientToScreen($h, [ref]$origin) | Out-Null
Write-Host ("client origin {0},{1}  => frame offset {2},{3}" -f $origin.X, $origin.Y, ($origin.X - $r.Left), ($origin.Y - $r.Top))

$root = [System.Windows.Automation.AutomationElement]::FromHandle($h)
$all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    [System.Windows.Automation.Condition]::TrueCondition)
Write-Host ("elements: {0}" -f $all.Count)
foreach ($el in $all) {
    $b = $el.Current.BoundingRectangle
    if ($b.Width -le 0) { continue }
    $cx = [int]($b.X - $origin.X)
    $cy = [int]($b.Y - $origin.Y)
    Write-Host ("  client({0},{1} {2}x{3})  class='{4}' name='{5}'" -f `
        $cx, $cy, [int]$b.Width, [int]$b.Height, $el.Current.ClassName, $el.Current.Name)
}
