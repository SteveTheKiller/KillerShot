param([Parameter(Mandatory=$true)][string]$WorkDirectory, [Parameter(Mandatory=$true)][string]$AppDll)
# While a capture is being picked, its shade and bar lie over every monitor. Windows has to keep both out of
# screen captures, or a scene of the screen, the camera and a recording go dark. Makes the real windows
# without showing them.
$ErrorActionPreference = 'Stop'
$work = [IO.Path]::GetFullPath($WorkDirectory)
if (Test-Path -LiteralPath $work) { throw 'Use a new, empty work directory.' }
$null = New-Item -ItemType Directory -Path $work
$project = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
</Project>
"@
[IO.File]::WriteAllText((Join-Path $work 'SelectorCaptureCheck.csproj'), $project)
[IO.File]::Copy((Join-Path $PSScriptRoot 'SelectorCaptureCheck.cs.txt'), (Join-Path $work 'SelectorCaptureCheck.cs'))
[IO.File]::Copy((Join-Path $PSScriptRoot '..\LinuxParts.cs'), (Join-Path $work 'Parts.cs'))
& dotnet run --project (Join-Path $work 'SelectorCaptureCheck.csproj') -- ([IO.Path]::GetFullPath($AppDll)) (Join-Path $work 'settings')
exit $LASTEXITCODE
