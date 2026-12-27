# The self-tests that need something set up first: a QR picture (Tests\qr-code.png), a process memory limit, or a folder for
# Trash Polka's drawn pictures. They open windows off the screen, so run this in the desktop session of a test machine only.
#   pwsh Tests\Test-SelfTestsWithSetup.ps1 -App <KillerShot.exe> -WorkDirectory <new folder>
param(
    [Parameter(Mandatory)][string]$App,
    [Parameter(Mandatory)][string]$WorkDirectory
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $WorkDirectory) { throw 'Use a new work folder.' }
$App = (Resolve-Path -LiteralPath $App).Path
$work = (New-Item -ItemType Directory -Path $WorkDirectory).FullName
$picture = Join-Path $PSScriptRoot 'qr-code.png'

Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class MemoryLimitedJob
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] information, int length);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
    // Everything in the job ends with it, and no process in it may take more than this many bytes.
    public static IntPtr Create(long bytes)
    {
        IntPtr job = CreateJobObjectW(IntPtr.Zero, null);
        if (job == IntPtr.Zero) throw new Win32Exception();
        var information = new byte[144];   // JOBOBJECT_EXTENDED_LIMIT_INFORMATION on x64
        BitConverter.GetBytes(0x2100u).CopyTo(information, 16);
        BitConverter.GetBytes(bytes).CopyTo(information, 112);
        if (!SetInformationJobObject(job, 9, information, information.Length)) throw new Win32Exception();
        return job;
    }
    public static void Add(IntPtr job, IntPtr process) { if (!AssignProcessToJobObject(job, process)) throw new Win32Exception(); }
}
'@

$failed = 0
function Test-One([string]$name, [string[]]$arguments, [long]$memory = 0) {
    $start = [Diagnostics.ProcessStartInfo]::new($App)
    $start.UseShellExecute = $false
    foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
    $start.Environment['KS_MOTIF_CACHE'] = Join-Path $work 'motif'
    $job = if ($memory) { [MemoryLimitedJob]::Create($memory) } else { [IntPtr]::Zero }
    try {
        $process = [Diagnostics.Process]::Start($start)
        if ($memory) { [MemoryLimitedJob]::Add($job, $process.Handle) }
        $ended = $process.WaitForExit(180000)
        if (-not $ended) { $process.Kill() }
        $ok = $ended -and $process.ExitCode -eq 0
    } finally { if ($memory) { [void][MemoryLimitedJob]::CloseHandle($job) } }
    "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $name$(if (-not $ended) { ' (no end after 3 minutes)' })"
    if (-not $ok) { $script:failed++ }
}

Test-One 'QR codes in the album' '--selftest-qr', (Join-Path $work 'qr'), $picture
Test-One 'QR codes in the window' '--selftest-qr-ui', (Join-Path $work 'qr-ui'), $picture
foreach ($format in 'png', 'jpg', 'tif') {
    Test-One "oversized $format pictures in the album" '--selftest-album-image-admission', (Join-Path $work "admission-$format"), $format -memory 512MB
}
Test-One "Trash Polka's pictures drawn ahead" '--selftest-theme-motif', (Join-Path $work 'theme-motif'), 'prewarm'

if ($failed) { throw "$failed self-tests failed. Their reports are in $work." }
'PASS'
