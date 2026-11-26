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
}
$labels = 'TitleFileLabel', 'PlainTitleFileLabel', 'TitleLibraryLabel'
foreach ($name in $labels) {
    $label = $xaml.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $name }
    if (-not $label) { $failures.Add("$name not found"); continue }
    foreach ($key in $expected.Keys) {
        $value = $label.Attribute($key)
        if (-not $value -or $value.Value -ne $expected[$key]) { $failures.Add("$name $key is not $($expected[$key])") }
    }
    foreach ($element in $label.AncestorsAndSelf()) {
        $hasEffect = $element.Attribute('Effect') -or
            ($element.Elements() | Where-Object { $_.Name.LocalName.EndsWith('.Effect') }) -or
            ($element.Attributes() | Where-Object { $_.Name.LocalName -eq 'Bevel.Enabled' })
        if ($hasEffect) { $failures.Add("$name sits under an Effect, which draws it grayscale") }
    }
}
if ($failures.Count -gt 0) { $failures | ForEach-Object { Write-Host "FAIL $_" }; exit 1 }
Write-Host "PASS $($labels.Count) title bar labels draw in the file name face with ClearType."
