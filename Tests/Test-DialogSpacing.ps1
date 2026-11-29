param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# Steve's rule (2026-11-28): the app's own dialogs sit 8 px from the window's sides, at most 8 px under
# the title bar, and the button row sits at most 8 px from the bottom with no more than 8 px between it
# and the body. A body with no button row sits at most 8 px from the bottom. The pickers keep the kit
# picker layout, and the confirm dialog takes the kit's ConfirmBodyMargin. Reads the XAML only.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Xml.Linq
$exempt = 'MainWindow.xaml', 'FileDialog.xaml', 'FolderPickerDialog.xaml', 'ConfirmDialog.xaml'
function Get-Inset([string]$margin) {
    if ([string]::IsNullOrWhiteSpace($margin) -or $margin.StartsWith('{')) { return $null }
    $v = @()
    foreach ($part in $margin.Split(',')) {
        $d = 0.0
        if (-not [double]::TryParse($part.Trim(), [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$d)) { return $null }
        $v += $d
    }
    switch ($v.Count) {
        1 { return @{ L = $v[0]; T = $v[0]; R = $v[0]; B = $v[0] } }
        2 { return @{ L = $v[0]; T = $v[1]; R = $v[0]; B = $v[1] } }
        4 { return @{ L = $v[0]; T = $v[1]; R = $v[2]; B = $v[3] } }
        default { return $null }
    }
}
$files = Get-ChildItem -LiteralPath $Root -Recurse -Filter *.xaml |
    Where-Object { ('\' + $_.FullName.Substring($Root.Length + 1)) -notmatch '\\(bin|obj|Strings|shot-landing|scratch|\.claude)\\' -and $exempt -notcontains $_.Name }
$dialogs = 0
$wrong = foreach ($file in $files) {
    $xaml = [System.Xml.Linq.XDocument]::Load($file.FullName)
    if ($xaml.Root.Name.LocalName -ne 'Window') { continue }
    $dialogs++
    $rel = $file.FullName.Substring($Root.Length + 1)
    foreach ($parent in $xaml.Descendants()) {
        $rows = @($parent.Elements() | Where-Object { $_.Attribute('Grid.Row') })
        if ($rows.Count -eq 0) { continue }
        $bodyBottom = 0; $buttonsTop = 0; $hasButtons = $false
        foreach ($row in $parent.Elements()) {
            $m = $row.Attribute('Margin')
            $i = if ($m) { Get-Inset $m.Value } else { $null }
            # Only the rows that carry the side inset: inner rows with no side margin aren't the edge.
            if (-not $i -or $i.L -ne $i.R -or $i.L -le 0) { continue }
            $n = if ($row.Attribute('Grid.Row')) { $row.Attribute('Grid.Row').Value } else { '0' }
            if ($i.L -gt 8) { "${rel}: row $n sits $($i.L) px from the sides" }
            if ($n -eq '1') {
                if ($i.T -gt 8) { "${rel}: the body sits $($i.T) px under the title bar" }
                $bodyBottom = [Math]::Max($bodyBottom, $i.B)
            }
            if ($n -eq '2') {
                $hasButtons = $true
                if ($i.B -gt 8) { "${rel}: the buttons sit $($i.B) px above the bottom" }
                $buttonsTop = [Math]::Max($buttonsTop, $i.T)
            }
        }
        if ($hasButtons -and $bodyBottom + $buttonsTop -gt 8) { "${rel}: $($bodyBottom + $buttonsTop) px between the body and the buttons" }
        if (-not $hasButtons -and $bodyBottom -gt 8) { "${rel}: the body sits $bodyBottom px above the bottom" }
    }
}
if ($dialogs -eq 0) { throw "No dialog XAML found under $Root." }
$wrong = @($wrong)
if ($wrong.Count -ne 0) { throw ("Dialog spacing:`n  " + ($wrong -join "`n  ")) }
Write-Output "PASS: $dialogs dialogs sit 8 px from their edges."
