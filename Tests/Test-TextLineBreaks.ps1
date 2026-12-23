param([string]$Strings = (Join-Path (Split-Path -Parent $PSScriptRoot) 'Strings'))
# Loads every language file as the app does and fails on a text that lost a line break. XAML turns one into a space,
# &#x0a; too, unless the text says xml:space="preserve". Opens no window.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$files = @(Get-ChildItem -LiteralPath $Strings -Filter *.xaml)
if (-not $files) { throw "No language files in $Strings." }
$lost = foreach ($file in $files) {
    $source = [System.Xml.XmlDocument]::new()
    $source.PreserveWhitespace = $true
    $source.Load($file.FullName)
    $stream = [System.IO.File]::OpenRead($file.FullName)
    try { $loaded = [System.Windows.Markup.XamlReader]::Load($stream) } finally { $stream.Dispose() }
    foreach ($text in $source.DocumentElement.ChildNodes) {
        if ($text -isnot [System.Xml.XmlElement]) { continue }
        $lines = $text.InnerText.Trim().Split("`n").Count
        $key = $text.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($lines -gt 1 -and ([string]$loaded[$key]).Trim().Split("`n").Count -ne $lines) { "$($file.Name): $key" }
    }
}
if ($lost) { throw "$(@($lost).Count) texts lose their line breaks: $($lost -join ', ')" }
"Texts keep their line breaks in $($files.Count) language files."
