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

  If that release fails, commit the fix and run the script again with the same
  version: it moves the tag to the fix and pushes it, so the version is built
  again. A version that was published is never released again.
#>
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string]$Version
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = 'hopdropapp/hopdrop'
$tag = "windows-v$Version"
$changelog = 'windows/CHANGELOG.md'

# Not named "Git": PowerShell names ignore case, so a function Git would call itself.
function Invoke-Git { $ErrorActionPreference = 'Continue'; & git.exe -C $root @args; if ($LASTEXITCODE -ne 0) { throw "git $args failed" } }

if ((Invoke-Git rev-parse --abbrev-ref HEAD) -ne 'main') { throw 'Release from main.' }
Invoke-Git fetch --quiet --force origin main --tags
if ((Invoke-Git rev-list --count HEAD..origin/main) -ne '0') { throw 'main is behind origin/main: pull first.' }

$notes = Get-Content (Join-Path $root $changelog) -Raw
if ($notes -notmatch "(?m)^## \[?$([regex]::Escape($Version))\]?\s*$") {
    throw "$changelog has no '## $Version' section: write what changed first."
}

if (git -C $root tag -l $tag) {
    # Releasing this version again, after a failed run. Publishing is the
    # workflow's last step, so a release that exists went all the way out.
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw 'Releasing a version again needs gh.' }
    if (git -C $root status --porcelain --untracked-files=no) { throw 'Commit the fix first.' }
    if ((Invoke-Git rev-parse "$tag^{commit}") -eq (Invoke-Git rev-parse HEAD)) {
        throw "$tag is already on this commit: commit the fix first."
    }
    & gh release view $tag --repo $repo *> $null
    if ($LASTEXITCODE -eq 0) { throw "$tag is already out. Release the next version instead." }
    if (git -C $root ls-remote --tags origin "refs/tags/$tag") { Invoke-Git push origin ":refs/tags/$tag" }
    Invoke-Git tag -f $tag
    Invoke-Git push origin main
    Invoke-Git push origin $tag
    Write-Host "Pushed $tag again. Building: https://github.com/$repo/actions/workflows/release-windows.yml"
    exit 0
}
# Only the changelog and what was staged on purpose go into the release commit.
$other = git -C $root status --porcelain | Where-Object { $_ -notmatch [regex]::Escape($changelog) -and $_ -notmatch '^\?\?' -and $_ -match '^.[^ ]' }
if ($other) { throw "Uncommitted changes besides the changelog:`n$($other -join "`n")" }

Invoke-Git add $changelog
Invoke-Git commit --allow-empty -m "chore(release): $tag"
Invoke-Git tag $tag
Invoke-Git push origin main
Invoke-Git push origin $tag
Write-Host "Pushed $tag. Building: https://github.com/$repo/actions/workflows/release-windows.yml"
