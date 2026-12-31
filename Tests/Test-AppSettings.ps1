param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# App Settings (Ctrl+,) holds the options that used to sit on the About card. This reads the
# source only: the About card keeps none of the moved controls, the gear is the last rail button
# below Theme, the shortcuts and the F1 rows point at the right windows, the dialog wires each box
# to the old handlers with the family spacing, and every language has the new strings.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Xml.Linq
$x = [System.Xml.Linq.XNamespace]::Get('http://schemas.microsoft.com/winfx/2006/xaml')
$failures = [System.Collections.Generic.List[string]]::new()
function Read-Source([string]$path) { [IO.File]::ReadAllText((Join-Path $Root $path)) }
function Assert-Source([string]$label, [string]$text, [string]$pattern) {
    if ($text -notmatch $pattern) { $failures.Add($label) }
}

# The moved controls are gone from the main window.
$mainPath = Join-Path $Root 'Shell\MainWindow.xaml'
$main = [System.Xml.Linq.XDocument]::Load($mainPath)
$moved = 'AboutStartupUpdateCheck', 'AboutStartWithWindows', 'AboutShowShortcutsInMenus',
    'AboutWhatsNewCheck', 'PrintScreenKeyToggle', 'RenderModeCombo', 'CloseToTrayCheck'
foreach ($name in $moved) {
    $hit = @($main.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $name })
    if ($hit.Count -ne 0) { $failures.Add("MainWindow.xaml still has $name") }
}

# The gear is the last rail button, right after Theme, with the E713 glyph.
$rail = @($main.Descendants() | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq 'RailStack' })
if ($rail.Count -ne 1) { $failures.Add('RailStack not found') }
else {
    $buttons = @($rail[0].Elements() | Where-Object { $_.Name.LocalName -eq 'Button' })
    $names = @($buttons | ForEach-Object { $_.Attribute($x + 'Name').Value })
    if ($names[-1] -ne 'SettingsButton') { $failures.Add("last rail button is $($names[-1]), not SettingsButton") }
    if ($names.Count -lt 2 -or $names[-2] -ne 'ThemeButton') { $failures.Add('SettingsButton does not follow ThemeButton') }
    $gear = $buttons[-1]
    if ([int][char]$gear.Attribute('Content').Value -ne 0xE713) { $failures.Add('SettingsButton glyph is not E713') }
    if ($gear.Attribute('Click').Value -ne 'SettingsButton_Click') { $failures.Add('SettingsButton is not wired to SettingsButton_Click') }
    # Only App Settings wears the gear; Capture Settings takes the camera (E722).
    $capture = @($buttons | Where-Object { $_.Attribute($x + 'Name').Value -eq 'CaptureSettingsButton' })
    if ($capture.Count -ne 1 -or [int][char]$capture[0].Attribute('Content').Value -ne 0xE722) { $failures.Add('CaptureSettingsButton glyph is not E722') }
    $gears = @($buttons | Where-Object { $_.Attribute('Content') -and $_.Attribute('Content').Value.Length -eq 1 -and [int][char]$_.Attribute('Content').Value -eq 0xE713 })
    if ($gears.Count -ne 1) { $failures.Add("$($gears.Count) rail buttons wear the E713 gear, expected 1") }
}

# Shortcuts: Ctrl+, opens App Settings, Ctrl+Alt+, opens Capture Settings, Ctrl+Shift+, stays Video.
$keys = Read-Source 'Shell\Shortcuts.cs'
Assert-Source 'Ctrl+, does not open App Settings' $keys 'ctrl && !alt && !shift && e\.Key == Key\.OemComma\) \{ ShowAppSettings\(\)'
Assert-Source 'Ctrl+Alt+, does not open Capture Settings' $keys '(?s)ctrl && alt && !shift && dockKey == Key\.OemComma[^\r\n]*\r?\n\s*\{\s*ShowCaptureSettings\(\)'
Assert-Source 'Ctrl+Shift+, does not open Video Settings' $keys 'case Key\.OemComma when shift: ShowVideoSettings\(\)'
if ($keys -match 'case Key\.OemComma:\s*ShowCaptureSettings') { $failures.Add('Ctrl+, still opens Capture Settings') }

# F1 rows.
$overlay = Read-Source 'Shell\ShortcutsOverlay.cs'
Assert-Source 'F1 row Ctrl+Alt+, Capture Settings missing' $overlay 'new\("Ctrl\+Alt\+,", "Str_TT_CaptureSettings", KsCat\.View'
Assert-Source 'F1 row Ctrl+Shift+, Video Settings missing' $overlay 'new\("Ctrl\+Shift\+,", "Str_TT_VideoSettings", KsCat\.View'
Assert-Source 'F1 row Ctrl+, App Settings missing under Help' $overlay 'new\("Ctrl\+,",\s*"Str_Settings_Title", KsCat\.Help, true, "Comma"\)'
if ($overlay -notmatch '(?s)"F12".{0,200}"Ctrl\+,",\s*"Str_Settings_Title"') { $failures.Add('F1 Ctrl+, row does not follow F12') }

