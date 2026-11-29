<#
.SYNOPSIS
    Initialize git repo and push to GitHub for automated builds
.DESCRIPTION
    Run this script ONCE to set up the repository. Then go to GitHub Actions tab to trigger builds.
#>

param(
    [Parameter(Mandatory=$true)]
    [string]$RepoName,

    [Parameter(Mandatory=$true)]
    [string]$GitHubUsername,

    [string]$Description = "Network Condition Simulator for ROB RUN research"
)

$projectPath = "C:\WINDOWS\system32\NetworkConditionSimulator"

Write-Host "=== GitHub Repo Setup ===" -ForegroundColor Cyan
Write-Host "Repo: $GitHubUsername/$RepoName" -ForegroundColor Yellow

cd $projectPath

# Initialize git if needed
if (-not (Test-Path ".git")) {
    Write-Host "Initializing git repository..." -ForegroundColor Yellow
    git init
    git checkout -b main
} else {
    Write-Host "Git repository already exists" -ForegroundColor Green
}

# Create .gitignore
$gitignore = @"
# Build outputs
bin/
obj/
publish/

# IDE
.vs/
*.user
*.suo

# OS
Thumbs.db
Desktop.ini

# Secrets (never commit)
*.pfx
*.snk
"@
$gitignore | Out-File -Encoding UTF8 ".gitignore"
Write-Host "Created .gitignore" -ForegroundColor Green

# Add all files
Write-Host "Adding files..." -ForegroundColor Yellow
git add .

# Commit
Write-Host "Committing..." -ForegroundColor Yellow
git commit -m "Initial commit: Network Condition Simulator for ROB RUN research"

# Add remote
$remoteUrl = "https://github.com/$GitHubUsername/$RepoName.git"
Write-Host "Adding remote: $remoteUrl" -ForegroundColor Yellow
git remote remove origin 2>$null
git remote add origin $remoteUrl

# Push
Write-Host "Pushing to GitHub..." -ForegroundColor Yellow
Write-Host "You may be prompted for GitHub credentials (use Personal Access Token)" -ForegroundColor Cyan
git push -u origin main

if ($LASTEXITCODE -eq 0) {
    Write-Host "`n=== SUCCESS! ===" -ForegroundColor Green
    Write-Host "Repo: https://github.com/$GitHubUsername/$RepoName" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "Next steps:" -ForegroundColor Yellow
    Write-Host "1. Go to: https://github.com/$GitHubUsername/$RepoName/actions"
    Write-Host "2. Click 'Build Windows x64' workflow"
    Write-Host "3. Click 'Run workflow' → 'Run workflow' button"
    Write-Host "4. Wait ~3 minutes for build"
    Write-Host "5. Click the completed run → Download 'NetworkConditionSimulator-win-x64' artifact"
    Write-Host ""
    Write-Host "For releases with download links:" -ForegroundColor Yellow
    Write-Host "  - In Actions, run workflow with 'Create Release' checked"
    Write-Host "  - Or create a tag: git tag v1.0.0 && git push --tags"
} else {
    Write-Host "`n=== PUSH FAILED ===" -ForegroundColor Red
    Write-Host "Common fixes:" -ForegroundColor Yellow
    Write-Host "  - Create repo first: https://github.com/new"
    Write-Host "  - Use Personal Access Token (not password): https://github.com/settings/tokens"
    Write-Host "  - Token needs 'repo' scope"
}