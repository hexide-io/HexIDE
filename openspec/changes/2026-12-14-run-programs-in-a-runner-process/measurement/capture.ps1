# #6805 measurement: run a project in the x86 Standalone runner, confirm the process is 32-bit under WoW64, and capture
# its top-level windows by handle with PrintWindow (PW_RENDERFULLCONTENT), which works while they're behind others.
param([string] $Runner, [string] $Project, [string] $OutDir, [int] $WaitSeconds = 20)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class W {
    [DllImport("kernel32.dll")] public static extern bool IsWow64Process(IntPtr h, out bool wow);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    public static List<IntPtr> WindowsOf(uint pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, p) => { uint w; GetWindowThreadProcessId(h, out w); if (w == pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }
}
'@
# Per-monitor aware (v2), so window sizes and the PrintWindow bitmap are both in physical pixels at any scaling.
[void][W]::SetProcessDpiAwarenessContext([IntPtr](-4))
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$clock = [System.Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $Runner -ArgumentList "`"$Project`"" -PassThru
try {
    $deadline = (Get-Date).AddSeconds($WaitSeconds)
    $windows = @()
    while ((Get-Date) -lt $deadline -and -not $p.HasExited) {
        Start-Sleep -Milliseconds 100
        $windows = [W]::WindowsOf([uint32]$p.Id)
        if ($windows.Count -gt 0) { "first window after $($clock.ElapsedMilliseconds) ms (polled every 100 ms)"; Start-Sleep -Seconds 2; $windows = [W]::WindowsOf([uint32]$p.Id); break }
    }
    if ($p.HasExited) { "exited early with code $($p.ExitCode)"; return }
    $wow = $false; [void][W]::IsWow64Process($p.Handle, [ref]$wow)
    "pid $($p.Id): WoW64 (32-bit on 64-bit Windows) = $wow; working set $([math]::Round($p.WorkingSet64 / 1MB)) MB"
    $i = 0
    foreach ($h in $windows) {
        $r = New-Object W+RECT; [void][W]::GetWindowRect($h, [ref]$r)
        $wd = $r.R - $r.L; $ht = $r.B - $r.T
        $sb = New-Object System.Text.StringBuilder 256; [void][W]::GetWindowText($h, $sb, 256)
        "window $i '$($sb.ToString())': $wd x $ht px, DPI $([W]::GetDpiForWindow($h))"
        if ($wd -le 0 -or $ht -le 0) { continue }
        $bmp = New-Object System.Drawing.Bitmap $wd, $ht
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $hdc = $g.GetHdc(); $ok = [W]::PrintWindow($h, $hdc, 2); $g.ReleaseHdc($hdc); $g.Dispose()
        $file = Join-Path $OutDir ("window-$i.png"); $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        "  PrintWindow $ok -> $file"
        $i++
    }
} finally {
    if (-not $p.HasExited) { [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(5000)) { Stop-Process -Id $p.Id -Force } }
    "exit code $($p.ExitCode)"
}
