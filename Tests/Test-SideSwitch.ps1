# The switch in the title bar opens its page however a side is taken: through UI Automation, which is what a screen reader
# uses, with the keyboard, and with F10. Opens the demo's window, so run it in the desktop session of a test machine only,
# with no other KillerShot running there.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
if (Get-Process KillerShot -ErrorAction SilentlyContinue) { throw 'Another KillerShot is running here.' }
$failed = 0
function Find-Named([string]$name) {
    $condition = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name
    [Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle).FindFirst('Descendants', $condition)
}
# Record scene is only there while the scenes show.
function Test-Scenes { $button = Find-Named 'Record scene'; [bool]($button -and -not $button.Current.IsOffscreen) }
function Say([string]$what, [bool]$scenes) {
    for ($i = 0; $i -lt 25 -and (Test-Scenes) -ne $scenes; $i++) { Start-Sleep -Milliseconds 200 }
    $side = if ($scenes) { 'Virtual camera' } else { 'Album' }
    $on = (Find-Named $side).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
    $ok = (Test-Scenes) -eq $scenes -and $on
    "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $what"
    if (-not $ok) { $script:failed++ }
}
function Select-Side([string]$name) { (Find-Named $name).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
$app = Start-Process -FilePath $Exe -ArgumentList '--demo' -PassThru
try {
    for ($i = 0; $i -lt 150 -and -not $app.MainWindowHandle; $i++) { Start-Sleep -Milliseconds 200; $app.Refresh() }
    Start-Sleep 5
    Say 'the album is on at first' $false
    Select-Side 'Virtual camera'; Say 'selecting Virtual camera shows the scenes' $true
    Select-Side 'Album'; Say 'selecting Album goes back' $false
    (Find-Named 'Album').SetFocus(); Start-Sleep -Milliseconds 300
    [Windows.Forms.SendKeys]::SendWait('{RIGHT}'); Start-Sleep -Milliseconds 300
    [Windows.Forms.SendKeys]::SendWait(' '); Say 'an arrow key and Space show the scenes' $true
    [Windows.Forms.SendKeys]::SendWait('{F10}'); Say 'F10 goes back' $false
    [Windows.Forms.SendKeys]::SendWait('{F10}'); Say 'F10 shows the scenes' $true
}
finally { if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit() } }
if ($failed) { "$failed FAILED"; exit 1 }
'PASS'
