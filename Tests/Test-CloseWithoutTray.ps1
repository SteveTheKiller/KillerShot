# KillerShot never runs without a window or a tray icon, and Exit always ends it.
# Opens real windows and closes the taskbar for a while, so run it in the desktop session of a test machine only,
# with no other KillerShot running there. It takes about two minutes.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$failed = 0
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Desk {
  public delegate bool Each(IntPtr window, IntPtr data);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string type, string name);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr data);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
  [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
  // The window that hears from the tray icon counts as visible too, and has no size.
  public static int Shown(int process) { int n = 0; EnumWindows((w, _) => { int p; Rect r; GetWindowThreadProcessId(w, out p); if (p == process && IsWindowVisible(w) && GetWindowRect(w, out r) && r.Right - r.Left > 50 && r.Bottom - r.Top > 20) n++; return true; }, IntPtr.Zero); return n; }
}
'@

function Wait-Until([int]$seconds, [scriptblock]$true_) {
    for ($i = 0; $i -lt $seconds * 5; $i++) { if (& $true_) { return $true }; Start-Sleep -Milliseconds 200 }
    return $false
}
function Start-Shot([string[]]$arguments, [bool]$window = $true) {
    $start = @{ FilePath = $Exe; PassThru = $true }
    if ($arguments) { $start.ArgumentList = $arguments }
    $script:app = Start-Process @start
    if ($window -and -not (Wait-Until 30 { $app.HasExited -or [Desk]::Shown($app.Id) -gt 0 })) { throw 'No window came up.' }
    Start-Sleep -Seconds 4
    $app.Refresh()
}
function Close-Shot { $app.Refresh(); if (-not $app.CloseMainWindow()) { throw 'The window took no close.' } }
function Send-Command([string]$command) { Start-Process -FilePath $Exe -ArgumentList $command -WindowStyle Hidden -Wait }
function Test-Case([string]$what, [scriptblock]$run) {
    try { $ok = & $run; $found = "ended=$($app.HasExited) windows=$(if ($app.HasExited) { 0 } else { [Desk]::Shown($app.Id) })" }
    catch { $ok = $false; $found = $_.Exception.Message }
    finally { if ($app -and -not $app.HasExited) { $app.Kill(); $app.WaitForExit() } }
    "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $what`: $found"
    if (-not $ok) { $script:failed++ }
}
function Close-Taskbar {
    # What "Exit Explorer" on the taskbar's own menu sends. Windows doesn't start it again by itself after that.
    [Desk]::PostMessage([Desk]::FindWindow('Shell_TrayWnd', $null), 0x5B4, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    if (-not (Wait-Until 15 { [Desk]::FindWindow('Shell_TrayWnd', $null) -eq [IntPtr]::Zero })) { throw 'The taskbar stayed.' }
}
function Open-Taskbar {
    if ([Desk]::FindWindow('Shell_TrayWnd', $null) -eq [IntPtr]::Zero) { Start-Process explorer.exe; Wait-Until 30 { [Desk]::FindWindow('Shell_TrayWnd', $null) -ne [IntPtr]::Zero } | Out-Null; Start-Sleep 3 }
}

if (Get-Process KillerShot -ErrorAction SilentlyContinue) { throw 'Another KillerShot is running here.' }
Test-Case 'Closing without a tray icon ends it' { Start-Shot @('--demo'); Close-Shot; Wait-Until 15 { $app.HasExited } }
Test-Case 'Closing with the tray icon keeps it' { Start-Shot; Close-Shot; Start-Sleep 5; -not $app.HasExited -and [Desk]::Shown($app.Id) -eq 0 }
Test-Case 'Exit ends it from the tray' { Start-Shot; Close-Shot; Start-Sleep 3; Send-Command 'exit'; Wait-Until 15 { $app.HasExited } }
Test-Case 'Exit ends it while a selection is open' {
    Start-Shot; Close-Shot; Start-Sleep 3
    Send-Command 'scroll'   # it starts by asking for a region
    if (-not (Wait-Until 10 { [Desk]::Shown($app.Id) -gt 0 })) { throw 'No selection opened.' }
    Send-Command 'exit'
    Wait-Until 15 { $app.HasExited }
}
Test-Case 'Exit leaves no copy that draws theme pictures' {
    # That copy starts a few seconds after the window, when a picture is missing. This folder holds nothing else.
    Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'KillerShot\Motif') -Recurse -Force -ErrorAction SilentlyContinue
    # The demo quits as soon as its window closes, before the copy can be done.
    $script:app = Start-Process -FilePath $Exe -ArgumentList '--demo' -PassThru
    if (-not (Wait-Until 40 { @(Get-Process KillerShot -ErrorAction SilentlyContinue).Count -gt 1 })) { throw 'No copy started.' }
    Close-Shot
    if (-not $app.WaitForExit(15000)) { return $false }
    Start-Sleep -Milliseconds 300
    $left = @(Get-Process KillerShot -ErrorAction SilentlyContinue)
    $left | Stop-Process -Force
    $left.Count -eq 0
}
try {
    Test-Case 'It shows its window when its tray icon goes away' { Start-Shot; Close-Shot; Start-Sleep 3; Close-Taskbar; Wait-Until 50 { [Desk]::Shown($app.Id) -gt 0 } }
    Test-Case 'It shows its window when it starts in the tray and there is none' { Start-Shot @('--tray') $false; Wait-Until 50 { [Desk]::Shown($app.Id) -gt 0 } }
}
finally { Open-Taskbar }
if ($failed) { "$failed FAILED" } else { 'PASS' }
exit $failed
