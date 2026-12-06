<#
.SYNOPSIS
  Releases Hopdrop for Windows: a "chore(release): windows-v<version>" commit,
  tagged windows-v<version>, pushed to main. The tag starts
  .github/workflows/release-windows.yml, which builds and publishes the release.

.EXAMPLE
  scripts/release-windows.ps1 0.1.2
  scripts/release-windows.ps1 0.2.0-beta.1     # a pre-release

  Write the "## <version>" section of windows/CHANGELOG.md first; the script
  commits it (with anything else already staged) as the release commit.
#>
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string]$Version
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tag = "windows-v$Version"
$changelog = 'windows/CHANGELOG.md'

# Not named "Git": PowerShell names ignore case, so a function Git would call itself.
function Invoke-Git { $ErrorActionPreference = 'Continue'; & git.exe -C $root @args; if ($LASTEXITCODE -ne 0) { throw "git $args failed" } }

if ((Invoke-Git rev-parse --abbrev-ref HEAD) -ne 'main') { throw 'Release from main.' }
Invoke-Git fetch --quiet origin main --tags
if ((Invoke-Git rev-list --count HEAD..origin/main) -ne '0') { throw 'main is behind origin/main: pull first.' }
if (git -C $root tag -l $tag) { throw "$tag already exists." }

$notes = Get-Content (Join-Path $root $changelog) -Raw
if ($notes -notmatch "(?m)^## \[?$([regex]::Escape($Version))\]?\s*$") {
    throw "$changelog has no '## $Version' section: write what changed first."
}
# Only the changelog and what was staged on purpose go into the release commit.
$other = git -C $root status --porcelain | Where-Object { $_ -notmatch [regex]::Escape($changelog) -and $_ -notmatch '^\?\?' -and $_ -match '^.[^ ]' }
if ($other) { throw "Uncommitted changes besides the changelog:`n$($other -join "`n")" }

Invoke-Git add $changelog
Invoke-Git commit --allow-empty -m "chore(release): $tag"
Invoke-Git tag $tag
Invoke-Git push origin main
Invoke-Git push origin $tag
Write-Host "Pushed $tag. Building: https://github.com/hopdropapp/hopdrop/actions/workflows/release-windows.yml"
