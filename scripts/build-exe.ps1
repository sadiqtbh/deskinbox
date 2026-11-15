$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host " Building DeskInbox Classic Windows Installer (.exe) " -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan

# Ensure icons exist
if (-not (Test-Path "$RepoRoot\src-tauri\icons\icon.ico")) {
    Write-Host "Generating icons via scripts/make-icons.py..."
    python "$RepoRoot\scripts\make-icons.py"
}

$DotnetExe = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }
$NugetSource = "$env:USERPROFILE\.nuget\packages"

$AppPublishDir = "$RepoRoot\src-native\DeskInbox\bin\PublishExe"
$InstallerPayloadZip = "$RepoRoot\src-native\DeskInbox.Installer\payload.zip"
$InstallerPublishDir = "$RepoRoot\src-native\DeskInbox.Installer\bin\PublishSetup"
$DistDir = "$RepoRoot\dist"

if (Test-Path $AppPublishDir) { Remove-Item -Recurse -Force $AppPublishDir }
if (Test-Path $InstallerPayloadZip) { Remove-Item -Force $InstallerPayloadZip }
if (Test-Path $InstallerPublishDir) { Remove-Item -Recurse -Force $InstallerPublishDir }
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

# 1. Publish DeskInbox app (Classic .exe build, DESKINBOX_STORE_BUILD unset)
$env:DESKINBOX_STORE_BUILD = "0"
Write-Host "[1/4] Publishing DeskInbox desktop application (win-x64)..."
& $DotnetExe publish "$RepoRoot\src-native\DeskInbox\DeskInbox.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained false `
    --source $NugetSource `
    -o $AppPublishDir

if ($LASTEXITCODE -ne 0) {
    throw "Failed to publish DeskInbox.csproj"
}

# 2. Package published app into payload.zip for embedded installer
Write-Host "[2/4] Compressing application payload into payload.zip..."
Compress-Archive -Path "$AppPublishDir\*" -DestinationPath $InstallerPayloadZip -CompressionLevel Optimal -Force

# 3. Publish single-file setup installer
Write-Host "[3/4] Compiling DeskInbox-Setup-x64.exe installer..."
& $DotnetExe publish "$RepoRoot\src-native\DeskInbox.Installer\DeskInbox.Installer.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=true `
    --source $NugetSource `
    -o $InstallerPublishDir

if ($LASTEXITCODE -ne 0) {
    throw "Failed to publish DeskInbox.Installer.csproj"
}

$BuiltSetup = "$InstallerPublishDir\DeskInbox-Setup-x64.exe"
if (-not (Test-Path $BuiltSetup)) {
    throw "Expected installer binary not found at $BuiltSetup"
}

$OutSetupPrimary = "$DistDir\DeskInbox-Setup-x64.exe"
$OutSetupVersioned = "$DistDir\DeskInbox_1.0.0_x64-setup.exe"
Copy-Item -Path $BuiltSetup -Destination $OutSetupPrimary -Force
Copy-Item -Path $BuiltSetup -Destination $OutSetupVersioned -Force

# Remove intermediate payload.zip from source tree
Remove-Item -Force $InstallerPayloadZip -ErrorAction SilentlyContinue

# 4. Optional Code Signing & Updater Key Check
Write-Host "[4/4] Checking code-signing and updater credentials..."
if ([string]::IsNullOrWhiteSpace($env:TAURI_SIGNING_PRIVATE_KEY)) {
    Write-Host "WARNING: TAURI_SIGNING_PRIVATE_KEY is not set — building without updater signature key." -ForegroundColor Yellow
}

if (-not [string]::IsNullOrWhiteSpace($env:WINDOWS_CERT_PATH) -and (Test-Path $env:WINDOWS_CERT_PATH)) {
    # Locate signtool.exe
    $SignTool = Get-ChildItem -Path "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $SignTool) {
        $SignTool = Get-ChildItem -Path "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    }
    if ($SignTool) {
        Write-Host "Signing installer with certificate at $env:WINDOWS_CERT_PATH..."
        & $SignTool.FullName sign /fd SHA256 /f $env:WINDOWS_CERT_PATH /p $env:WINDOWS_CERT_PASSWORD /tr http://timestamp.digicert.com /td SHA256 $OutSetupPrimary $OutSetupVersioned
    }
} else {
    Write-Host "WARNING: WINDOWS_CERT_PATH not set — produced unsigned .exe installer (Windows SmartScreen will warn on download from https://www.deskinbox.online until signed with an OV/EV or Azure Trusted Signing certificate)." -ForegroundColor Yellow
}

$SizeBytes = (Get-Item $OutSetupPrimary).Length
$SizeMB = [Math]::Round($SizeBytes / 1MB, 2)
Write-Host "SUCCESS: Built $OutSetupPrimary ($SizeBytes bytes / $SizeMB MB)" -ForegroundColor Green
Write-Host "SUCCESS: Built $OutSetupVersioned ($SizeBytes bytes / $SizeMB MB)" -ForegroundColor Green
