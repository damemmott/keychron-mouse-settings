Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

Add-Type -ReferencedAssemblies 'System.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll' -TypeDefinition @"
using System;
using System.Drawing;
using System.Windows.Forms;

public class BackdropWindow : Form {
    public BackdropWindow() {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(1600, 380, 760, 560);
        Text = "backdrop";
        DoubleBuffered = true;
    }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.Clear(Color.White);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 92, 92))) g.FillRectangle(b, 0, 0, 760, 140);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 140, 255))) g.FillEllipse(b, 60, 200, 260, 260);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 210, 90))) g.FillEllipse(b, 420, 240, 300, 260);
        g.DrawString("BIG BRIGHT TEXT BEHIND THE GLASS", new Font("Segoe UI", 26f, FontStyle.Bold), Brushes.Black, 30, 470);
        g.DrawString("second line of text for the blur to chew on", new Font("Segoe UI", 16f), Brushes.DimGray, 30, 520);
        g.DrawString("ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789", new Font("Consolas", 18f), Brushes.Black, 30, 150);
    }
}
"@

# a bright, patterned window for the app to sit on
$bg = New-Object BackdropWindow
$bg.Show()
[System.Windows.Forms.Application]::DoEvents()
Start-Sleep -Milliseconds 500

# put the app right on top of it
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public class Mv {
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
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
[Mv]::SetProcessDPIAware() | Out-Null

$proc = Get-Process KeychronDpi -ErrorAction Stop | Select-Object -First 1
$h = [Mv]::Find([uint32]$proc.Id, 'Keychron DPI')
if ($h -eq [IntPtr]::Zero) { Write-Host 'form window not found'; exit 1 }
[Mv]::SetWindowPos($h, [IntPtr](-1), 1780, 470, 0, 0, 0x0001) | Out-Null
[Mv]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 2500     # let the glass timer re-sample

Add-Type @"
using System;
using System.Runtime.InteropServices;
public struct WRR { public int Left, Top, Right, Bottom; }
public class CapR {
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out WRR r);
}
"@
$wr = New-Object WRR
[CapR]::GetWindowRect($h, [ref]$wr) | Out-Null
Write-Host ("capturing {0},{1} {2}x{3}" -f $wr.Left, $wr.Top, ($wr.Right - $wr.Left), ($wr.Bottom - $wr.Top))
$pad = 110
$bmp = New-Object System.Drawing.Bitmap (($wr.Right - $wr.Left) + $pad * 2), (($wr.Bottom - $wr.Top) + $pad * 2)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($wr.Left - $pad, $wr.Top - $pad, 0, 0, $bmp.Size)
$g.Dispose()
$out = Join-Path $env:TEMP 'keychron-glass-preview.png'
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
Write-Host $out

# and a clean, window-only shot for the README
$w = $wr.Right - $wr.Left
$ht = $wr.Bottom - $wr.Top
$crop = New-Object System.Drawing.Bitmap $w, $ht
$cg = [System.Drawing.Graphics]::FromImage($crop)
$cg.DrawImage($bmp, (New-Object System.Drawing.Rectangle 0, 0, $w, $ht),
    (New-Object System.Drawing.Rectangle $pad, $pad, $w, $ht), [System.Drawing.GraphicsUnit]::Pixel)
$cg.Dispose()
$docshot = Join-Path (Split-Path $PSScriptRoot -Parent) 'docs\screenshot.png'
$crop.Save($docshot, [System.Drawing.Imaging.ImageFormat]::Png)
$crop.Dispose()
Write-Host $docshot
$bmp.Dispose()

# put the app back where it was and close the backdrop
[Mv]::SetWindowPos($h, [IntPtr](-2), 1507, 531, 0, 0, 0x0001) | Out-Null
$bg.Close(); $bg.Dispose()
