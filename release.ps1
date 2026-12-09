# Builds what goes on a GitHub release into dist\:
#   EnterTray-<version>.zip         the exe, README and LICENSE, to run from any folder
#   EnterTray-Setup-<version>.exe   the installer
# With -Publish it also creates the release v<version> on GitHub with both attached (needs gh);
# -WhatsNew adds a "What's new" paragraph at the top of its notes.
# The version is set in EnterTray.cs.
param([switch]$Publish, [string]$WhatsNew, [string]$InnoCompiler)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'installer\find-inno.ps1')

& (Join-Path $PSScriptRoot 'build.ps1')
$exe = Join-Path $PSScriptRoot 'EnterTray.exe'
$version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$zip = Join-Path $dist "EnterTray-$version.zip"
Compress-Archive -Force -DestinationPath $zip -LiteralPath $exe, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'LICENSE')

if (!$InnoCompiler) { $InnoCompiler = Find-InnoCompiler }
& $InnoCompiler /Qp (Join-Path $PSScriptRoot 'installer\EnterTray.iss')
if ($LASTEXITCODE -ne 0) { throw "The installer did not build (ISCC exit code $LASTEXITCODE)." }
$setup = Join-Path $dist "EnterTray-Setup-$version.exe"

Get-Item -LiteralPath $zip, $setup | Select-Object Name, Length

if ($Publish) {
    $tag = "v$version"
    $notes = @"
Two ways to get Enter Tray $version. Both need Windows 10 (1703) or later and nothing else.

- **EnterTray-Setup-$version.exe**: installs for you alone, no administrator prompt. Adds a Start menu entry, an uninstaller in Settings > Apps, and optionally Start with Windows.
- **EnterTray-$version.zip**: just the program. Unzip it anywhere and run EnterTray.exe.

Neither file is code-signed yet, so Windows SmartScreen may warn the first time: choose **More info**, then **Run anyway**.
"@
    if ($WhatsNew) { $notes = "## What's new`n`n$WhatsNew`n`n## Download`n`n" + $notes }
    gh release create $tag $setup $zip --title "Enter Tray $version" --notes $notes
    if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
}
