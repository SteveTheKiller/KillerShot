param([string]$Root = (Split-Path -Parent $PSScriptRoot))
# "killershot scroll" and "killershot recording pause" run in the KillerShot that is already open, whose window stays where it
# is: opened, it would be in the scrolling capture or in the recording. Each request opens the window itself when it needs it,
# so the handler that Windows wakes must do nothing but take the requests. Reads source only.
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $Root 'App.xaml.cs'))
$handler = [regex]::Match($source, 'RegisterWaitForSingleObject\(_wake,(?<does>.*?)null, Timeout\.Infinite, false\)', 'Singleline')
if (-not $handler.Success) { throw 'The handler that takes requests from another KillerShot was not found in App.xaml.cs.' }
if ($handler.Groups['does'].Value -notmatch 'OpenRequested') { throw 'The handler no longer takes the requests.' }
if ($handler.Groups['does'].Value -match 'ShowEditor') { throw 'Every request from the command line opens the window, also during a recording.' }
Write-Output 'PASS: a request from the command line opens the window only when it asks for it'
