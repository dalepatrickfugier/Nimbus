<#
  Builds the Nimbus MSI installer.

  One-time prerequisites (no admin required):
    dotnet tool install --global wix --version 5.0.2
    wix extension add -g WixToolset.UI.wixext/5.0.2

  Usage:
    pwsh ./installer/build.ps1              # version taken from Nimbus.csproj
    pwsh ./installer/build.ps1 -Version 1.2.3   # explicit override
#>
param(
    [string]$Configuration = "Release",
    [string]$Version = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root "..\src\Nimbus\Nimbus.csproj"
$app  = Join-Path $root "app"

# Single source of truth: derive the installer version from the app's <Version>
# so the MSI can never drift from the built assembly. -Version overrides.
if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$xml = Get-Content $proj
    $node = $xml.SelectSingleNode("//PropertyGroup/Version")
    if ($null -eq $node -or [string]::IsNullOrWhiteSpace($node.InnerText)) {
        throw "No <Version> found in $proj (and no -Version override given)."
    }
    $Version = $node.InnerText.Trim()
}
$msi = Join-Path $root "Nimbus-$Version.msi"
Write-Host "==> Version: $Version" -ForegroundColor Cyan

Write-Host "==> Publishing Nimbus (framework-dependent, win-x64)..." -ForegroundColor Cyan
dotnet publish $proj -c $Configuration -r win-x64 --self-contained false `
    -p:DebugType=none -p:DebugSymbols=false -o $app

Write-Host "==> Building MSI..." -ForegroundColor Cyan
# -arch x64 makes it a 64-bit package so it installs into the real Program Files
# (not Program Files (x86)) and ProgramFiles64Folder resolves correctly.
# -bindpath so the wxs' relative source paths (icon, license.rtf) resolve regardless
# of the current working directory; -d passes the version into the wxs.
wix build (Join-Path $root "Nimbus.wxs") -arch x64 -bindpath $root -d "Version=$Version" -ext WixToolset.UI.wixext -o $msi
if ($LASTEXITCODE -ne 0) { throw "wix build failed (exit $LASTEXITCODE)" }

Write-Host "==> Done: $msi" -ForegroundColor Green
