param([Parameter(Mandatory=$true)][string]$WorkDirectory, [Parameter(Mandatory=$true)][string]$AppDll)
# Reading the text of many new pictures leaves the computer time in between, or Print Screen has to wait for it.
# Uses an album of its own and opens no window.
$ErrorActionPreference = 'Stop'
$work = [IO.Path]::GetFullPath($WorkDirectory)
if (Test-Path -LiteralPath $work) { throw 'Use a new, empty work directory.' }
$null = New-Item -ItemType Directory -Path $work
$project = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
</Project>
"@
[IO.File]::WriteAllText((Join-Path $work 'ReadingPauseCheck.csproj'), $project)
[IO.File]::Copy((Join-Path $PSScriptRoot 'ReadingPauseCheck.cs.txt'), (Join-Path $work 'ReadingPauseCheck.cs'))
[IO.File]::Copy((Join-Path $PSScriptRoot '..\LinuxParts.cs'), (Join-Path $work 'Parts.cs'))
& dotnet run --project (Join-Path $work 'ReadingPauseCheck.csproj') -- ([IO.Path]::GetFullPath($AppDll)) (Join-Path $work 'files')
exit $LASTEXITCODE
