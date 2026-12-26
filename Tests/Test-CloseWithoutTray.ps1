# Closing the window ends KillerShot when there is no tray icon to bring it back, and keeps it running when there is one.
# The demo is the copy without an icon. Opens real windows, so run it in the desktop session of a test machine,
# with no other KillerShot running there.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$failed = 0

function Test-Close([string]$what, [string[]]$arguments, [bool]$ends) {
    $start = @{ FilePath = $Exe; PassThru = $true }
    if ($arguments) { $start.ArgumentList = $arguments }
    $app = Start-Process @start
    try {
        for ($i = 0; $i -lt 150 -and -not $app.HasExited -and $app.MainWindowHandle -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $app.Refresh() }
        if ($app.HasExited -or $app.MainWindowHandle -eq [IntPtr]::Zero) { throw "$what`: no window came up." }
        Start-Sleep -Seconds 3
        $app.Refresh()
        if (-not $app.CloseMainWindow()) { throw "$what`: the window took no close." }
        $ended = $app.WaitForExit(15000)
        $app.Refresh()
        $hidden = -not $ended -and $app.MainWindowHandle -eq [IntPtr]::Zero
        $ok = if ($ends) { $ended } else { $hidden }
        "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $what`: ended=$ended hidden=$hidden"
        if (-not $ok) { $script:failed++ }
    }
    finally { if (-not $app.HasExited) { $app.Kill() } }
}

if (Get-Process KillerShot -ErrorAction SilentlyContinue) { throw 'Another KillerShot is running here.' }
Test-Close 'No tray icon' @('--demo') $true
Test-Close 'With the tray icon' @() $false
if ($failed) { "$failed FAILED" } else { 'PASS' }
exit $failed
