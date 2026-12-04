$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host " Building DeskInbox Windows Installer (.msi)         " -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan

# Ensure icons exist
if (-not (Test-Path "$RepoRoot\src-tauri\icons\icon.ico")) {
    Write-Host "Generating icons via scripts/make-icons.py..."
    python "$RepoRoot\scripts\make-icons.py"
}

$DotnetExe = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }
$WixExe = if (Test-Path "$env:USERPROFILE\.dotnet\tools\wix.exe") { "$env:USERPROFILE\.dotnet\tools\wix.exe" } else { "wix" }

if (-not (Get-Command $WixExe -ErrorAction SilentlyContinue)) {
    Write-Host "Installing WiX Toolset CLI (4.0.6) via dotnet tool..." -ForegroundColor Yellow
    & $DotnetExe tool install --global wix --version 4.0.6
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to install WiX Toolset CLI"
    }
}

$AppPublishDir = "$RepoRoot\src-native\DeskInbox\bin\PublishMsi"
$DistDir = "$RepoRoot\dist"
$WxsPath = "$RepoRoot\src-native\DeskInbox.Installer\DeskInbox.wxs"
$HarvestedWxsPath = "$RepoRoot\src-native\DeskInbox\bin\HarvestedFiles.wxs"
$IconPath = "$RepoRoot\src-tauri\icons\icon.ico"

if (Test-Path $AppPublishDir) { Remove-Item -Recurse -Force $AppPublishDir }
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

# 1. Publish DeskInbox app (Classic desktop build, DESKINBOX_STORE_BUILD=0)
$env:DESKINBOX_STORE_BUILD = "0"
Write-Host "[1/4] Publishing DeskInbox desktop application (win-x64)..."
& $DotnetExe publish "$RepoRoot\src-native\DeskInbox\DeskInbox.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -o $AppPublishDir

if ($LASTEXITCODE -ne 0) {
    throw "Failed to publish DeskInbox.csproj"
}

# 2. Generate WiX v4 component fragment for published files
Write-Host "[2/4] Generating WiX file manifest..."
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">')
[void]$sb.AppendLine('  <Fragment>')
[void]$sb.AppendLine('    <ComponentGroup Id="AppFiles">')

$dirCounter = 0
$fileCounter = 0
$dirMap = @{ "" = "INSTALLFOLDER" }

$allDirs = Get-ChildItem -Path $AppPublishDir -Directory -Recurse | Sort-Object FullName
if ($allDirs.Count -gt 0) {
    # Ensure nested directories are declared under INSTALLFOLDER
}

