param([Parameter(Mandatory=$true)][string]$WorkDirectory,
    [string]$AppDll = (Join-Path $PSScriptRoot '..\..\bin\Release\net10.0-windows\KillerShot.dll'))
# The rail has the same space on both sides in every dock. Uses the built app's dock, which test.ps1 has just built, and opens no window.
$ErrorActionPreference = 'Stop'
$work = [IO.Path]::GetFullPath($WorkDirectory)
if (Test-Path -LiteralPath $work) { throw 'Use a new, empty work directory.' }
if (-not (Test-Path -LiteralPath $AppDll)) { throw "Build KillerShot first: $AppDll is missing." }
$null = New-Item -ItemType Directory -Path $work
$dll = [Security.SecurityElement]::Escape([IO.Path]::GetFullPath($AppDll))
$project = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><Reference Include="KillerShot"><HintPath>$dll</HintPath><Private>true</Private></Reference></ItemGroup>
</Project>
"@
[IO.File]::WriteAllText((Join-Path $work 'Probe.csproj'), $project)
[IO.File]::Copy((Join-Path $PSScriptRoot 'Probe.cs.txt'), (Join-Path $work 'Probe.cs'))
& dotnet run --project (Join-Path $work 'Probe.csproj') -- (Join-Path $work 'renders')
exit $LASTEXITCODE
