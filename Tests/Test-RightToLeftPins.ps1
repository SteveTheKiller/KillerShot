param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# Arabic, Hebrew, Persian and Urdu turn the interface around (Services/LayoutDirection.cs), while
# what the user captured keeps the way it really looks. This checks the source for the startup
# wiring, the content hosts pinned left to right, the path fields that stay left to right, and the
# four right-to-left strings files. The pixel checks live in Tests/RightToLeft. Reads files only.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Xml.Linq
$failures = 0
function Check([string]$What, [bool]$Ok) {
    if ($Ok) { Write-Host "PASS: $What" } else { Write-Host "FAIL: $What" -ForegroundColor Red; $script:failures++ }
}
function Read([string]$Path) { [IO.File]::ReadAllText((Join-Path $Root $Path)) }

$x = [System.Xml.Linq.XNamespace]'http://schemas.microsoft.com/winfx/2006/xaml'
function Pinned([string]$File, [string]$Name) {
    $doc = [System.Xml.Linq.XDocument]::Load((Join-Path $Root $File))
    $element = $doc.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $Name } | Select-Object -First 1
    if ($null -eq $element) { return $false }
    $direction = $element.Attribute('FlowDirection')
    return $null -ne $direction -and $direction.Value -eq 'LeftToRight'
}

# Windows on load, and menus and tooltips as they open.
$app = Read 'App.xaml.cs'
Check 'Startup installs the language direction' ($app.Contains('Services.LayoutDirection.Install();'))

# The capture, its marks and the zoomed scroll position keep their real orientation.
Check 'The editor scroll area stays left to right' (Pinned 'Shell\MainWindow.xaml' 'EditorScroll')
Check 'The editor canvas pins itself left to right' ((Read 'Editor\EditorCanvas.cs') -match 'FlowDirection = FlowDirection\.LeftToRight;')
# The carousel is a perspective scene whose cards, captions and drag direction are drawn in place.
Check 'The carousel stays left to right' ((Read 'Controls\CoverFlow.cs') -match 'FlowDirection = FlowDirection\.LeftToRight;')
# The selection overlay shows the frozen desktop; mirrored, the user would pick from a flipped screen.
Check 'The region overlay content stays left to right' ((Read 'Shell\RegionSelector.cs') -match 'root\.FlowDirection = FlowDirection\.LeftToRight;')
# The print preview shows the sheet the printer gets, margins and all.
Check 'The print preview sheet stays left to right' ((Read 'Controls\PrintPreviewWindow.cs') -match '_preview\.FlowDirection = FlowDirection\.LeftToRight;')

# Paths read left to right in every language, as File Explorer's address bar does.
Check 'The Files address box stays left to right' (Pinned 'Files\FilesView.xaml' 'AddressBox')
Check 'The Files folder label stays left to right' (Pinned 'Files\FilesView.xaml' 'ScopePathLabel')
Check 'The Files details path stays left to right' (Pinned 'Files\FilesView.xaml' 'DetailsPathText')
Check 'The capture folder box stays left to right' (Pinned 'Shell\MainWindow.xaml' 'OutputFolderBox')
Check 'The video folder box stays left to right' (Pinned 'Shell\MainWindow.xaml' 'VideoFolderBox')
# File name patterns are templates like paths; right to left, bidi turns their braces around.
Check 'The capture file name pattern stays left to right' (Pinned 'Shell\MainWindow.xaml' 'FileNamePatternBox')
Check 'The video file name pattern stays left to right' (Pinned 'Shell\MainWindow.xaml' 'VideoFileNameBox')
# The English copyright line keeps its own reading order, so its sign stays in front.
Check 'The footer copyright stays left to right' (Pinned 'Shell\MainWindow.xaml' 'FooterCopyright')

# The resize grip mirrors into the bottom-left corner; Chrome.cs finds both grips by name to give them
# the diagonal cursor that matches, so the 98SE line grip needs its name as much as the dots do.
function Named([string]$File, [string]$Name) {
    $doc = [System.Xml.Linq.XDocument]::Load((Join-Path $Root $File))
    $null -ne ($doc.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $Name } | Select-Object -First 1)
}
foreach ($grip in 'ResizeGripDots', 'ResizeGripLines') {
    Check "The $grip resize grip is named for its mirrored cursor" (Named 'Shell\MainWindow.xaml' $grip)
}

# Each language name in the menu reads in its own direction.
# The family rule (2026-12-08): a pick leaves the menu open, and a pick across reading directions reopens
# it turned, beside the rail's new side.
$languageMenu = (Read 'Controls\LanguageMenu.cs').Replace("`r`n", "`n")
$pick = $languageMenu.Substring($languageMenu.IndexOf('private void LocaleItem_Checked'))
$pick = $pick.Substring(0, $pick.IndexOf("`n        }"))
Check 'Picking a language leaves the menu open' (-not $pick.Contains("_localeChanged();`n            _menu.IsOpen = false;"))
Check 'A pick across reading directions reopens the menu turned' ($pick.Contains('LayoutDirection.Current != before') -and $pick.Contains('FlyoutPlacement.Attach(_menu, null);'))
Check 'Language names read in their own direction'((Read 'Controls\LanguageMenu.cs').Contains('nameBlock.FlowDirection = LayoutDirection.For(new System.Globalization.CultureInfo(code));'))

# Thirty languages: English and the twenty-nine translations, four of them right to left.
$strings = @(Get-ChildItem -LiteralPath (Join-Path $Root 'Strings') -Filter *.xaml)
Check "Thirty strings files ship (found $($strings.Count))" ($strings.Count -eq 30)
foreach ($code in 'ar', 'he-IL', 'fa-IR', 'ur-PK', 'hi-IN', 'id-ID', 'nl-NL', 'th-TH') {
    Check "The $code strings file ships" (Test-Path -LiteralPath (Join-Path $Root "Strings\$code.xaml"))
}
# Every translation carries every English key, so no language falls back to English anywhere.
function Keys([string]$Path) {
    $doc = [System.Xml.Linq.XDocument]::Load($Path)
    @($doc.Root.Elements() | ForEach-Object { $_.Attribute($x + 'Key') } | Where-Object { $_ } | ForEach-Object { $_.Value })
}
$english = Keys (Join-Path $Root 'Strings\en-US.xaml')
foreach ($file in $strings | Where-Object { $_.Name -ne 'en-US.xaml' }) {
    $keys = Keys $file.FullName
    $missing = @($english | Where-Object { $keys -notcontains $_ })
    Check "$($file.BaseName) has every English key (missing $($missing.Count))" ($missing.Count -eq 0)
}

if ($failures -gt 0) { Write-Host "FAIL: $failures right-to-left checks" -ForegroundColor Red; exit 1 }
Write-Host 'PASS: right-to-left pins'
exit 0
