#Requires -Version 5.1
<#
.SYNOPSIS
    KillerShot release script: check, build, sign, verify, bundle source, and publish.
.DESCRIPTION
    1. Preflight: version, CHANGELOG date, ReleaseDate, translations, package vulnerabilities, and a
       clean default branch that matches origin.
    2. Publishes and signs KillerShot.PrintScreen.exe, the helper that catches Print Screen over
       windows run as administrator (PrintScreenHelper/), then publishes KillerShot.exe, which
       carries that signed helper inside, as one framework-dependent win-x64 file
       (Properties\PublishProfiles\PortableSingleFile.pubxml). The same file is the download, the
       portable copy and the installer: the footer's PORTABLE badge installs it per user, and
       "KillerShot.exe /silent" installs it machine-wide with admin rights or per user without.
       The silent install refuses any build without a valid Authenticode signature.
    3. Signs it, retrying the timestamp across three TSA endpoints, and runs
       "signtool verify /pa /v" as a post-sign gate.
    4. Builds the GPLv3 source archive from the exact tagged commit.
    5. Writes SHA256SUMS.txt, extracts release notes from the CHANGELOG, tags, and creates the
       GitHub release.

    6. After the GitHub release exists, writes the version, release date, size and SHA-256 into
       the landing site (shot-landing) and commits and pushes it. A dry run checks that every
       one of those facts can still be found in the site's markup, without writing anything.

    It also builds and signs KillerShot-Store.exe, the same app with the .NET runtime inside, and
    attaches it to the release for the Microsoft Store's package URL
    (killershot.net/store/<version>/KillerShot-Store.exe), then submits it to Microsoft Store.
    WinGet and Chocolatey publish from their GitHub workflows when the release appears.

    The self-tests need an interactive desktop and are not run here. Run the full suite on the
    release candidate first.

.PARAMETER CertThumbprint
    Preferred. SHA1 thumbprint of the code-signing certificate (40 hex chars, no spaces).
.PARAMETER CertName
    Fallback. CN (Subject) of the certificate in the Windows cert store.
.PARAMETER SkipSign
    Skip signing for local test builds. Only allowed with -DryRun.
.PARAMETER DryRun
    Build and validate without tagging or publishing.

.EXAMPLE
    .\release.ps1 -DryRun -SkipSign
.EXAMPLE
    .\release.ps1 -CertThumbprint "AABBCC..."