# Build directory hierarchy XML and file components
$allFiles = Get-ChildItem -Path $AppPublishDir -File -Recurse | Sort-Object FullName
$subDirs = New-Object System.Collections.Generic.HashSet[string]
foreach ($f in $allFiles) {
    $relDir = $f.DirectoryName.Substring($AppPublishDir.Length).TrimStart('\')
    if ($relDir -ne "") {
        $parts = $relDir.Split('\')
        $acc = ""
        foreach ($p in $parts) {
            $acc = if ($acc -eq "") { $p } else { "$acc\$p" }
            [void]$subDirs.Add($acc)
        }
    }
}

$sortedSubDirs = $subDirs | Sort-Object { $_.Split('\').Count }, { $_ }
foreach ($sd in $sortedSubDirs) {
    $dirCounter++
    $dirId = "DIR_$dirCounter"
    $dirMap[$sd] = $dirId
}

foreach ($f in $allFiles) {
    $fileCounter++
    $relDir = $f.DirectoryName.Substring($AppPublishDir.Length).TrimStart('\')
    $dirId = $dirMap[$relDir]
    $compId = "CMP_File_$fileCounter"
    $fileId = "FIL_File_$fileCounter"
    $escSource = [System.Security.SecurityElement]::Escape($f.FullName)
    $escRelPath = [System.Security.SecurityElement]::Escape($f.FullName.Substring($AppPublishDir.Length).TrimStart('\'))
    [void]$sb.AppendLine("      <Component Id=`"$compId`" Directory=`"$dirId`" Guid=`"*`">")
    [void]$sb.AppendLine("        <File Id=`"$fileId`" Source=`"$escSource`" KeyPath=`"yes`" />")
    [void]$sb.AppendLine("      </Component>")
}

[void]$sb.AppendLine('    </ComponentGroup>')

# Emit nested Directory elements under INSTALLFOLDER
if ($sortedSubDirs.Count -gt 0) {
    [void]$sb.AppendLine('    <DirectoryRef Id="INSTALLFOLDER">')
    function Write-SubDirs($parentRel, $indent) {
        $children = $sortedSubDirs | Where-Object {
            if ($parentRel -eq "") { -not $_.Contains('\') }
            else { $_.StartsWith("$parentRel\") -and ($_.Substring($parentRel.Length + 1).Contains('\') -eq $false) }
        }
        foreach ($c in $children) {
            $cid = $dirMap[$c]
            $cname = [System.Security.SecurityElement]::Escape((Split-Path -Leaf $c))
            [void]$sb.AppendLine("$indent<Directory Id=`"$cid`" Name=`"$cname`">")
            Write-SubDirs $c "$indent  "
            [void]$sb.AppendLine("$indent</Directory>")
        }
    }
    Write-SubDirs "" "      "
    [void]$sb.AppendLine('    </DirectoryRef>')
}

[void]$sb.AppendLine('  </Fragment>')
[void]$sb.AppendLine('</Wix>')

[System.IO.File]::WriteAllText($HarvestedWxsPath, $sb.ToString(), [System.Text.Encoding]::UTF8)

# 3. Build MSI via WiX Toolset
$OutMsiPrimary = "$DistDir\DeskInbox-Setup-x64.msi"
$OutMsiVersioned = "$DistDir\DeskInbox_1.0.0_x64.msi"

if (Test-Path $OutMsiPrimary) { Remove-Item -Force $OutMsiPrimary }
if (Test-Path $OutMsiVersioned) { Remove-Item -Force $OutMsiVersioned }

Write-Host "[3/4] Compiling Windows Installer (.msi) via WiX..."
& $WixExe build $WxsPath $HarvestedWxsPath `
    -arch x64 `
    -d "IconPath=$IconPath" `
    -o $OutMsiPrimary

if ($LASTEXITCODE -ne 0 -or -not (Test-Path $OutMsiPrimary)) {
    throw "Failed to build MSI installer"
}

Copy-Item -Path $OutMsiPrimary -Destination $OutMsiVersioned -Force

# 4. Optional Code Signing
Write-Host "[4/4] Checking code-signing credentials..."
if (-not [string]::IsNullOrWhiteSpace($env:WINDOWS_CERT_PATH) -and (Test-Path $env:WINDOWS_CERT_PATH)) {
    $SignTool = Get-ChildItem -Path "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $SignTool) {
        $SignTool = Get-ChildItem -Path "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    }
    if ($SignTool) {
        Write-Host "Signing MSI with certificate at $env:WINDOWS_CERT_PATH..."
        & $SignTool.FullName sign /fd SHA256 /f $env:WINDOWS_CERT_PATH /p $env:WINDOWS_CERT_PASSWORD /tr http://timestamp.digicert.com /td SHA256 $OutMsiPrimary $OutMsiVersioned
    }
} else {
    Write-Host "WARNING: WINDOWS_CERT_PATH not set — produced unsigned .msi installer." -ForegroundColor Yellow
}

$SizeBytes = (Get-Item $OutMsiPrimary).Length
$SizeMB = [Math]::Round($SizeBytes / 1MB, 2)
Write-Host "SUCCESS: Built $OutMsiPrimary ($SizeBytes bytes / $SizeMB MB)" -ForegroundColor Green
Write-Host "SUCCESS: Built $OutMsiVersioned ($SizeBytes bytes / $SizeMB MB)" -ForegroundColor Green
