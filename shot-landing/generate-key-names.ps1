# Writes key-names.js: what stands on the keys of the website's keyboard map, in every language. The words are the app's own, from
# the tables KsFixed (Shell\ShortcutsOverlay.cs) and KsShort (Shell\ShortcutNames.cs) and from Strings\*.xaml. -Check only says
# whether the file is current.
param(
    [string]$Output = (Join-Path $PSScriptRoot 'key-names.js'),
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$app = Split-Path $PSScriptRoot -Parent
function Get-Table([string]$file, [string]$name, [string]$open, [string]$close) {
    $source = [IO.File]::ReadAllText((Join-Path $app "Shell\$file"))
    $body = [regex]::Match($source, "$name\s*=[^\[{]*\$open(?<body>[\s\S]*?)\n\s*\$close;").Groups['body'].Value
    if (!$body) { throw "Table not found: $name" }
    return $body
}

# The first of two is the one for Windows.
$short = @{}
foreach ($match in [regex]::Matches((Get-Table 'ShortcutNames.cs' 'KsShort' '{' '}'), '\["(?<label>[^"]+)"\]\s*=\s*"(?<name>[^"]+)"')) {
    if (!$short.ContainsKey($match.Groups['label'].Value)) { $short[$match.Groups['label'].Value] = $match.Groups['name'].Value }
}

# Each layer's keys, with the strings that name what they do. A key can do two things.
$keys = [ordered]@{ base = [ordered]@{}; ctrl = [ordered]@{}; alt = [ordered]@{}; shift = [ordered]@{}; ctrlshift = [ordered]@{}; altshift = [ordered]@{}; ctrlalt = [ordered]@{} }
$used = [ordered]@{}
function Add-Key([string]$layer, [string]$id, [string]$label) {
    $name = if ($short.ContainsKey("$label $id")) { $short["$label $id"] } elseif ($short.ContainsKey($label)) { $short[$label] } else { $label }
    if (@($keys[$layer][$id]) -notcontains $name) { $keys[$layer][$id] = @(@($keys[$layer][$id]) + $name | Where-Object { $_ }) }
    $used[$name] = [ordered]@{}
}
$binding = 'new\((?:"(?<keys>[^"]+)"|RailSizes\.Keys),\s*"(?<label>\w+)",\s*KsCat\.\w+,\s*(?<ctrl>true|false)(?<caps>(?:,\s*"[^"]+")*)\)'
foreach ($match in [regex]::Matches((Get-Table 'ShortcutsOverlay.cs' 'KsFixed' '[' ']'), $binding)) {
    $text = if ($match.Groups['keys'].Success) { $match.Groups['keys'].Value } else { 'Alt+Shift+' }
    $layer = if ($text.StartsWith('Ctrl+Shift+')) { 'ctrlshift' } elseif ($text.StartsWith('Ctrl+Alt+')) { 'ctrlalt' } elseif ($text.StartsWith('Alt+Shift+')) { 'altshift' }
        elseif ($text.StartsWith('Alt+')) { 'alt' } elseif ($text.StartsWith('Shift+')) { 'shift' } elseif ($match.Groups['ctrl'].Value -eq 'true') { 'ctrl' } else { 'base' }
    foreach ($cap in [regex]::Matches($match.Groups['caps'].Value, '"([^"]+)"')) { Add-Key $layer $cap.Groups[1].Value $match.Groups['label'].Value }
}
# The shortcuts that work anywhere, on the keys they have until somebody changes them in Capture settings.
Add-Key 'base' 'PrtSc' 'Str_Mode_Region'
Add-Key 'alt' 'PrtSc' 'Str_KS_CaptureWindow'
Add-Key 'ctrl' 'PrtSc' 'Str_KS_CaptureMonitor'
Add-Key 'shift' 'PrtSc' 'Str_KS_CaptureAll'
Add-Key 'ctrlshift' 'PrtSc' 'Str_KS_Record'
Add-Key 'base' 'Pause' 'Str_KS_ScenePicture'
# With Shift these go further, 10 px or to the front or back. The app has that in the sentences of the plain keys.
foreach ($id in 'Left', 'Right', 'Up', 'Down') { Add-Key 'shift' $id 'Str_KS_Nudge' }
foreach ($id in 'LBr', 'RBr') { Add-Key 'ctrlshift' $id 'Str_KS_Layer' }

$files = @(Get-ChildItem -LiteralPath (Join-Path $app 'Strings') -Filter *.xaml | Sort-Object Name)
foreach ($file in $files) {
    $locale = $file.BaseName
    $language = if ($locale -eq 'zh-TW') { 'zh-Hant' } elseif ($locale -eq 'zh-CN') { 'zh-Hans' } else { $locale.Split('-')[0] }
    [xml]$resources = [IO.File]::ReadAllText($file.FullName)
    $strings = @{}
    foreach ($node in $resources.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne 'Element') { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $strings[$key] = $node.InnerText }
    }
    foreach ($name in $used.Keys) {
        $words = if ($name.StartsWith('Str_')) { $strings[$name] } else { $name }
        if (!$words) { throw "Missing in ${locale}: $name" }
        $used[$name][$language] = $words.TrimEnd('.', [char]0x2026, ' ')
    }
}

$count = ($keys.Values | ForEach-Object { $_.Count } | Measure-Object -Sum).Sum
if ($count -lt 120 -or $files.Count -lt 30) { throw "Only $count keys in $($files.Count) languages" }
$content = "/* Made by generate-key-names.ps1 from the app's shortcut table and Strings. */`nwindow.KEY_NAMES=" + ([ordered]@{ keys = $keys; names = $used } | ConvertTo-Json -Depth 6 -Compress) + ";`n"
if ($Check) {
    if (!(Test-Path -LiteralPath $Output) -or [IO.File]::ReadAllText($Output).Replace("`r", '') -cne $content) { throw 'The key names are stale. Run generate-key-names.ps1' }
    Write-Host "The key names are current ($count keys, $($files.Count) languages)"
} else {
    [IO.File]::WriteAllText($Output, $content, [Text.UTF8Encoding]::new($false))
    Write-Host "Wrote $count keys in $($files.Count) languages"
}