#>
param(
    [string]$CertThumbprint = "",
    [string]$CertName       = "Open Source Developer Stephen Riley",
    [switch]$SkipSign,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($SkipSign -and -not $DryRun) {
    throw "-SkipSign is only allowed with -DryRun. Unsigned builds cannot be published."
}

$proj       = Join-Path $PSScriptRoot "KillerShot.csproj"
$publishDir = Join-Path $PSScriptRoot "bin\Release\publish\single-file-win-x64"
$releaseDir = Join-Path $PSScriptRoot "bin\Release\release"
$exe        = Join-Path $releaseDir "KillerShot.exe"
$licenseOut = Join-Path $releaseDir "LICENSE.txt"

$tsaList = @(
    "http://timestamp.digicert.com",
    "http://timestamp.sectigo.com",
    "http://ts.ssl.com"
)

# origin/HEAD can go stale, so a candidate is only accepted if it still exists on the remote.
function Get-DefaultBranch {
    $remoteHeads = @(git ls-remote --heads origin 2>$null) |
        ForEach-Object { ($_ -split '\s+')[-1] -replace '^refs/heads/', '' }
    if (-not $remoteHeads) { return $null }
    $candidates = @()
    $originHead = git symbolic-ref --quiet refs/remotes/origin/HEAD 2>$null
    if ($originHead) { $candidates += (($originHead -replace '^refs/remotes/origin/', '').Trim()) }
    foreach ($c in @('main', 'master')) { if ($candidates -notcontains $c) { $candidates += $c } }
    foreach ($c in $candidates) { if ($c -and $remoteHeads -contains $c) { return $c } }
    return $null
}

function Assert-CleanSyncedBranch {
    $defaultBranch = Get-DefaultBranch
    if (-not $defaultBranch) { throw "Could not determine the default branch from origin" }
    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    if ($branch -ne $defaultBranch) { throw "On branch '$branch', expected $defaultBranch" }
    $dirty = git status --porcelain
    if ($dirty) { throw "Working tree is not clean. Commit your changes first:`n$($dirty -join "`n")" }
    git fetch origin $defaultBranch --quiet
    if ($LASTEXITCODE -ne 0) { throw "Could not fetch origin/$defaultBranch" }
    if ((git rev-parse HEAD).Trim() -ne (git rev-parse "refs/remotes/origin/$defaultBranch").Trim()) {
        throw "Local $defaultBranch and origin/$defaultBranch differ. Push or pull first."
    }
    return $defaultBranch
}

function Read-StringMap([string]$Path) {
    [xml]$document = Get-Content -Path $Path -Raw -Encoding UTF8
    $map = @{}
    foreach ($node in $document.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $map[$key] = [string]$node.InnerText }
    }
    return $map
}

# Landing-page find/replace that refuses to silently do nothing, as in the KillerNotes script. A
# plain -replace whose pattern no longer matches leaves the text untouched, the page then reads as
# already current, and the release ships with a stale fact on the site. Changed markup stops the
# release instead.
function Edit-SiteFact {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [Parameter(Mandatory)][string]$Pattern,
        [Parameter(Mandatory)][AllowEmptyString()][string]$Replacement,
        [Parameter(Mandatory)][string]$What
    )
    if ($Text -notmatch $Pattern) {
        throw "Landing page: could not find $What. The markup changed; update the pattern in release.ps1 (Update-LandingFacts)."
    }
    return ($Text -replace $Pattern, $Replacement)
}

# The release facts on shot-landing: index.html's hero block (version, released date), its
# checksums dialog and the verEgg footer version on every page. -CheckOnly runs every edit in memory and
# writes nothing, so a dry run finds changed markup before a real release does. Returns the
# pages whose text changed. ReadAllText/WriteAllText keep the files BOM-less UTF-8.
function Update-LandingFacts {
    param(
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$ReleaseDate,
        [Parameter(Mandatory)][string]$ExePath,
        [Parameter(Mandatory)][string]$StoreExePath,
        [Parameter(Mandatory)][string]$SourceZipPath,
        [string[]]$LinuxPaths = @(),
        [switch]$CheckOnly,
        [string]$SiteDir = ''
    )
    $siteDir = if ($SiteDir) { $SiteDir } else { Join-Path $PSScriptRoot 'shot-landing' }
    # The checksums dialog lists every download. The block between its two markers is rewritten
    # whole, so a file added or dropped here never leaves a stale row behind. Hashes are lowercase.
    $sumRow = {
        param([string]$Path, [string]$Label)
        $h  = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
        $mb = [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:N2} MB', (Get-Item -LiteralPath $Path).Length / 1MB)
        '<div class="sum"><span class="sum-file">' + [IO.Path]::GetFileName($Path) + '</span><span class="sum-meta">' + $Label + ', ' + $mb +
            '</span><span class="v hash">' + $h.Substring(0, 32) + '<br>' + $h.Substring(32, 32) + '</span></div>'
    }
    $sumRows = @(
        (& $sumRow $ExePath 'Windows 10/11 x64'),
        (& $sumRow $StoreExePath 'Windows 10/11 x64, Store installer')
    ) + @(foreach ($p in $LinuxPaths) {
        $label = if ($p.EndsWith('.deb')) { 'Debian, Ubuntu x64' } elseif ($p.EndsWith('.rpm')) { 'Fedora, openSUSE Leap 16, Tumbleweed x64' } elseif ($p.EndsWith('.AppImage')) { 'Any Linux x64, no install' } else { 'Any Linux x64' }
        & $sumRow $p $label
    }) + @(
        (& $sumRow $SourceZipPath 'Source code')
    ) -join "`n"
    $changed = New-Object System.Collections.Generic.List[string]

    $indexPath = Join-Path $siteDir 'index.html'
    $indexRaw  = [IO.File]::ReadAllText($indexPath)
    $indexNew  = Edit-SiteFact $indexRaw '(data-i18n="ui_version">version</span>&nbsp;<span class="v">)KillerShot v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "KillerShot v$Version") 'the hero version'
    $indexNew  = Edit-SiteFact $indexNew '(data-i18n="ui_released">released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}' ('${1}' + $ReleaseDate) 'the hero released date'
    $indexNew  = Edit-SiteFact $indexNew '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)' ('${1}' + $sumRows.Replace('$', '$$') + '${2}') 'the checksums list'
    $indexNew  = Edit-SiteFact $indexNew '(<p class="sums-ver">)KillerShot v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "KillerShot v$Version") 'the checksums version'
    if ($indexNew -ne $indexRaw) {
        if (-not $CheckOnly) { [IO.File]::WriteAllText($indexPath, $indexNew) }
        $changed.Add('index.html')
    }
    foreach ($page in 'index.html', 'about.html', 'help.html', 'technical.html', 'mcp.html') {
        $path = Join-Path $siteDir $page
        $text = if ($page -eq 'index.html' -and -not $CheckOnly) { [IO.File]::ReadAllText($path) } elseif ($page -eq 'index.html') { $indexNew } else { [IO.File]::ReadAllText($path) }
        $new  = Edit-SiteFact $text '(id="verEgg"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "v$Version") "the verEgg footer version in $page"
        if ($new -ne $text) {
            if (-not $CheckOnly) { [IO.File]::WriteAllText($path, $new) }
            if (-not $changed.Contains($page)) { $changed.Add($page) }
        }
    }
    Write-Host "    shot-landing: KillerShot v$Version, released $ReleaseDate, checksums for $(Split-Path $ExePath -Leaf), $(Split-Path $StoreExePath -Leaf), $(Split-Path $SourceZipPath -Leaf)"
    return ,$changed
}

# --- 1. Release metadata preflight ---
Write-Host "`n==> Release metadata preflight..." -ForegroundColor Cyan
$csprojRaw = Get-Content -Path $proj -Raw
if ($csprojRaw -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { throw "No <Version>x.y.z</Version> in KillerShot.csproj" }
$Version = $Matches[1]
$Tag = "v$Version"
$expectedFileVersion = "$Version.0"
foreach ($field in 'AssemblyVersion', 'FileVersion') {
    if ($csprojRaw -notmatch "<$field>([0-9.]+)</$field>") { throw "No <$field> in KillerShot.csproj" }
    if ($Matches[1] -ne $expectedFileVersion) { throw "KillerShot.csproj <$field> is $($Matches[1]), expected $expectedFileVersion" }
}
# The command line project carries its own version fields; keep them in step with the app.
$cliRaw = Get-Content -Path (Join-Path $PSScriptRoot 'KillerShot.Cli\KillerShot.Cli.csproj') -Raw
foreach ($pair in @(@('Version', $Version), @('AssemblyVersion', $expectedFileVersion), @('FileVersion', $expectedFileVersion))) {
    $field, $want = $pair
    if ($cliRaw -notmatch "<$field>([0-9.]+)</$field>") { throw "No <$field> in KillerShot.Cli.csproj" }
    if ($Matches[1] -ne $want) { throw "KillerShot.Cli.csproj <$field> is $($Matches[1]), expected $want" }
}
Write-Host "    Version: $Version (tag $Tag)"

$changelog = Get-Content -Path (Join-Path $PSScriptRoot 'CHANGELOG.md') -Raw
if ($changelog -notmatch [regex]::Escape("## [$Version]")) { throw "CHANGELOG.md has no [$Version] section" }
if ($changelog -match ('(?im)^## \[' + [regex]::Escape($Version) + '\] - Unreleased\s*$')) {
    throw "CHANGELOG.md section [$Version] is still marked Unreleased"
}
# The About card shows <ReleaseDate> beside the version; it must equal the CHANGELOG date.
if ($csprojRaw -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') {
    throw "No <ReleaseDate>yyyy-MM-dd</ReleaseDate> in KillerShot.csproj"
}
$releaseDate = $Matches[1]
if ($changelog -notmatch ('## \[' + [regex]::Escape($Version) + '\] - ([0-9]{4}-[0-9]{2}-[0-9]{2})')) {
    throw "CHANGELOG.md section [$Version] has no yyyy-MM-dd date"
}
if ($releaseDate -ne $Matches[1]) {
    throw "csproj <ReleaseDate> is $releaseDate but CHANGELOG [$Version] is dated $($Matches[1])."
}
Write-Host "    Release date: $releaseDate"

$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8K4LFXRB8PHX'; PackageUrl = "https://killershot.net/store/$Version/KillerShot-Store.exe" }

# --- 2. Git preflight ---
Write-Host "`n==> Git preflight..." -ForegroundColor Cyan
Push-Location $PSScriptRoot
try {
    $defaultBranch = Assert-CleanSyncedBranch
    if (git tag --list $Tag) { throw "Tag $Tag already exists" }
    if (git ls-remote --tags origin $Tag) { throw "Tag $Tag already exists on origin" }
    $releaseCommit = (git rev-parse HEAD).Trim()
    Write-Host "    $defaultBranch at $releaseCommit matches origin"
} finally { Pop-Location }

# The package repository is published after the release is public, so its login and signing key are
# checked here, where -DryRun sees them, instead of failing after the tag.
Write-Host "`n==> Package repository preflight..." -ForegroundColor Cyan
try { & (Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Test-PublishReady.ps1') }
catch { throw "packages.killertools.net could not be published: $($_.Exception.Message)" }

# --- 3. SimplySign preflight ---
if (-not $SkipSign) { & $storeScript @storeArgs -PreflightOnly }
if (-not $SkipSign -and -not (Get-Process -Name "SimplySignDesktop" -ErrorAction SilentlyContinue)) {
    Write-Warning "SimplySign Desktop does not appear to be running."
    Write-Host    "    Start it and wait for 'Connected', then press Enter. Ctrl+C aborts."
    $null = Read-Host
}

# --- 4. Translation parity ---
# Every language must carry the English key set with matching placeholders, or string.Format
# throws on a translation that dropped one.
Write-Host "`n==> Checking translations..." -ForegroundColor Cyan
$stringsDir = Join-Path $PSScriptRoot 'Strings'
$english = Read-StringMap (Join-Path $stringsDir 'en-US.xaml')
$localeFiles = @(Get-ChildItem $stringsDir -Filter '*.xaml')
foreach ($localeFile in $localeFiles) {
    if ($localeFile.Name -eq 'en-US.xaml') { continue }
    $localized = Read-StringMap $localeFile.FullName
    $missing = @($english.Keys | Where-Object { -not $localized.ContainsKey($_) })
    $extra   = @($localized.Keys | Where-Object { -not $english.ContainsKey($_) })
    $empty   = @($localized.Keys | Where-Object { [string]::IsNullOrWhiteSpace($localized[$_]) })
    $placeholders = @($english.Keys | Where-Object {
        $localized.ContainsKey($_) -and
        (@([regex]::Matches($english[$_], '\{\d+(?::[^}]*)?\}') | ForEach-Object Value | Sort-Object) -join '|') -ne
        (@([regex]::Matches($localized[$_], '\{\d+(?::[^}]*)?\}') | ForEach-Object Value | Sort-Object) -join '|') })
    if ($missing.Count -or $extra.Count -or $empty.Count -or $placeholders.Count) {
        throw "$($localeFile.Name): missing=$($missing -join ',') extra=$($extra -join ',') empty=$($empty -join ',') placeholders=$($placeholders -join ',')"
    }
}
Write-Host "    Translations OK: $($english.Count) keys across $($localeFiles.Count) languages" -ForegroundColor Green

# --- 5. Punctuation ---
# Family rule: no en or em dashes in shipped text.
$dashHits = @(Get-ChildItem $PSScriptRoot -Recurse -Include *.cs, *.xaml, *.md, *.html -File |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|third_party)\\' } |
    Select-String -Pattern "[–—]")
if ($dashHits.Count) { throw "En or em dashes found:`n$($dashHits | Select-Object -First 10 | Out-String)" }

# --- 6. Vulnerability audit ---
Write-Host "`n==> Auditing package vulnerabilities..." -ForegroundColor Cyan
$auditText = (@(dotnet list $proj package --vulnerable --include-transitive 2>&1) | Out-String).TrimEnd()
if ($LASTEXITCODE -ne 0) { throw "Package vulnerability audit failed to run." }
Write-Host $auditText
if ($auditText -match '(?i)has the following vulnerable packages') { throw "Vulnerable packages were found." }

# Signs one file, retrying the timestamp across the TSA endpoints, then checks the signature and
# that the intended certificate made it. Sets $script:actualCN and $script:actualThumb.
$script:signtool = $null
function Invoke-CodeSign([string]$Path, [string]$Description) {
    if (-not $script:signtool) {
        $kitBase = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
        $script:signtool = Get-ChildItem "$kitBase\*\x64\signtool.exe" -Recurse -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        if (-not $script:signtool) { throw "signtool.exe not found. Install the Windows SDK." }
    }
    $certArgs = if ($CertThumbprint) { @("/sha1", $CertThumbprint) } else { @("/n", $CertName) }

    Write-Host "`n==> Signing $(Split-Path $Path -Leaf)..." -ForegroundColor Cyan
    $signed = $false
    foreach ($tsa in $tsaList) {
        & $script:signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs /d $Description /du "https://killershot.net" /v $Path
        if ($LASTEXITCODE -eq 0) { $signed = $true; break }
        Start-Sleep -Seconds 3
    }
    if (-not $signed) { throw "Signing $(Split-Path $Path -Leaf) failed on all TSA endpoints." }

    & $script:signtool verify /pa /v $Path
    if ($LASTEXITCODE -ne 0) { throw "signtool verify FAILED for $(Split-Path $Path -Leaf). DO NOT RELEASE." }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "Authenticode validation of $(Split-Path $Path -Leaf) failed with status $($signature.Status)."
    }
    $signer = $signature.SignerCertificate
    $script:actualCN = $signer.GetNameInfo([System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
    $script:actualThumb = $signer.Thumbprint
    # /n matches a subject substring, so confirm the certificate that signed is the one intended.
    if ($CertThumbprint -and $script:actualThumb -ne $CertThumbprint.ToUpperInvariant()) { throw "Signed with $($script:actualThumb), expected $CertThumbprint." }
    if (-not $CertThumbprint -and $script:actualCN -ne $CertName) { throw "Signed by '$($script:actualCN)', expected '$CertName'." }
}

# --- 7. Publish ---
# The Print Screen helper first. Windows grants it UI Access (Print Screen over admin windows)
# only with its own valid signature, so it is signed before KillerShot.exe carries it inside.
Write-Host "`n==> Publishing KillerShot.PrintScreen.exe..." -ForegroundColor Cyan
$helperDir = Join-Path $PSScriptRoot "bin\PrintScreenHelper"
$helperExe = Join-Path $helperDir "KillerShot.PrintScreen.exe"
if (Test-Path $helperDir) { Remove-Item $helperDir -Recurse -Force }
dotnet publish (Join-Path $PSScriptRoot "PrintScreenHelper\KillerShot.PrintScreen.csproj") -c Release -o $helperDir `
    "-p:Version=$Version" "-p:FileVersion=$expectedFileVersion" "-p:AssemblyVersion=$expectedFileVersion" --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Publishing the Print Screen helper failed." }
if (-not (Test-Path $helperExe)) { throw "The Print Screen helper was not produced: $helperExe" }
if (-not ([IO.File]::ReadAllText($helperExe) -match 'uiAccess="true"')) { throw "The Print Screen helper lost its UI Access manifest." }
if (-not $SkipSign) { Invoke-CodeSign $helperExe "KillerShot Print Screen helper" }

Write-Host "`n==> Publishing KillerShot.exe..." -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
dotnet publish $proj -p:PublishProfile=PortableSingleFile -p:PrintScreenHelperPrebuilt=true --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
if (-not [IO.Directory]::Exists($releaseDir)) { [void][IO.Directory]::CreateDirectory($releaseDir) }
Copy-Item -LiteralPath (Join-Path $publishDir 'KillerShot.exe') -Destination $exe -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE.txt') -Destination $licenseOut -Force
$thirdPartyLicenses = @(Get-ChildItem (Join-Path $PSScriptRoot 'third_party\sqlcipher') -Filter 'LICENSE-*.txt' |
    ForEach-Object { Copy-Item $_.FullName -Destination $releaseDir -Force; Join-Path $releaseDir $_.Name })
$actual = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion
if ($actual -ne $expectedFileVersion) { throw "KillerShot.exe is file version $actual, expected $expectedFileVersion" }
# A small file means the single-file bundle lost its managed dependencies. Since 1.1.0 dropped
# the 25 MB Windows SDK projection the complete exe is about 7 MB, so the floor is 5 MB.
if ((Get-Item $exe).Length -lt 5MB) { throw "KillerShot.exe is only $('{0:N1}' -f ((Get-Item $exe).Length / 1MB)) MB; the bundle is incomplete." }

# --- 8. Sign ---
if (-not $SkipSign) {
    Invoke-CodeSign $exe "KillerShot"
} else {
    Write-Host "`n  WARNING: -SkipSign is set. KillerShot.exe IS NOT SIGNED. Do not distribute it." -ForegroundColor Red
    $actualCN = "(not signed)"; $actualThumb = "(not signed)"
}

# --- 8b. Microsoft Store package ---
# The Store installs KillerShot-Store.exe, which killershot.net/store/<version>/ serves from this
# release. It is the same app with the .NET runtime inside, so a silent Store install never needs
# the runtime on the PC, and it carries the same signed Print Screen helper.
Write-Host "`n==> Publishing KillerShot-Store.exe..." -ForegroundColor Cyan
$storeDir = Join-Path $PSScriptRoot "bin\Release\publish\store-win-x64"
$storeExe = Join-Path $releaseDir "KillerShot-Store.exe"
if (Test-Path $storeDir) { Remove-Item $storeDir -Recurse -Force }
dotnet publish $proj -p:PublishProfile=PortableSingleFile -p:SelfContained=true -p:EnableCompressionInSingleFile=true `
    -p:PrintScreenHelperPrebuilt=true "-p:PublishDir=$storeDir\" --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Publishing the Store package failed." }
Copy-Item -LiteralPath (Join-Path $storeDir 'KillerShot.exe') -Destination $storeExe -Force
$storeVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($storeExe).FileVersion
if ($storeVersion -ne $expectedFileVersion) { throw "KillerShot-Store.exe is file version $storeVersion, expected $expectedFileVersion" }
# With the runtime inside it is about 65 MB; much less means the runtime did not go in.
if ((Get-Item $storeExe).Length -lt 40MB) { throw "KillerShot-Store.exe is only $('{0:N1}' -f ((Get-Item $storeExe).Length / 1MB)) MB; the runtime is missing." }
if (-not $SkipSign) { Invoke-CodeSign $storeExe "KillerShot" }
$storeOut = (& $storeExe version 2>&1 | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or $storeOut -ne $Version) { throw "KillerShot-Store.exe version answered '$storeOut' (exit $LASTEXITCODE), expected $Version." }

# --- 9. Command line smoke test ---
Write-Host "`n==> Command line smoke test..." -ForegroundColor Cyan
$versionOut = (& $exe version 2>&1 | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw "KillerShot.exe version failed with exit code $LASTEXITCODE." }
Write-Host "    $versionOut" -ForegroundColor Green

# --- 10. GPLv3 source archive from the release commit ---
Push-Location $PSScriptRoot
try {
    $srcZip = Join-Path $releaseDir "KillerShot-$Version-src.zip"
    if (Test-Path $srcZip) { Remove-Item $srcZip -Force }
    git archive --format=zip --prefix="KillerShot-$Version/" -o $srcZip $releaseCommit -- . ':(exclude)shot-landing'
    if ($LASTEXITCODE -ne 0) { throw "git archive failed." }
} finally { Pop-Location }

# --- 10b. Linux packages ---
# Built and checked in WSL from the release commit. The names carry no version, so download links never go stale.
Write-Host "`n==> Building the Linux packages..." -ForegroundColor Cyan
& (Join-Path $PSScriptRoot 'build\package-linux.ps1') -Version $Version -OutputDir $releaseDir
$deb = Join-Path $releaseDir 'KillerShot-linux-amd64.deb'
$rpm = Join-Path $releaseDir 'KillerShot-linux-x86_64.rpm'
$tgz = Join-Path $releaseDir 'KillerShot-linux-x86_64.tar.gz'
$appImage = Join-Path $releaseDir 'KillerShot-x86_64.AppImage'
foreach ($f in $deb, $rpm, $tgz, $appImage) { if (-not (Test-Path -LiteralPath $f)) { throw "Linux package not produced: $f" } }

# --- 11. SHA256SUMS.txt ---
$assets = @($exe, $storeExe, $deb, $rpm, $tgz, $appImage, $licenseOut) + $thirdPartyLicenses + @($srcZip)
$sumsPath = Join-Path $releaseDir "SHA256SUMS.txt"
# A Linux AppImage update takes only a signed list that names the release it is offered, so an older signed list can't
# take an app back a version (KillerUI Linux/Kit/LinuxUpdateRules.cs SignedReleaseIsNewer).
# The rest is the standard "hash  name" form, so sha256sum -c can check a download; it warns about the Version line and passes.
$lines = @("Version  $Version") + @(foreach ($a in $assets) { "$((Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($a))" })
[IO.File]::WriteAllLines($sumsPath, [string[]]$lines, [Text.UTF8Encoding]::new($false))

# Sign SHA256SUMS.txt with the package key, the one that signs packages.killertools.net. A Linux AppImage update takes
# only a binary detached signature with SHA-512 (KillerUI Linux/Kit/ReleaseSignature.cs), so there is no --armor and the
# digest is named. The passphrase is the generic Credential Manager entry KillerTools.PackageSigningPassphrase and reaches
# WSL's gpg on stdin, never on a command line or in the environment. The helpers are copied from KillerPDF's release.ps1.
$packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
function ConvertTo-WslPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}
# A good signature from any key in WSL's keyring is not enough: gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $ErrorActionPreference = 'Continue'    # Windows PowerShell 5.1 would stop on gpg's normal stderr text
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { throw $Failure }
}
if (-not ('KillerTools.PackageSecret' -as [type])) {
    Add-Type -Namespace KillerTools -Name PackageSecret -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
private struct CREDENTIAL
{
    public int Flags; public int Type; public System.IntPtr TargetName; public System.IntPtr Comment;
    public long LastWritten; public int CredentialBlobSize; public System.IntPtr CredentialBlob;
    public int Persist; public int AttributeCount; public System.IntPtr Attributes;
    public System.IntPtr TargetAlias; public System.IntPtr UserName;
}
[System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, int type, int flags, out System.IntPtr credential);
[System.Runtime.InteropServices.DllImport("advapi32.dll")]
private static extern void CredFree(System.IntPtr credential);
public static string Read(string target)
{
    System.IntPtr handle;
    if (!CredReadW(target, 1, 0, out handle)) return null;
    try
    {
        var credential = (CREDENTIAL)System.Runtime.InteropServices.Marshal.PtrToStructure(handle, typeof(CREDENTIAL));
        var bytes = new byte[credential.CredentialBlobSize];
        System.Runtime.InteropServices.Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
        return System.Text.Encoding.Unicode.GetString(bytes);
    }
    finally { CredFree(handle); }
}
'@
}
$sigPath = "$sumsPath.sig"
if ($SkipSign) {
    Remove-Item -LiteralPath $sigPath -ErrorAction SilentlyContinue
    Write-Host "`n==> -SkipSign: SHA256SUMS.txt is not signed with the package key." -ForegroundColor Yellow
} else {
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { throw 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    Remove-Item -LiteralPath $sigPath -ErrorAction SilentlyContinue
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigPath) (ConvertTo-WslPath $sumsPath)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigPath)) { throw 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigPath $sumsPath $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host "`n==> SHA256SUMS.txt signed with the package key: $sigPath" -ForegroundColor Green
}

Write-Host "`n==============================================================" -ForegroundColor Cyan
Write-Host   "  KillerShot $Tag release artifacts in $releaseDir"
$lines | ForEach-Object { Write-Host "  $_" -ForegroundColor Green }
Write-Host   "  Signer     : $actualCN"
Write-Host   "  Thumbprint : $actualThumb"
Write-Host "==============================================================" -ForegroundColor Cyan

# --- 12. Release notes, tag and GitHub release ---
$notes = New-Object System.Collections.Generic.List[string]
$inSection = $false
foreach ($line in (Get-Content -Path (Join-Path $PSScriptRoot 'CHANGELOG.md') -Encoding UTF8)) {
    if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
    if ($inSection -and $line -match '^## \[') { break }
    if ($inSection) { $notes.Add($line) }
}
if ($notes.Count -eq 0) { throw "Could not extract [$Version] notes from CHANGELOG.md" }
$notes.Add('')
$notes.Add('KillerShot.exe runs as a portable copy and installs itself from the PORTABLE badge in the footer, or with "KillerShot.exe /silent" for deployment tools. It needs the .NET 10 Desktop Runtime (x64). The complete GPLv3 source for this release is attached as ' + [IO.Path]::GetFileName($srcZip) + '.')
$notesFile = Join-Path $env:TEMP "KillerShot-$Version-notes.md"
[IO.File]::WriteAllLines($notesFile, $notes, [Text.UTF8Encoding]::new($false))

if ($DryRun) {
    # The landing facts are written only on a real release, after the GitHub release exists. A dry
    # run checks that every one of them can still be found, so changed markup turns up here.
    Write-Host "`n==> Checking the landing page release facts..." -ForegroundColor Cyan
    $null = Update-LandingFacts -Version $Version -ReleaseDate $releaseDate -ExePath $exe -StoreExePath $storeExe -SourceZipPath $srcZip -LinuxPaths @($deb, $rpm, $tgz, $appImage) -CheckOnly
    Write-Host "`n==> DryRun: stopping before tag and release. Notes: $notesFile" -ForegroundColor Yellow
    if (-not $SkipSign) { Write-Host "    SHA256SUMS.txt.sig would be published with the other files." }
    exit 0
}

Push-Location $PSScriptRoot
try {
    $null = Assert-CleanSyncedBranch
    if ((git rev-parse HEAD).Trim() -ne $releaseCommit) { throw "HEAD changed during the build. Rerun the release." }
    git tag -a $Tag -m "KillerShot $Tag"
    if ($LASTEXITCODE -ne 0) { throw "git tag failed" }
    git push origin $Tag
    if ($LASTEXITCODE -ne 0) { throw "Tag push failed" }
    gh release create $Tag @($assets + $sumsPath + $sigPath) --title "KillerShot $Tag" --notes-file $notesFile --verify-tag
    if ($LASTEXITCODE -ne 0) { throw "gh release create failed" }
    gh release view $Tag --json url --jq '.url'

    # The shared Killer Tools package repository. The release is already public, so a failure here
    # is reported with the retry command instead of stopping the Store step.
    Write-Host "`n==> Publishing the Linux packages to packages.killertools.net..." -ForegroundColor Cyan
    $packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Publish-Release.ps1'
    try { & $packageRepo -Repo KillerShot -Tag $Tag -Deb $deb -Rpm $rpm }
    catch {
        Write-Host "WARNING: packages.killertools.net was not updated: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "Retry only this step with: & '$packageRepo' -Repo KillerShot -Tag $Tag -Deb '$deb' -Rpm '$rpm'" -ForegroundColor Yellow
    }

    # The release is already public, so a Store failure is reported with the exact retry command
    # instead of skipping the landing page update below.
    Write-Host "`n==> Submitting $Tag to Microsoft Store..." -ForegroundColor Cyan
    try { & $storeScript @storeArgs }
    catch {
        Write-Host "WARNING: The Microsoft Store submission did not finish: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "Retry only the Store step with: & '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)" -ForegroundColor Yellow
    }

    # --- 13. Landing page release facts ---
    # After the release exists, so the site never announces a version whose download is not up
    # yet. Only shot-landing changes; it is committed and pushed on its own.
    Write-Host "`n==> Updating the landing page release facts..." -ForegroundColor Cyan
    $pages = Update-LandingFacts -Version $Version -ReleaseDate $releaseDate -ExePath $exe -StoreExePath $storeExe -SourceZipPath $srcZip -LinuxPaths @($deb, $rpm, $tgz, $appImage)
    if ($pages.Count) {
        $siteCommitFiles = @($pages | ForEach-Object { Join-Path (Join-Path $PSScriptRoot 'shot-landing') $_ })
        git add -- @siteCommitFiles
        if ($LASTEXITCODE -ne 0) { throw "Landing page staging failed. The release is published; stage shot-landing by hand." }
        git commit --only @siteCommitFiles -m "v${Version} - docs: update landing release facts" --quiet
        if ($LASTEXITCODE -ne 0) { throw "Landing page commit failed. The release is published; commit shot-landing by hand." }
        git push origin $defaultBranch --quiet
        if ($LASTEXITCODE -ne 0) { throw "Landing page push failed. The release is published; push $defaultBranch by hand." }
        Write-Host "    shot-landing updated to $Tag and pushed: $($pages -join ', ')" -ForegroundColor Green
    } else {
        Write-Host '    shot-landing already current'
    }
} finally { Pop-Location }
