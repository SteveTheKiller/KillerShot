# Windows 10 doesn't come with Segoe Fluent Icons. Whatever asks for it has to name Segoe MDL2 Assets after it, or its icons
# are empty boxes there. Lists every place that doesn't. Reads the source only and opens no window.
param([string]$Root = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$folders = 'Shell', 'Controls', 'Files', 'Scenes', 'Services', 'Themes' | ForEach-Object { Join-Path $Root $_ } | Where-Object { Test-Path -LiteralPath $_ }
$files = @(Get-ChildItem -LiteralPath $folders -Recurse -File -Include *.cs, *.xaml) + @(Get-ChildItem -Path (Join-Path $Root '*') -File -Include *.cs, *.xaml)
if ($files.Count -lt 100) { throw "Only $($files.Count) source files under $Root." }
$asked = $files | Select-String -Pattern '["''>]\s*Segoe Fluent Icons([^"''<]*)'
$alone = $asked | Where-Object { $_.Matches[0].Groups[1].Value -notmatch '^\s*,\s*Segoe MDL2 Assets' }
if ($alone) { throw "Icons that Windows 10 can't draw: $(($alone | ForEach-Object { "$($_.Filename):$($_.LineNumber)" }) -join ', ')" }
"Icons have a font on Windows 10 too: $(@($asked).Count) places name both, in $($files.Count) files."
