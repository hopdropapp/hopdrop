<#
.SYNOPSIS
  Builds hopdrop-core for Windows as hopdrop_ffi.dll, the C ABI the WinUI app calls.

.EXAMPLE
  scripts/build-core-windows.ps1            # this PC's architecture, release build
  scripts/build-core-windows.ps1 -Debug     # faster to build, for day-to-day work
  scripts/build-core-windows.ps1 -Arch arm64

  Output (not checked in): windows/Hopdrop/Native/<arch>/hopdrop_ffi.dll
#>
param(
    [switch]$Debug,
    [ValidateSet('x64', 'arm64')]
    [string]$Arch = $(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' })
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$target = if ($Arch -eq 'arm64') { 'aarch64-pc-windows-msvc' } else { 'x86_64-pc-windows-msvc' }
$profile = if ($Debug) { 'dev' } else { 'release' }
$dir = if ($Debug) { 'debug' } else { 'release' }

# Install the standard library for the target if it is missing.
if (Get-Command rustup -ErrorAction SilentlyContinue) {
    if (-not ((rustup target list --installed) -contains $target)) { rustup target add $target }
}

Push-Location $root
try {
    # Cargo reports progress on stderr, which Windows PowerShell would treat as an error.
    $ErrorActionPreference = 'Continue'
    cargo build --profile $profile -p hopdrop-ffi --target $target 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { throw "cargo build failed" }
    $ErrorActionPreference = 'Stop'
} finally {
    Pop-Location
}

$out = Join-Path $root "windows/Hopdrop/Native/$Arch"
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item (Join-Path $root "target/$target/$dir/hopdrop_ffi.dll") $out -Force
$pdb = Join-Path $root "target/$target/$dir/hopdrop_ffi.pdb"
if (Test-Path $pdb) { Copy-Item $pdb $out -Force }
Write-Host "hopdrop-core ready: $out"
