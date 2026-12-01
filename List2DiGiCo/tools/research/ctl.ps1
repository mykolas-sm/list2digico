# ctl.ps1 <action> [args]  - actions: front | shot <file> [x y w h] | click x y | dclick x y | rclick x y | type "text" | key "{ENTER}" | wins
param([string]$action, [string]$a1, [string]$a2, [string]$a3, [string]$a4, [string]$a5)
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
if (-not ([System.Management.Automation.PSTypeName]'U').Type) {
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public class U {
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public struct RECT { public int L, T, R, B; }
  public static List<string> Wins(uint pid) {
    var l = new List<string>();
    EnumWindows((h, p) => { uint q; GetWindowThreadProcessId(h, out q);
      if (q == pid && IsWindowVisible(h)) { RECT r; GetWindowRect(h, out r); var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
        l.Add(h.ToInt64() + "|" + r.L + "," + r.T + "," + (r.R - r.L) + "x" + (r.B - r.T) + "|" + sb); }
      return true; }, IntPtr.Zero);
    return l;
  }
}
"@
}
[void][U]::SetProcessDPIAware()
$q = Get-Process $(if ($env:CTLPROC) { $env:CTLPROC } else { "Quantum3" }) | Select-Object -First 1
switch ($action) {
  'wins'  { [U]::Wins([uint32]$q.Id) }
  'front' {
    foreach ($w in [U]::Wins([uint32]$q.Id)) { $h = [IntPtr][long]($w.Split('|')[0]); if ([U]::IsIconic($h)) { [void][U]::ShowWindow($h, 9) } ; [void][U]::SetForegroundWindow($h) }
    $q2 = Get-Process Quantum3; [void][U]::ShowWindow($q2.MainWindowHandle, 9)
    Start-Sleep -Milliseconds 500
  }
  'frontw' {
    foreach ($w in [U]::Wins([uint32]$q.Id)) { $p=$w.Split('|'); if ($p[2] -like "*$a1*") { $h = [IntPtr][long]$p[0]; if ([U]::IsIconic($h)) { [void][U]::ShowWindow($h, 9) }
        # Alt tap lifts Windows' foreground lock so SetForegroundWindow works from a background process
        [U]::keybd_event(0x12,0,0,[UIntPtr]::Zero); [U]::keybd_event(0x12,0,2,[UIntPtr]::Zero); [void][U]::SetForegroundWindow($h) } }
    Start-Sleep -Milliseconds 400
  }
  'minw' {
    foreach ($w in [U]::Wins([uint32]$q.Id)) { $p=$w.Split('|'); if ($p[2] -like "*$a1*") { [void][U]::ShowWindow([IntPtr][long]$p[0], 6) } }
  }
  'shot' {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $x = 0; $y = 0; $w = $b.Width; $h = $b.Height
    if ($a2) { $x = [int]$a2; $y = [int]$a3; $w = [int]$a4; $h = [int]$a5 }
    $bmp = New-Object Drawing.Bitmap $w, $h
    $g = [Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($x, $y, 0, 0, $bmp.Size); $bmp.Save($a1)
  }
  'click'  { [void][U]::SetCursorPos([int]$a1, [int]$a2); Start-Sleep -Milliseconds 80; [U]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [U]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
  'drag'   { [void][U]::SetCursorPos([int]$a1, [int]$a2); Start-Sleep -Milliseconds 80; [U]::mouse_event(2,0,0,0,[UIntPtr]::Zero); for ($i = 1; $i -le 10; $i++) { [void][U]::SetCursorPos([int]$a1 + ([int]$a3 - [int]$a1) * $i / 10, [int]$a2 + ([int]$a4 - [int]$a2) * $i / 10); Start-Sleep -Milliseconds 30 }; [U]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 300 }
  'dclick' { [void][U]::SetCursorPos([int]$a1, [int]$a2); Start-Sleep -Milliseconds 80; 1..2 | % { [U]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [U]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }; Start-Sleep -Milliseconds 400 }
  'rclick' { [void][U]::SetCursorPos([int]$a1, [int]$a2); Start-Sleep -Milliseconds 80; [U]::mouse_event(8,0,0,0,[UIntPtr]::Zero); [U]::mouse_event(16,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
  'type'   { [System.Windows.Forms.SendKeys]::SendWait($a1); Start-Sleep -Milliseconds 300 }
  'key'    { [System.Windows.Forms.SendKeys]::SendWait($a1); Start-Sleep -Milliseconds 300 }
}
