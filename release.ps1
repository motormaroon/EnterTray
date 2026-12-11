# Builds what goes on a GitHub release into dist\:
#   MouseReturn-<version>.zip         the exe, README and LICENSE, to run from any folder
#   MouseReturn-Setup-<version>.exe   the installer
#   EnterTray-Setup-<version>.exe     the same installer under its old name: copies from before
#                                     the rename to Mouse Return look for this name when they update
# With -Publish it also creates the release v<version> on GitHub with all three attached (needs gh);
# -WhatsNew adds a "What's new" paragraph at the top of its notes.
# The version is set in MouseReturn.cs.
param([switch]$Publish, [string]$WhatsNew, [string]$InnoCompiler)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'installer\find-inno.ps1')

& (Join-Path $PSScriptRoot 'build.ps1')
$exe = Join-Path $PSScriptRoot 'MouseReturn.exe'
$version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$zip = Join-Path $dist "MouseReturn-$version.zip"
Compress-Archive -Force -DestinationPath $zip -LiteralPath $exe, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'LICENSE')

if (!$InnoCompiler) { $InnoCompiler = Find-InnoCompiler }
& $InnoCompiler /Qp (Join-Path $PSScriptRoot 'installer\MouseReturn.iss')
if ($LASTEXITCODE -ne 0) { throw "The installer did not build (ISCC exit code $LASTEXITCODE)." }
$setup = Join-Path $dist "MouseReturn-Setup-$version.exe"
$legacySetup = Join-Path $dist "EnterTray-Setup-$version.exe"
Copy-Item -Force -LiteralPath $setup -Destination $legacySetup

Get-Item -LiteralPath $zip, $setup, $legacySetup | Select-Object Name, Length

if ($Publish) {
    $tag = "v$version"
    $notes = @"
Two ways to get Mouse Return $version. Both need Windows 10 (1703) or later and nothing else.

- **MouseReturn-Setup-$version.exe**: installs for you alone, no administrator prompt. Adds a Start menu entry, an uninstaller in Settings > Apps, and optionally Start with Windows.
- **MouseReturn-$version.zip**: just the program. Unzip it anywhere and run MouseReturn.exe.

Mouse Return used to be called Enter Tray. **EnterTray-Setup-$version.exe** is the same installer under its old name, so Enter Tray can update itself; you don't need to download it.

None of these files is code-signed yet, so Windows SmartScreen may warn the first time: choose **More info**, then **Run anyway**.
"@
    if ($WhatsNew) { $notes = "## What's new`n`n$WhatsNew`n`n## Download`n`n" + $notes }
    gh release create $tag $setup $zip "$legacySetup#EnterTray-Setup-$version.exe (for updating from Enter Tray)" --title "Mouse Return $version" --notes $notes
    if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
}
