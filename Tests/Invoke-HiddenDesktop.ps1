# Runs one test program on a Windows desktop of its own that is never shown, so nothing it draws can reach the screen. The tests
# that make KillerShot's Application (QuietApp.cs) refuse to run anywhere else.
#
#   .\Tests\Invoke-HiddenDesktop.ps1 -Exe <path> -Arguments '"<KillerShot.dll>" "<new folder for settings>"' -TimeoutSeconds 300
#
# Prints the run's output when it ends and exits with the run's exit code, or 1 when it runs past the timeout.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Arguments = '',
    [int]$TimeoutSeconds = 300
)

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class KillerShotHiddenDesktop {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  public struct STARTUPINFO { public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
    public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2;
    public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
  [StructLayout(LayoutKind.Sequential)]
  public struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  public static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr sa);
  [DllImport("user32.dll", SetLastError = true)] public static extern bool CloseDesktop(IntPtr desk);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  public static extern bool CreateProcessW(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
  [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
  [DllImport("kernel32.dll")] public static extern bool GetExitCodeProcess(IntPtr h, out uint code);
  [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
}
"@

$Exe = (Resolve-Path -LiteralPath $Exe).Path
$run = [guid]::NewGuid().ToString('N')
$log = Join-Path ([IO.Path]::GetTempPath()) "KillerShot-hidden-$run.log"
$name = "KillerShotTests$($run.Substring(0, 8))"
$desk = [KillerShotHiddenDesktop]::CreateDesktopW($name, [IntPtr]::Zero, [IntPtr]::Zero, 0, 0x10000000, [IntPtr]::Zero)   # GENERIC_ALL
if ($desk -eq [IntPtr]::Zero) { Write-Host "No hidden desktop: $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"; exit 1 }
$code = 1
try {
    $si = New-Object KillerShotHiddenDesktop+STARTUPINFO
    $si.cb = [Runtime.InteropServices.Marshal]::SizeOf($si)
    $si.lpDesktop = $name
    $made = New-Object KillerShotHiddenDesktop+PROCESS_INFORMATION
    $cmd = Join-Path $env:SystemRoot 'System32\cmd.exe'
    # cmd writes the output to the log. CREATE_NO_WINDOW keeps it from opening a console.
    $line = "`"$cmd`" /c `"`"$Exe`" $Arguments > `"$log`" 2>&1`""
    if (-not [KillerShotHiddenDesktop]::CreateProcessW($cmd, $line, [IntPtr]::Zero, [IntPtr]::Zero, $false, 0x08000000, [IntPtr]::Zero, (Get-Location).Path, [ref]$si, [ref]$made)) {
        Write-Host "The run didn't start: $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"
        exit 1
    }
    try {
        if ([KillerShotHiddenDesktop]::WaitForSingleObject($made.hProcess, [uint32]($TimeoutSeconds * 1000)) -ne 0) {
            & taskkill.exe /PID $made.dwProcessId /T /F | Out-Null   # cmd and the test under it
            [KillerShotHiddenDesktop]::WaitForSingleObject($made.hProcess, 5000) | Out-Null
            Start-Sleep -Milliseconds 500   # until the test has let go of the log too
            Write-Host "TIMEOUT after $TimeoutSeconds seconds"
        }
        else {
            [uint32]$exit = 0
            [KillerShotHiddenDesktop]::GetExitCodeProcess($made.hProcess, [ref]$exit) | Out-Null
            $code = [int]$exit
        }
    }
    finally {
        [KillerShotHiddenDesktop]::CloseHandle($made.hProcess) | Out-Null
        [KillerShotHiddenDesktop]::CloseHandle($made.hThread) | Out-Null
    }
}
finally {
    [KillerShotHiddenDesktop]::CloseDesktop($desk) | Out-Null
    if (Test-Path -LiteralPath $log) {
        Get-Content -LiteralPath $log
        Remove-Item -LiteralPath $log -Force
    }
}
exit $code
