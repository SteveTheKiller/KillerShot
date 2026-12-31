param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# The Linux app shows a text's ...Linux twin in place of the text (Linux/translate.py). A key with a ...Windows and a ...Linux
# text is a pair the code picks from, such as the tooltip of Killer icons, so it never takes the place of the label. This reads
# the texts the last run of translate.py wrote to Linux/gen, in every language.
$ErrorActionPreference = 'Stop'
$written = Join-Path $Root 'Linux\gen\Strings'
if (-not (Test-Path -LiteralPath $written)) { throw 'Run python Linux/translate.py first.' }
$failures = [System.Collections.Generic.List[string]]::new()
function Read-Texts([string]$path) {
    $texts = @{}
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText($path), 'x:Key="(\w+)"[^>]*>([^<]*)<')) {
        # The two files write a line break and an ampersand in their own ways.
        $texts[$m.Groups[1].Value] = [Net.WebUtility]::HtmlDecode($m.Groups[2].Value) -replace '\s+', ' '
    }
    $texts
}
$files = @(Get-ChildItem -LiteralPath (Join-Path $Root 'Strings') -Filter *.xaml)
$swapped = 0
foreach ($file in $files) {
    $source = Read-Texts $file.FullName
    $linux = Read-Texts (Join-Path $written ($file.BaseName + '.axaml'))
    foreach ($key in $source.Keys) {
        $pair = $source.ContainsKey($key + 'Windows')
        $twin = $source.ContainsKey($key + 'Linux') -and -not $pair
        $expected = if ($twin) { $source[$key + 'Linux'] } else { $source[$key] }
        if ($twin) { $swapped++ }
        if ($linux[$key] -cne $expected) { $failures.Add("$($file.BaseName) $key says: $($linux[$key])") }
    }
}
if ($files.Count -ne 30 -or $swapped -lt 30) { $failures.Add("only $($files.Count) languages and $swapped Linux texts were read") }
if ($failures.Count -ne 0) { throw ("Linux wording check failed ($($failures.Count)):`n  " + (($failures | Select-Object -First 12) -join "`n  ")) }
Write-Output "PASS: $swapped Linux texts stand in for their Windows ones in $($files.Count) languages, and no tooltip for a label."
