# Capture a window by process name or id, DPI-correct, with NOVA on top.
# Usage: .\scripts\shot.ps1 -Name nova-home [-ProcessId 123]
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [int]$ProcessId = 0,
    [string]$ProcessName = "NOVA.App",
    [string]$OutDir = "$env:TEMP\opencode"
)

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Shot {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
    public struct RECT { public int Left, Top, Right, Bottom; }
}
"@
[Shot]::SetProcessDPIAware() | Out-Null
Add-Type -AssemblyName System.Drawing

$p = if ($ProcessId -gt 0) { Get-Process -Id $ProcessId } else { Get-Process $ProcessName -ErrorAction Stop | Select-Object -First 1 }

for ($i = 0; $i -lt 60; $i++) {
    $p.Refresh()
    if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
    Start-Sleep -Milliseconds 500
}

$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { throw "window not found" }

[Shot]::ShowWindow($h, 9) | Out-Null
[Shot]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0003) | Out-Null
Start-Sleep -Milliseconds 1200

$r = New-Object Shot+RECT
[Shot]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Right - $r.Left
$hgt = $r.Bottom - $r.Top

$bmp = New-Object System.Drawing.Bitmap $w, $hgt
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
$path = Join-Path $OutDir "$Name.png"
$bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bmp.Dispose()

[Shot]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0003) | Out-Null
Set-Content "$env:TEMP\nova-rect.txt" "$($r.Left),$($r.Top),$w,$hgt"
"saved $path ${w}x${hgt}"
