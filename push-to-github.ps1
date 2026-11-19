# Pushes the current Unity project to https://github.com/gavinok29-bit/GNG1103 using Git LFS.
# Close Unity first, then in PowerShell:
#   cd C:\Users\gavin\GNG1103
#   powershell -ExecutionPolicy Bypass -File .\push-to-github.ps1

Set-Location $PSScriptRoot
function Check($msg) { if ($LASTEXITCODE -ne 0) { Write-Host "`nFAILED: $msg" -ForegroundColor Red; exit 1 } }

git --version | Out-Null;  Check "Git is not installed (https://git-scm.com/download/win)"
git lfs version | Out-Null; Check "Git LFS is not installed (https://git-lfs.com)"

# Keep this script out of the repo
if (-not (Select-String -Quiet -Path .git\info\exclude -Pattern "push-to-github.ps1" -SimpleMatch)) {
  Add-Content .git\info\exclude "push-to-github.ps1"
}

Write-Host "`n== Enabling Git LFS" -ForegroundColor Cyan
git lfs install; Check "git lfs install"

Write-Host "`n== Checking GitHub for newer commits" -ForegroundColor Cyan
git fetch origin main; Check "git fetch"
$behind = [int](git rev-list --count HEAD..origin/main)

Write-Host "`n== Staging project and moving big files into LFS" -ForegroundColor Cyan
git add .gitattributes
git add --renormalize .; Check "renormalize"
git add -A; Check "git add"
$count = (git lfs ls-files | Measure-Object).Count
Write-Host "  $count files will be stored in LFS"

Write-Host "`n== Committing" -ForegroundColor Cyan
git commit -m "Upload current Unity build; track large assets with Git LFS"
if ($LASTEXITCODE -ne 0) { Write-Host "  Nothing new to commit." }

if ($behind -gt 0) {
  Write-Host "`n== GitHub has $behind newer commit(s); rebasing on top" -ForegroundColor Cyan
  git pull --rebase origin main; Check "git pull (resolve conflicts, then re-run)"
}

Write-Host "`n== Pushing (uploads ~700 MB of LFS files, may take a while)" -ForegroundColor Cyan
git push origin main; Check "git push"

Write-Host "`nDone. Check https://github.com/gavinok29-bit/GNG1103" -ForegroundColor Green
