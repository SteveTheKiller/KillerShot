param([Parameter(Mandatory=$true)][string]$WorkDirectory, [Parameter(Mandatory=$true)][string]$AppDll)
# Text and the built-in wallpaper in a scene have Brightness and Contrast, on the page and in the picture.
# Draws in memory and opens no window.
$ErrorActionPreference = 'Stop'
$work = [IO.Path]::GetFullPath($WorkDirectory)
if (Test-Path -LiteralPath $work) { throw 'Use a new, empty work directory.' }
$null = New-Item -ItemType Directory -Path $work
$project = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
</Project>
"@
[IO.File]::WriteAllText((Join-Path $work 'SceneEffectsCheck.csproj'), $project)
[IO.File]::Copy((Join-Path $PSScriptRoot 'SceneEffectsCheck.cs.txt'), (Join-Path $work 'SceneEffectsCheck.cs'))
[IO.File]::Copy((Join-Path $PSScriptRoot '..\LinuxParts.cs'), (Join-Path $work 'Parts.cs'))
& dotnet run --project (Join-Path $work 'SceneEffectsCheck.csproj') -- ([IO.Path]::GetFullPath($AppDll)) (Join-Path $work 'settings')
exit $LASTEXITCODE
