# Click at window-relative coordinates, with the app raised above other windows.
# Usage: .\scripts\click.ps1 -X 100 -Y 752 [-ProcessId 123]
param(
    [Parameter(Mandatory = $true)][int]$X,
    [Parameter(Mandatory = $true)][int]$Y,
    [int]$ProcessId = 0,
    [string]$ProcessName = "NOVA.App"
)

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Clicker {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
    public struct RECT { public int Left, Top, Right, Bottom; }
}
"@
[Clicker]::SetProcessDPIAware() | Out-Null

$p = if ($ProcessId -gt 0) { Get-Process -Id $ProcessId } else { Get-Process $ProcessName -ErrorAction Stop | Select-Object -First 1 }

for ($i = 0; $i -lt 60; $i++) {
    $p.Refresh()
    if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
    Start-Sleep -Milliseconds 500
}

$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { throw "window not found" }

[Clicker]::ShowWindow($h, 9) | Out-Null
[Clicker]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0003) | Out-Null
Start-Sleep -Milliseconds 1000

$r = New-Object Clicker+RECT
[Clicker]::GetWindowRect($h, [ref]$r) | Out-Null

[Clicker]::SetCursorPos($r.Left + $X, $r.Top + $Y)
[Clicker]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
[Clicker]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)

Set-Content "$env:TEMP\nova-rect.txt" "$($r.Left),$($r.Top),$($r.Right - $r.Left),$($r.Bottom - $r.Top)"
"clicked $($r.Left + $X),$($r.Top + $Y)"
