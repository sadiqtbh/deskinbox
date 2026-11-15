$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host " Local Test-Signing MSIX for Sideload Verification   " -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan

$UnsignedMsix = "$RepoRoot\dist\DeskInbox_x64.msix"
$SideloadMsix = "$RepoRoot\dist\DeskInbox_x64_sideload.msix"

if (-not (Test-Path $UnsignedMsix)) {
    throw "Unsigned MSIX not found at $UnsignedMsix. Run scripts\build-msix.ps1 first."
}

# Locate signtool.exe
$SignTool = Get-ChildItem -Path "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if (-not $SignTool) {
    $SignTool = Get-ChildItem -Path "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending |
        Select-Object -First 1
}
if (-not $SignTool) {
    throw "signtool.exe not found."
}

Copy-Item -Path $UnsignedMsix -Destination $SideloadMsix -Force

$PublisherSubject = "CN=42683705-77A3-4926-B643-880FAE119BE9"
$TempPfx = Join-Path $env:TEMP ("deskinbox-test-" + [Guid]::NewGuid().ToString("N") + ".pfx")
$CertObj = $null

try {
    Write-Host "Creating temporary self-signed certificate for $PublisherSubject..."
    $CertObj = New-SelfSignedCertificate `
        -Type Custom `
        -Subject $PublisherSubject `
        -KeyUsage DigitalSignature `
        -FriendlyName "DeskInbox Local Sideload Test Certificate" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")

    $SecurePwd = ConvertTo-SecureString -String "DeskInboxLocalTest1!" -Force -AsPlainText
    Export-PfxCertificate -Cert $CertObj -FilePath $TempPfx -Password $SecurePwd | Out-Null

    Write-Host "Signing $SideloadMsix with signtool.exe (/fd SHA256)..."
    & $SignTool.FullName sign /fd SHA256 /f $TempPfx /p "DeskInboxLocalTest1!" $SideloadMsix
    if ($LASTEXITCODE -ne 0) {
        throw "signtool.exe failed to sign $SideloadMsix"
    }

    Write-Host "SUCCESS: Created test-signed sideload MSIX at $SideloadMsix" -ForegroundColor Green
    Write-Host "NOTE: Partner Center upload package ($UnsignedMsix) remains untouched and unsigned." -ForegroundColor Cyan
}
finally {
    if (Test-Path $TempPfx) {
        Remove-Item -Force $TempPfx -ErrorAction SilentlyContinue
    }
    if ($CertObj -and (Test-Path "Cert:\CurrentUser\My\$($CertObj.Thumbprint)")) {
        Remove-Item -Force "Cert:\CurrentUser\My\$($CertObj.Thumbprint)" -ErrorAction SilentlyContinue
    }
}
