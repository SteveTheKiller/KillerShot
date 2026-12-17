# package-linux.ps1 - builds KillerShot's Linux packages in WSL and checks them.
# release.ps1 calls it; run it alone to try the Linux step without a release.
#
#   .\build\package-linux.ps1 -Version 2.0.0 -OutputDir bin\Release\publish\release
#
# It packs the committed tree (git archive HEAD) into a folder in the WSL home and builds there, so nothing is
# written into this checkout and the package is built from exactly what gets tagged. The one exception is
# third_party/sqlcipher/libe_sqlcipher.so, the Linux SQLCipher engine Steve copies in by hand: it is taken from
# this checkout whether or not it is committed, and the build stops without it.
# WSL needs the .NET 10 SDK, clang, binutils, python3, dpkg-deb, rpmbuild, rpm2cpio and cpio.
# The results are KillerShot-linux-amd64.deb, KillerShot-linux-x86_64.rpm and KillerShot-linux-x86_64.tar.gz.
# The names carry no version, so links to releases/latest/download/<name> never go stale.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputDir
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
# Built name in WSL -> release asset name.
$assets = [ordered]@{
    "killershot_${Version}_amd64.deb"         = 'KillerShot-linux-amd64.deb'
    "killershot-$Version-1.x86_64.rpm"        = 'KillerShot-linux-x86_64.rpm'
    "killershot-$Version-linux-x86_64.tar.gz" = 'KillerShot-linux-x86_64.tar.gz'
}

function Fail([string]$Message) { throw "Linux package: $Message" }

if (-not (Get-Command wsl -ErrorAction SilentlyContinue)) { Fail 'WSL is not installed.' }
$missing = wsl -e bash -lc 'for t in clang objdump python3 dpkg-deb rpmbuild rpm2cpio cpio; do command -v $t >/dev/null || echo $t; done; [ -x "$(command -v dotnet || echo ~/.dotnet/dotnet)" ] || echo dotnet' 2>$null
if ($LASTEXITCODE -ne 0) { Fail 'WSL did not start.' }
$missing = @($missing | Where-Object { $_ })
if ($missing.Count) { Fail "WSL is missing $($missing -join ', '). Install them in WSL first." }

$linuxProject = [System.IO.File]::ReadAllText((Join-Path $repo 'Linux\KillerShot.Linux.csproj'))
if ($linuxProject -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'Linux\KillerShot.Linux.csproj has no <Version>.' }
if ($Matches[1] -ne $Version) { Fail "Linux\KillerShot.Linux.csproj says $($Matches[1]), but the release is $Version." }
$sqlcipher = Join-Path $repo 'third_party\sqlcipher\libe_sqlcipher.so'
if (-not (Test-Path -LiteralPath $sqlcipher -PathType Leaf)) { Fail 'third_party\sqlcipher\libe_sqlcipher.so is missing. Copy the Linux SQLCipher build in first.' }

$archive = Join-Path $env:TEMP "killershot-$Version-linux-src.tar"
Push-Location $repo
try {
    git archive --format=tar -o $archive HEAD
    if ($LASTEXITCODE -ne 0) { Fail 'git archive failed.' }
} finally { Pop-Location }

$archiveWsl = (wsl -e wslpath -a ($archive -replace '\\', '/')).Trim()
$sqlcipherWsl = (wsl -e wslpath -a ($sqlcipher -replace '\\', '/')).Trim()
$work = "~/killershot-release-$Version"
$script = @"
set -euo pipefail
rm -rf $work && mkdir -p $work/src $work/out
tar -xf '$archiveWsl' -C $work/src
install -D -m 644 '$sqlcipherWsl' $work/src/third_party/sqlcipher/libe_sqlcipher.so
bash $work/src/Linux/Package/build-packages.sh $work/out < /dev/null
bash $work/src/Linux/Package/test-packages.sh $work/out $Version < /dev/null
"@
# The steps run from a script file, not from stdin: piped into a WSL attached to the console, dotnet
# reads the lines after it.
$scriptFile = Join-Path $env:TEMP "killershot-$Version-linux-build.sh"
[System.IO.File]::WriteAllText($scriptFile, ($script -replace "`r", ''))
$scriptWsl = (wsl -e wslpath -a ($scriptFile -replace '\\', '/')).Trim()
try {
    Write-Host "Building the Linux packages in WSL"
    wsl -e bash -l $scriptWsl
    if ($LASTEXITCODE -ne 0) { Fail 'build-packages.sh or test-packages.sh failed. Their output is above.' }

    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
    foreach ($name in $assets.Keys) {
        $outWin = (wsl -e bash -lc "wslpath -w $work/out/$name").Trim()
        if (-not (Test-Path $outWin)) { Fail "the built package was not found at $outWin." }
        $target = Join-Path $OutputDir $assets[$name]
        Copy-Item $outWin $target -Force
        if ((Get-FileHash $outWin).Hash -ne (Get-FileHash $target).Hash) { Fail "the copied $($assets[$name]) does not match the built one." }
        Write-Host "Linux package: $target ($('{0:N2} MB' -f ((Get-Item $target).Length / 1MB)))"
    }
} finally {
    Remove-Item $archive, $scriptFile -Force -ErrorAction SilentlyContinue
    wsl -e bash -lc "rm -rf $work" 2>$null
}
