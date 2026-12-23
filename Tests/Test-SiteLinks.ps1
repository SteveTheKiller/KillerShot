param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# Every killershot.net page the app, its packages and the README link to exists in shot-landing, and so does
# the section after the #. Reads source only, so it needs no network.
$ErrorActionPreference = 'Stop'
$site = Join-Path $Root 'shot-landing'
$failures = [System.Collections.Generic.List[string]]::new()
$count = 0
# Test files hold made-up addresses, and store/ holds release files rather than pages.
$files = & git -C $Root ls-files -- '*.xaml' '*.cs' '*.md' '*.sh' '*.nuspec' '*.desktop' '*.xml' ':!Tests' ':!shot-landing' ':!Shell/SelfTest*'
if ($LASTEXITCODE) { throw 'git ls-files failed' }
foreach ($file in $files) {
    $text = [System.IO.File]::ReadAllText((Join-Path $Root $file))
    foreach ($match in [regex]::Matches($text, 'https?://(?:www\.)?killershot\.net(?<page>/[\w./-]*)?(?:\?[^\s"''<>)#]*)?(?:#(?<part>[\w-]+))?')) {
        if ($match.Groups['page'].Value -like '/store/*') { continue }
        $count++
        $page = $match.Groups['page'].Value.Trim('/').TrimEnd('.')
        if (-not $page) { $page = 'index.html' }
        $path = Join-Path $site $page
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $failures.Add("$file links to $($match.Value), and shot-landing has no $page"); continue }
        $part = $match.Groups['part'].Value
        if ($part -and [System.IO.File]::ReadAllText($path) -cnotmatch "\sid=[""']$([regex]::Escape($part))[""']") {
            $failures.Add("$file links to $($match.Value), and $page has no section named $part")
        }
    }
}
if ($count -eq 0) { $failures.Add('No killershot.net link was found, so nothing was checked') }
# The link beside the shortcut list opens the shortcuts on the help page.
$window = [System.IO.File]::ReadAllText((Join-Path $Root 'Shell\MainWindow.xaml'))
if ($window -notmatch 'NavigateUri="https://killershot\.net/help\.html#shortcuts"[^>]*><Run Text="\{DynamicResource Str_KS_OnlineHelp\}"') {
    $failures.Add('The online shortcuts link does not open help.html#shortcuts')
}
if ($failures.Count) { throw ($failures -join "`n") }
"PASS: $count killershot.net links lead to a page and section that exist"
