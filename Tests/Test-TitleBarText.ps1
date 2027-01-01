param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# Title bar text draws like KillerPDF's file name: the FileName face, size and brush, Ideal formatting
# and ClearType with ClearTypeHint. Under the window's Display formatting, or under an Effect, Killer Sans
# draws thinner or in grayscale and reads as another font. Reads source only.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Xml.Linq
$x = [System.Xml.Linq.XNamespace]::Get('http://schemas.microsoft.com/winfx/2006/xaml')
$failures = [System.Collections.Generic.List[string]]::new()
$xaml = [System.Xml.Linq.XDocument]::Load((Join-Path $Root 'Shell\MainWindow.xaml'))
$expected = [ordered]@{
    'FontFamily' = '{DynamicResource FileNameFont}'
    'FontSize' = '{DynamicResource FileNameFontSize}'
    'Foreground' = '{DynamicResource FilenameBrush}'
    'TextOptions.TextFormattingMode' = 'Ideal'
    'TextOptions.TextRenderingMode' = 'ClearType'
    'RenderOptions.ClearTypeHint' = 'Enabled'
    'RenderTransform' = '{DynamicResource FileNameTransform}'
}
$labels = 'TitleFileLabel', 'PlainTitleFileLabel', 'TitleLibraryLabel'
foreach ($name in $labels) {
    $label = $xaml.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $name }
    if (-not $label) { $failures.Add("$name not found"); continue }
    foreach ($key in $expected.Keys) {
        # The library's name is inside the kit's TitleNameButton and takes its color, hover included.
        if ($name -eq 'TitleLibraryLabel' -and $key -eq 'Foreground') {
            if ($label.Attribute($key)) { $failures.Add("$name sets its own Foreground instead of the button's") }
            continue
        }
        $want = $expected[$key]
        # The open picture's name stands on the line of Album and Virtual camera beside it.
        if ($name -eq 'TitleFileLabel' -and $key -eq 'RenderTransform') {
            $shift = $label.Elements() | Where-Object { $_.Name.LocalName -eq 'TextBlock.RenderTransform' } | ForEach-Object { $_.Elements() }
            if (-not $shift -or $shift.Attribute('Y').Value -ne '-1.75') { $failures.Add("$name isn't on the line of the words beside it") }
            continue
        }
        # In its button the library's name stays in the middle. Only a name beside the app's own goes down to its line.
        if ($name -eq 'TitleLibraryLabel' -and $key -eq 'RenderTransform') { $want = '{DynamicResource PlainFileNameTransform}' }
        $value = $label.Attribute($key)
        if (-not $value -or $value.Value -ne $want) { $failures.Add("$name $key is not $want") }
    }
    foreach ($element in $label.AncestorsAndSelf()) {
        $hasEffect = $element.Attribute('Effect') -or
            ($element.Elements() | Where-Object { $_.Name.LocalName.EndsWith('.Effect') }) -or
            ($element.Attributes() | Where-Object { $_.Name.LocalName -eq 'Bevel.Enabled' })
        if ($hasEffect) { $failures.Add("$name sits under an Effect, which draws it grayscale") }
    }
}
# KillerPDF 1.9.7's title block on its 29px bar: logo margin 4,0 with a 3px logo shift and file name margin
# 8,3, with the name centered in the whole bar beside the logo, not inside the logo row. The kit drops a
# name 3px onto the line of the icon and name in one piece, 0 in a flat theme, and the Capture and Video Settings cards inset 16 while
# the About card has its own AboutCardBodyMargin.
# Nothing else may set those keys; KillerShot's own -1 shift and 4,4 logo were drift. The title row, the
# drag band and the pane gutter follow the same bar, or the row stays 32 and the toolbar drops.
$logo = $xaml.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq 'LogoBar' }
if (-not $logo -or $logo.Attribute('RenderTransform').Value -ne '{DynamicResource TitleLogoTransform}') { $failures.Add('LogoBar RenderTransform is not TitleLogoTransform') }
$defaults = [System.Xml.Linq.XDocument]::Load((Join-Path $Root 'Themes\App\Defaults.xaml'))
foreach ($pair in @(@('TitleBarGridLength', '29'), @('ContentPaneMargin', '0,0,4,0'), @('AboutBodyMargin', '16,10,16,18'))) {
    $entry = $defaults.Root.Elements() | Where-Object { $_.Attribute($x + 'Key') -and $_.Attribute($x + 'Key').Value -eq $pair[0] }
    if (-not $entry -or $entry.Value -ne $pair[1]) { $failures.Add("Defaults.xaml $($pair[0]) is not $($pair[1])") }
}
# WPF counts CaptionHeight from the foot of the edge that resizes the window, so that edge comes off the bar.
if (-not (Get-Content -Raw -LiteralPath (Join-Path $Root 'Shell\Chrome.Extras.cs')).Contains('chrome.CaptionHeight = Math.Max(0, RootGrid.Margin.Top + bar.Value - chrome.ResizeBorderThickness.Top);')) { $failures.Add('the drag band does not follow TitleBarHeight') }
foreach ($theme in Get-ChildItem -LiteralPath (Join-Path $Root 'Themes') -Filter *.xaml) {
    $m = [regex]::Match((Get-Content -Raw -LiteralPath $theme.FullName), 'x:Key="TitleBarHeight"[^>]*>([0-9.]+)<')
    if ($m.Success -and $theme.Name -ne '98SE.xaml' -and $m.Groups[1].Value -ne '29') { $failures.Add("$($theme.Name) sets TitleBarHeight $($m.Groups[1].Value)") }
}
foreach ($name in 'TitleFileLabel', 'PlainTitleFileLabel') {
    $label = $xaml.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $name }
    if ($label -and $label.Attribute('Margin').Value -ne '{DynamicResource FileNameMargin}') { $failures.Add("$name Margin is not FileNameMargin") }
    if ($label -and ($label.Ancestors() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq 'LogoBar' })) {
        $failures.Add("$name sits inside LogoBar, so it takes the logo's top margin")
    }
}
$manager = Get-Content -Raw -LiteralPath (Join-Path $Root 'Services\ThemeManager.cs')
foreach ($line in 'SetIfAbsent("TitleBarHeight", 29.0);',
                  '? combined["TitleBarPadding"] : new Thickness(4, 0, 0, 0));',
                  'new TranslateTransform(0, captionLogo ? 0 : 3);',
                  'var fileNameShift = new TranslateTransform(0, flatTitle ? 0 : 3);',
                  'SetIfAbsent("FileNameMargin", new Thickness(flatTitle ? 16 : 8, flatTitle ? 0 : 3, 12, 0));') {
    if (-not $manager.Contains($line)) { $failures.Add("ThemeManager is missing: $line") }
}
$others = @(Get-ChildItem -LiteralPath (Join-Path $Root 'Themes') -Recurse -Filter *.xaml) +
          @(Get-ChildItem -LiteralPath (Join-Path $Root 'Services') -Filter *.cs | Where-Object { $_.Name -ne 'ThemeManager.cs' })
foreach ($file in $others) {
    $text = Get-Content -Raw -LiteralPath $file.FullName
    foreach ($key in 'FileNameTransform', 'FileNameMargin') {
        if ($text.Contains("""$key""")) { $failures.Add("$($file.Name) sets $key") }
    }
    if ($file.Name -ne '98SE.xaml' -and $text.Contains('"TitleLogoMargin"')) { $failures.Add("$($file.Name) sets TitleLogoMargin") }
}
if ($failures.Count -gt 0) { $failures | ForEach-Object { Write-Host "FAIL $_" }; exit 1 }
Write-Host "PASS $($labels.Count) title bar labels draw in the file name face with ClearType."
