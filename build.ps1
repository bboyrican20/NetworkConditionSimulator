<#
.SYNOPSIS
    Build script for Network Condition Simulator
.DESCRIPTION
    Builds the project in Release mode for x64, runs tests, and verifies output
#>

param(
    [switch]$Clean,
    [switch]$Run,
    [switch]$Test,
    [switch]$NoRestore
)

$projectPath = "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.csproj"
$testProjectPath = "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.Tests\NetworkConditionSimulator.Tests.csproj"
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
    if (Test-Path "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.Tests\bin") {
        Remove-Item -Recurse -Force "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.Tests\bin" -ErrorAction SilentlyContinue
    }
    if (Test-Path "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.Tests\obj") {
        Remove-Item -Recurse -Force "C:\WINDOWS\system32\NetworkConditionSimulator\NetworkConditionSimulator.Tests\obj" -ErrorAction SilentlyContinue
    }
}

if (-not $NoRestore) {
    Write-Host "Restoring NuGet packages..." -ForegroundColor Yellow
    dotnet restore $projectPath
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Restore failed!" -ForegroundColor Red
        exit 1
    }

    if (Test-Path $testProjectPath) {
        dotnet restore $testProjectPath
        if ($LASTEXITCODE -ne 0) {
            Write-Host "Test project restore failed!" -ForegroundColor Red
            exit 1
        }
    }
}

Write-Host "Building Release x64..." -ForegroundColor Yellow
dotnet build $projectPath -c Release -r win-x64 --no-restore -p:PlatformTarget=x64

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed!" -ForegroundColor Red
    exit 1
}

Write-Host "Build successful!" -ForegroundColor Green
Write-Host "Output: $outputPath\NetworkConditionSimulator.exe" -ForegroundColor Cyan

# Verify WinDivert files are copied (optional - only for WinDivert backend)
$windivertDll = "$outputPath\WinDivert.dll"
$windivertSys = "$outputPath\WinDivert64.sys"

if (Test-Path $windivertDll) {
    Write-Host "WinDivert.dll: FOUND" -ForegroundColor Green
} else {
    Write-Host "WinDivert.dll: NOT FOUND (optional - only needed for WinDivert backend)" -ForegroundColor Yellow
}

if (Test-Path $windivertSys) {
    Write-Host "WinDivert64.sys: FOUND" -ForegroundColor Green
} else {
    Write-Host "WinDivert64.sys: NOT FOUND (optional - only needed for WinDivert backend)" -ForegroundColor Yellow
}

# Run tests if requested or if test project exists
if ($Test -or (Test-Path $testProjectPath)) {
    Write-Host "`nRunning tests..." -ForegroundColor Yellow
    dotnet test $testProjectPath -c Release --no-restore --logger "trx;LogFileName=test_results.trx" --results-directory ./TestResults

    if ($LASTEXITCODE -ne 0) {
        Write-Host "Tests FAILED!" -ForegroundColor Red
        exit 1
    }
    Write-Host "All tests PASSED!" -ForegroundColor Green
}

if ($Run) {
    Write-Host "`nStarting application..." -ForegroundColor Cyan
    Start-Process -FilePath "$outputPath\NetworkConditionSimulator.exe" -Verb RunAs -Wait
}