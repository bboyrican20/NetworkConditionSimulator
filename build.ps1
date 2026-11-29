<#
.SYNOPSIS
    Build script for Network Condition Simulator
.DESCRIPTION
    Builds the project in Release mode for x64
#>

param(
    [switch]$Clean,
    [switch]$Run
)

$projectPath = "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.csproj"
$outputPath = "C:\WINDOWS\system32\NetworkConditionSimulator\bin\Release\net8.0-windows"

Write-Host "=== Network Condition Simulator Build ===" -ForegroundColor Cyan

if ($Clean) {
    Write-Host "Cleaning previous builds..." -ForegroundColor Yellow
    if (Test-Path "$outputPath") {
        Remove-Item -Recurse -Force "$outputPath" -ErrorAction SilentlyContinue
    }
    if (Test-Path "C:\WINDOWS\system32\NetworkConditionSimulator\bin") {
        Remove-Item -Recurse -Force "C:\WINDOWS\system32\NetworkConditionSimulator\bin" -ErrorAction SilentlyContinue
    }
    if (Test-Path "C:\WINDOWS\system32\NetworkConditionSimulator\obj") {
        Remove-Item -Recurse -Force "C:\WINDOWS\system32\NetworkConditionSimulator\obj" -ErrorAction SilentlyContinue
    }
}

Write-Host "Restoring NuGet packages..." -ForegroundColor Yellow
dotnet restore $projectPath

if ($LASTEXITCODE -ne 0) {
    Write-Host "Restore failed!" -ForegroundColor Red
    exit 1
}

Write-Host "Building Release x64..." -ForegroundColor Yellow
dotnet build $projectPath -c Release -r win-x64 --no-restore

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed!" -ForegroundColor Red
    exit 1
}

Write-Host "Build successful!" -ForegroundColor Green
Write-Host "Output: $outputPath\NetworkConditionSimulator.exe" -ForegroundColor Cyan

# Verify WinDivert files are copied
$windivertDll = "$outputPath\WinDivert.dll"
$windivertSys = "$outputPath\WinDivert64.sys"

if (Test-Path $windivertDll) {
    Write-Host "WinDivert.dll: FOUND" -ForegroundColor Green
} else {
    Write-Host "WinDivert.dll: MISSING (copy manually from NuGet cache)" -ForegroundColor Red
}

if (Test-Path $windivertSys) {
    Write-Host "WinDivert64.sys: FOUND" -ForegroundColor Green
} else {
    Write-Host "WinDivert64.sys: MISSING (copy manually from NuGet cache)" -ForegroundColor Red
}

if ($Run) {
    Write-Host "Starting application..." -ForegroundColor Cyan
    Start-Process -FilePath "$outputPath\NetworkConditionSimulator.exe" -Verb RunAs -Wait
}