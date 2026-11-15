# Captures 4 Store screenshots at 1920x1080 from the running DeskInbox UI (Dark + Light themes)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$storeDir = Join-Path $root "store"
$srcIndex = Join-Path $root "src\index.html"
$fileUrl = "file:///" + ($srcIndex -replace "\\", "/")

New-Item -ItemType Directory -Force -Path $storeDir | Out-Null

$chrome = "$env:LOCALAPPDATA\ms-playwright\chromium-1248\chrome-win64\chrome.exe"
if (-not (Test-Path $chrome)) {
    $edge = "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
    if (Test-Path $edge) { $chrome = $edge }
}

$shots = @(
    @{ Name = "screenshot-1-inbox-dark.png"; Url = "$fileUrl?theme=dark" },
    @{ Name = "screenshot-2-inbox-light.png"; Url = "$fileUrl?theme=light" }
)

foreach ($s in $shots) {
    $out = Join-Path $storeDir $s.Name
    Start-Process -FilePath $chrome -ArgumentList @(
        "--headless=new",
        "--disable-gpu",
        "--hide-scrollbars",
        "--window-size=1920,1080",
        "--virtual-time-budget=2500",
        "--screenshot=$out",
        $s.Url
    ) -Wait -NoNewWindow 2>$null
    Write-Host "[OK] Captured $out"
}
