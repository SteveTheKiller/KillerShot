#Requires -Version 7
# test.ps1 - the release readiness tests, run before release.ps1.
# Needs PowerShell 7: the command line checks start the app with ProcessStartInfo.ArgumentList.
#
#   .\test.ps1
#
# KillerShot has no test project. This builds the app and the CLI, then runs the checks that open
# no window and capture nothing: the XAML rules, the style probes and the window-free command line.
# The --selftest checks capture the real monitors, so they run on a test machine, never here.

Set-Location -Path $PSScriptRoot

function Fail([string]$Message) {
    Write-Host ""
    Write-Host "RED: $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Check([string]$Name, [scriptblock]$Body) {
    $global:LASTEXITCODE = 0
    try { & $Body }
    catch { Fail "$Name failed - fix it before releasing: $($_.Exception.Message)" }
    if ($LASTEXITCODE -ne 0) { Fail "$Name failed with exit code $LASTEXITCODE - fix it before releasing" }
}

# These files never need the tests again. Anything a test reads must stay out of this list.
$docs = '^(shot-landing|docs)/|^(README|CONTRIBUTING)\.md$'
. (Join-Path $PSScriptRoot 'build\docs-only-tests.ps1')
$pass = Start-TestPass $PSScriptRoot $docs
if ($pass.Kept) { exit 0 }

$app = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\KillerShot.exe'
$appDll = Join-Path $PSScriptRoot 'bin\Release\net10.0-windows\KillerShot.dll'
$work = Join-Path ([IO.Path]::GetTempPath()) ('KillerShot-test-' + [guid]::NewGuid().ToString('N'))

Step "Building KillerShot and the CLI (Release)"
dotnet build (Join-Path $PSScriptRoot 'KillerShot.csproj') -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Fail 'Release build failed - fix it before releasing' }
dotnet build (Join-Path $PSScriptRoot 'KillerShot.Cli\KillerShot.Cli.csproj') -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Fail 'Release CLI build failed - fix it before releasing' }

try {
    Step "Checking the camera's signature"
    # The exe embeds Camera\KillerShot.Camera.dll as it is on disk, and Windows only loads a signed
    # camera, so an unsigned rebuild would ship a camera that never starts.
    Check 'Camera signature' {
        $camera = Get-AuthenticodeSignature (Join-Path $PSScriptRoot 'Camera\KillerShot.Camera.dll')
        if ($camera.Status -ne 'Valid' -or $camera.SignerCertificate.Subject -notmatch 'CN=Open Source Developer Stephen Riley,') {
            throw "Camera\KillerShot.Camera.dll is $($camera.Status); sign it, put its hash in Camera\README.md and commit both"
        }
    }

    Step "Checking the XAML rules and the QR copy"
    Check 'Button shadows' { & (Join-Path $PSScriptRoot 'Tests\Test-ButtonShadows.ps1') }
    Check 'Dialog spacing' { & (Join-Path $PSScriptRoot 'Tests\Test-DialogSpacing.ps1') }
    Check 'Dialog caption close' { & (Join-Path $PSScriptRoot 'Tests\Test-DialogCaptionClose.ps1') }
    Check 'Title bar text' { & (Join-Path $PSScriptRoot 'Tests\Test-TitleBarText.ps1') }
    Check 'Keyboard focus rings' { & (Join-Path $PSScriptRoot 'Tests\Test-KeyboardFocusRingStyles.ps1') }
    Check 'QR copy' { & (Join-Path $PSScriptRoot 'Tests\Test-QrCopy.ps1') }
    Check 'App Settings' { & (Join-Path $PSScriptRoot 'Tests\Test-AppSettings.ps1') }
    Check 'Right-to-left pins' { & (Join-Path $PSScriptRoot 'Tests\Test-RightToLeftPins.ps1') }
    Check 'Text line breaks' { & (Join-Path $PSScriptRoot 'Tests\Test-TextLineBreaks.ps1') }
    Check 'Background requests' { & (Join-Path $PSScriptRoot 'Tests\Test-BackgroundRequests.ps1') }
    Check 'Site links' { & (Join-Path $PSScriptRoot 'Tests\Test-SiteLinks.ps1') }

    Step "Running the style probes"
    Check 'Culture writes' { & (Join-Path $PSScriptRoot 'Tests\CultureWrites\Test-CultureWrites.ps1') -WorkDirectory (Join-Path $work 'culture') -AppDll $appDll }
    Check 'Dock spacing' { & (Join-Path $PSScriptRoot 'Tests\DockSpacing\Test-DockSpacing.ps1') -WorkDirectory (Join-Path $work 'dock') }
    Check 'Window outline' { & (Join-Path $PSScriptRoot 'Tests\WindowOutline\Test-WindowOutline.ps1') -WorkDirectory (Join-Path $work 'window-outline') -AppDll $appDll }
    Check 'Window recording' { & (Join-Path $PSScriptRoot 'Tests\WindowRecording\Test-WindowRecording.ps1') -WorkDirectory (Join-Path $work 'window-recording') -AppDll $appDll }
    Check 'Selector capture' { & (Join-Path $PSScriptRoot 'Tests\SelectorCapture\Test-SelectorCapture.ps1') -WorkDirectory (Join-Path $work 'selector-capture') -AppDll $appDll }
    Check 'Reading pause' { & (Join-Path $PSScriptRoot 'Tests\ReadingPause\Test-ReadingPause.ps1') -WorkDirectory (Join-Path $work 'reading-pause') -AppDll $appDll }
    Check 'Scene load' { & (Join-Path $PSScriptRoot 'Tests\SceneLoad\Test-SceneLoad.ps1') -WorkDirectory (Join-Path $work 'scene-load') -AppDll $appDll }
    Check 'Scene effects' { & (Join-Path $PSScriptRoot 'Tests\SceneEffects\Test-SceneEffects.ps1') -WorkDirectory (Join-Path $work 'scene-effects') -AppDll $appDll }
    Check 'Outline button caption' { & (Join-Path $PSScriptRoot 'Tests\OutlineButtonCaption\Test-OutlineButtonCaption.ps1') -WorkDirectory (Join-Path $work 'outline') -AppDll $appDll }

    Step "Checking the window-free command line"
    Check 'Command entry' { & (Join-Path $PSScriptRoot 'Tests\Test-CommandEntry.ps1') -AppPath $app }
    Check 'CLI outputs' { & (Join-Path $PSScriptRoot 'Tests\Test-CliOutputs.ps1') -AppPath $app }
    Check 'CLI rect overflow' { & (Join-Path $PSScriptRoot 'Tests\Test-CliRectOverflow.ps1') -App $app }
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}

Save-TestPass $pass
Write-Host ""
Write-Host "GREEN: release.ps1 is clear to run." -ForegroundColor Green
exit 0
