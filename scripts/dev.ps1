$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

$DotnetExe = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }
$NugetSource = "$env:USERPROFILE\.nuget\packages"

& $DotnetExe run --project "$RepoRoot\src-native\DeskInbox\DeskInbox.csproj" --source $NugetSource