# The dialog boxes bind to the detached controls and keep the old handlers.
$settings = Read-Source 'Shell\AppSettings.cs'
foreach ($pair in @(
        @('StartWithWindowsBox', 'AboutStartWithWindows', 'AboutStartWithWindows_Click'),
        @('StartupUpdateCheckBox', 'AboutStartupUpdateCheck', 'AboutStartupUpdateCheck_Click'),
        @('WhatsNewBox', 'AboutWhatsNewCheck', 'AboutWhatsNewCheck_Click'),
        @('PrintScreenKeyBox', 'PrintScreenKeyToggle', 'PrintScreenKey_Click'))) {
    Assert-Source "$($pair[0]) is not bound to $($pair[1])" $settings ('Bind\(dialog\.' + $pair[0] + ', ' + $pair[1] + '\)')
    Assert-Source "$($pair[0]) is not wired to $($pair[2])" $settings ('dialog\.' + $pair[0] + '\.Click \+= ' + $pair[2] + ';')
}
Assert-Source 'CloseToTrayBox is not bound to CloseToTrayCheck' $settings 'Bind\(dialog\.CloseToTrayBox, CloseToTrayCheck\)'
Assert-Source 'CloseToTrayCheck is not wired to CloseToTray_Changed' $settings 'CloseToTrayCheck\.Checked \+= CloseToTray_Changed;'
Assert-Source 'RenderModeCombo is not wired to RenderMode_SelectionChanged' $settings 'RenderModeCombo\.SelectionChanged \+= RenderMode_SelectionChanged;'
Assert-Source 'gear tooltip does not carry Ctrl+,' $settings 'WithHint\(Loc\("Str_Settings_Title"\), "Ctrl\+,"\)'

# Dialog spacing: 8 px sides and 32 px between the columns (Tests\SettingsColumns measures them).
$dialog = [System.Xml.Linq.XDocument]::Load((Join-Path $Root 'Controls\AppSettingsDialog.xaml'))
$all = @($dialog.Descendants())
function Get-Named([string]$name) { @($all | Where-Object { $_.Attribute($x + 'Name') -and $_.Attribute($x + 'Name').Value -eq $name }) }
if (@($all | Where-Object { $_.Name.LocalName -eq 'StackPanel' -and $_.Attribute('Margin') -and $_.Attribute('Margin').Value -eq '8,8,8,8' }).Count -ne 1) { $failures.Add('dialog body is not inset 8 px') }
$gap = @($all | Where-Object { $_.Name.LocalName -eq 'ColumnDefinition' -and $_.Attribute('Width') -and $_.Attribute('Width').Value -eq '32' })
if ($gap.Count -ne 1) { $failures.Add('the two columns are not 32 px apart') }
$box = @($all | Where-Object { $_.Name.LocalName -eq 'Style' -and $_.Attribute($x + 'Key') -and $_.Attribute($x + 'Key').Value -eq 'SettingsBox' })
if ($box.Count -ne 0) { $failures.Add('the settings are boxed in again; App Settings is a plain window') }
# Every option is a SettingsCheck row, the ThemeCheck row that lights up under the pointer; its own
# padding spaces the rows. Behavior is the left column and Close sits at the foot of the Startup column.
$check = @($all | Where-Object { $_.Name.LocalName -eq 'Style' -and $_.Attribute($x + 'Key') -and $_.Attribute($x + 'Key').Value -eq 'SettingsCheck' })
if ($check.Count -ne 1 -or $check[0].Attribute('BasedOn').Value -ne '{StaticResource ThemeCheck}') { $failures.Add('SettingsCheck is not the ThemeCheck row') }
foreach ($element in @($all | Where-Object { $_.Name.LocalName -eq 'CheckBox' })) {
    if (-not $element.Attribute('Style') -or $element.Attribute('Style').Value -ne '{StaticResource SettingsCheck}') { $failures.Add("$($element.Attribute($x + 'Name').Value) is not a SettingsCheck row") }
}
$headings = @($all | Where-Object { $_.Attribute('Style') -and $_.Attribute('Style').Value -eq '{StaticResource SettingsHeading}' })
if ($headings.Count -lt 1 -or $headings[0].Attribute('Text').Value -ne '{DynamicResource Str_Settings_Behavior}') { $failures.Add('Behavior is not the left column') }
$closeButton = Get-Named 'CloseButton'
if ($closeButton.Count -eq 1 -and ($closeButton[0].Attribute('DockPanel.Dock').Value -ne 'Bottom' -or $closeButton[0].Parent.Attribute('Grid.Column').Value -ne '2')) { $failures.Add('Close is not at the foot of the Startup column') }
foreach ($name in 'StartupUpdateCheckBox', 'WhatsNewBox', 'PrintScreenKeyBox', 'ShowShortcutsBox') {
    if ((Get-Named $name).Count -ne 1) { $failures.Add("dialog has no $name") }
}
foreach ($name in 'StartWithWindowsBox', 'CloseToTrayBox', 'RenderModeBox', 'CloseButton') {
    if ((Get-Named $name).Count -ne 1) { $failures.Add("dialog has no $name") }
}

# Every language has the three new strings.
$strings = @(Get-ChildItem -LiteralPath (Join-Path $Root 'Strings') -Filter *.xaml)
if ($strings.Count -ne 30) { $failures.Add("expected 30 Strings files, found $($strings.Count)") }
foreach ($file in $strings) {
    $text = [IO.File]::ReadAllText($file.FullName)
    foreach ($key in 'Str_Settings_Title', 'Str_Settings_Startup', 'Str_Settings_Behavior') {
        if ($text -notmatch ('x:Key="' + $key + '"')) { $failures.Add("$($file.Name) is missing $key") }
    }
}

if ($failures.Count -ne 0) { throw ("App Settings source check failed:`n  " + ($failures -join "`n  ")) }
Write-Output "PASS: App Settings moved off About, gear last on the rail, Ctrl+, wired, $($strings.Count) languages."
