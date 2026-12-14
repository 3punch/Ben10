param(
    [string]$UnityExe = "",
    [string]$OutputPath = "",
    [switch]$Zip
)

$ErrorActionPreference = "Stop"
$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

if (-not $UnityExe) {
    $Candidates = @(
        "$env:ProgramFiles\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe",
        "$env:ProgramFiles\Unity\Editor\Unity.exe"
    )
    $HubEditors = "$env:ProgramFiles\Unity\Hub\Editor"
    if (Test-Path $HubEditors) {
        $Latest60003 = Get-ChildItem $HubEditors -Directory -Filter "6000.3.*" |
            Sort-Object Name -Descending | Select-Object -First 1
        if ($Latest60003) {
            $Candidates = @((Join-Path $Latest60003.FullName "Editor\Unity.exe")) + $Candidates
        }
    }
    $UnityExe = $Candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $UnityExe -or -not (Test-Path $UnityExe)) {
    throw "Unity 6000.3 LTS was not found. Pass -UnityExe 'D:\Path\To\Unity.exe' (the editor may be installed on a second drive)."
}
if (-not $OutputPath) {
    $OutputPath = Join-Path $ProjectRoot "Builds\Windows\Ben10-PhaseZero.exe"
}
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
$BuildDir = Split-Path $OutputPath -Parent
$LogDir = Join-Path $ProjectRoot "Builds\Logs"
New-Item -ItemType Directory -Force -Path $BuildDir, $LogDir | Out-Null
$LogPath = Join-Path $LogDir ("windows-build-" + (Get-Date -Format "yyyyMMdd-HHmmss") + ".log")

& $UnityExe `
    -batchmode `
    -nographics `
    -quit `
    -projectPath $ProjectRoot `
    -buildTarget StandaloneWindows64 `
    -executeMethod Ben10.PhaseZero.Editor.PhaseZeroBuild.BuildWindowsFromCommandLine `
    -ben10BuildPath $OutputPath `
    -logFile $LogPath
$ExitCode = $LASTEXITCODE

Write-Host "Unity log: $LogPath"
if ($ExitCode -ne 0) {
    Get-Content $LogPath -Tail 80
    throw "Unity build failed with exit code $ExitCode"
}

$ReportPath = Join-Path $BuildDir "phase-zero-build-report.json"
if (Test-Path $ReportPath) {
    $Report = Get-Content $ReportPath -Raw | ConvertFrom-Json
    Write-Host ("Unity reported size: {0:N2} MiB | Under 5 GiB: {1}" -f $Report.totalMiB, $Report.underFiveGiB)
}
$ShippingFiles = Get-ChildItem $BuildDir -Recurse -File | Where-Object {
    $_.Extension -ne ".zip" -and $_.Extension -ne ".pdb" -and $_.FullName -notlike "*DoNotShip*"
}
$InstalledBytes = ($ShippingFiles | Measure-Object -Property Length -Sum).Sum
$FiveGiB = 5L * 1024L * 1024L * 1024L
Write-Host ("Installed payload: {0:N2} MiB ({1} bytes)" -f ($InstalledBytes / 1MB), $InstalledBytes)
if ($InstalledBytes -ge $FiveGiB) {
    throw "Installed payload exceeds the 5 GiB release budget."
}
if ($Zip) {
    $ZipPath = Join-Path $BuildDir "Ben10-PhaseZero-Windows-x64.zip"
    if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
    $Payload = Get-ChildItem $BuildDir | Where-Object {
        $_.Extension -ne ".zip" -and $_.Extension -ne ".pdb" -and $_.Name -notlike "*DoNotShip*"
    }
    Compress-Archive -Path $Payload.FullName -DestinationPath $ZipPath -CompressionLevel Optimal
    Write-Host "Zip: $ZipPath"
}
