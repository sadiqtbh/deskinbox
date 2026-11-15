$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host " Building DeskInbox Microsoft Store Package (.msix)  " -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan

# Ensure MSIX visual assets exist
if (-not (Test-Path "$RepoRoot\msix\Assets\StoreLogo.scale-100.png")) {
    Write-Host "Generating MSIX visual assets via scripts/make-icons.py..."
    python "$RepoRoot\scripts\make-icons.py"
}

# 1. Locate Windows SDK tools (makepri.exe & makeappx.exe)
$SdkBinDir = Get-ChildItem -Path "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    Select-Object -First 1 |
    ForEach-Object { $_.DirectoryName }

if (-not $SdkBinDir) {
    $SdkBinDir = Get-ChildItem -Path "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending |
        Select-Object -First 1 |
        ForEach-Object { $_.DirectoryName }
}

if (-not $SdkBinDir) {
    throw "Could not locate Windows 10/11 SDK tools (makeappx.exe / makepri.exe). Install Windows SDK or Microsoft.Windows.SDK.BuildTools."
}

$MakePri = Join-Path $SdkBinDir "makepri.exe"
$MakeAppx = Join-Path $SdkBinDir "makeappx.exe"
Write-Host "Using Windows SDK tools from: $SdkBinDir"

$DotnetExe = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }
$NugetSource = "$env:USERPROFILE\.nuget\packages"

$LayoutDir = "$RepoRoot\msix\layout"
$DistDir = "$RepoRoot\dist"
if (Test-Path $LayoutDir) { Remove-Item -Recurse -Force $LayoutDir }
New-Item -ItemType Directory -Force -Path $LayoutDir | Out-Null
New-Item -ItemType Directory -Force -Path "$LayoutDir\Assets" | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

# 2. Publish DeskInbox with DESKINBOX_STORE_BUILD=1 (updater disabled)
$env:DESKINBOX_STORE_BUILD = "1"
Write-Host "[1/4] Publishing DeskInbox (Store build, DESKINBOX_STORE_BUILD=1)..."
& $DotnetExe publish "$RepoRoot\src-native\DeskInbox\DeskInbox.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:DefineConstants=STORE_BUILD `
    --source $NugetSource `
    -o $LayoutDir

if ($LASTEXITCODE -ne 0) {
    throw "Failed to publish DeskInbox for MSIX layout."
}

# Remove .pdb files from MSIX layout to keep package clean for Partner Center
Get-ChildItem -Path $LayoutDir -Filter "*.pdb" -Recurse | Remove-Item -Force

# 3. Stage AppxManifest.xml and Assets/*
Write-Host "[2/4] Staging AppxManifest.xml and 41 MSIX visual assets..."
Copy-Item -Path "$RepoRoot\msix\AppxManifest.xml" -Destination "$LayoutDir\AppxManifest.xml" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\*" -Destination "$LayoutDir\Assets\" -Recurse -Force

# Also provide base-named fallback PNGs alongside scale-100 for manifest validation
Copy-Item -Path "$RepoRoot\msix\Assets\StoreLogo.scale-100.png" -Destination "$LayoutDir\Assets\StoreLogo.png" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\Square44x44Logo.scale-100.png" -Destination "$LayoutDir\Assets\Square44x44Logo.png" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\Square71x71Logo.scale-100.png" -Destination "$LayoutDir\Assets\Square71x71Logo.png" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\Square150x150Logo.scale-100.png" -Destination "$LayoutDir\Assets\Square150x150Logo.png" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\Wide310x150Logo.scale-100.png" -Destination "$LayoutDir\Assets\Wide310x150Logo.png" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\Square310x310Logo.scale-100.png" -Destination "$LayoutDir\Assets\Square310x310Logo.png" -Force
Copy-Item -Path "$RepoRoot\msix\Assets\SplashScreen.scale-100.png" -Destination "$LayoutDir\Assets\SplashScreen.png" -Force

# 4. Generate resources.pri via makepri.exe
Write-Host "[3/4] Compiling Package Resource Index (resources.pri) with makepri.exe..."
$PriConfig = "$RepoRoot\msix\priconfig.xml"
if (Test-Path $PriConfig) { Remove-Item -Force $PriConfig }

& $MakePri createconfig /cf $PriConfig /dq en-US /o | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "makepri.exe createconfig failed."
}

& $MakePri new /pr $LayoutDir /cf $PriConfig /mn "$LayoutDir\AppxManifest.xml" /of "$LayoutDir\resources.pri" /o | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "makepri.exe new failed."
}
Remove-Item -Force $PriConfig -ErrorAction SilentlyContinue

# 5. Pack MSIX via makeappx.exe (kept unsigned for Partner Center submission)
Write-Host "[4/4] Packing unsigned Partner Center Store package with makeappx.exe..."
$OutMsixPrimary = "$DistDir\DeskInbox_x64.msix"
$OutMsixVersioned = "$DistDir\DeskInbox_1.0.0_x64.msix"
if (Test-Path $OutMsixPrimary) { Remove-Item -Force $OutMsixPrimary }

& $MakeAppx pack /d $LayoutDir /p $OutMsixPrimary /o | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "makeappx.exe pack failed."
}

Copy-Item -Path $OutMsixPrimary -Destination $OutMsixVersioned -Force

$SizeBytes = (Get-Item $OutMsixPrimary).Length
$SizeMB = [Math]::Round($SizeBytes / 1MB, 2)
Write-Host "SUCCESS: Built unsigned Partner Center MSIX: $OutMsixPrimary ($SizeBytes bytes / $SizeMB MB)" -ForegroundColor Green
Write-Host "SUCCESS: Built unsigned Partner Center MSIX: $OutMsixVersioned ($SizeBytes bytes / $SizeMB MB)" -ForegroundColor Green
Write-Host "NOTE: Keep DeskInbox_x64.msix unsigned for Partner Center upload. Run scripts\sign-msix-local.ps1 to create a local test-signed sideload copy." -ForegroundColor Cyan
