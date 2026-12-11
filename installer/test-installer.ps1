# Installs, upgrades and uninstalls a test build of the installer (its own name and id, in
# .installer-validation\) and checks each step. Startup and settings registry values are put back
# afterwards. Exit Mouse Return (or Enter Tray) first: the test starts and closes copies of it.
# -LegacySetup takes an Enter Tray test installer (EnterTray-Setup-Test.exe, built with /DInstallerTest
# before the rename) and first checks that this installer upgrades it.
param([string]$InnoCompiler, [string]$LegacySetup)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root '.installer-validation'
$install = Join-Path $work 'Installed App'   # a space in the path on purpose
$portable = Join-Path $work 'Portable'
$installedExe = Join-Path $install 'MouseReturn.exe'
$legacyExe = Join-Path $install 'EnterTray.exe'

if (Get-Process MouseReturn, EnterTray -ErrorAction SilentlyContinue) { throw 'Exit Mouse Return (or Enter Tray) from its tray menu first: this test starts and closes copies of it.' }
if ($LegacySetup) { $LegacySetup = (Resolve-Path -LiteralPath $LegacySetup).Path }
. (Join-Path $PSScriptRoot 'find-inno.ps1')
if (!$InnoCompiler) { $InnoCompiler = Find-InnoCompiler }
& (Join-Path $root 'build.ps1')
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory -Force -Path $work, $portable | Out-Null
& $InnoCompiler /Qp /DInstallerTest (Join-Path $PSScriptRoot 'MouseReturn.iss')
if ($LASTEXITCODE -ne 0) { throw 'The test installer did not build.' }
$setup = Join-Path $root 'dist\MouseReturn-Setup-Test.exe'

# The startup entry and settings keep their Enter Tray names (see MouseReturn.cs).
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$originalRun = (Get-Item $runKey).GetValue('EnterTray')
$settingsBackup = Join-Path $work 'settings.reg'
$hadSettings = Test-Path HKCU:\Software\EnterTray
if ($hadSettings) { reg export HKCU\Software\EnterTray $settingsBackup /y | Out-Null }
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\EnterTray-Installer-Test_is1'
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Mouse Return Installer Test.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Mouse Return Installer Test.lnk'
$legacyStartMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Enter Tray Installer Test.lnk'
$legacyDesktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Enter Tray Installer Test.lnk'
$expectedRun = '"' + $installedExe + '" --startup'
$checks = New-Object System.Collections.Generic.List[string]

function Check([bool]$ok, [string]$what) { if (!$ok) { throw "FAILED: $what" }; $checks.Add($what) }
function Run-Value { (Get-Item $runKey).GetValue('EnterTray') }
function Copies([string]$exe) { @(Get-Process MouseReturn, EnterTray -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) }
function Wait-For([scriptblock]$condition) {
    for ($i = 0; $i -lt 30; $i++) { if (& $condition) { return $true }; Start-Sleep -Milliseconds 200 }
    return $false
}
# Wait for the process itself, not with Start-Process -Wait: in PowerShell 7 that also waits for
# everything the process started, and an update restarts Mouse Return, which keeps running.
function Run-Setup([string]$path, [string[]]$arguments) {
    $process = Start-Process $path -ArgumentList $arguments -PassThru
    $process.WaitForExit()
    return $process.ExitCode
}
function Install([string]$tasks, [string]$log, [string]$from = $setup) {
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$install`"", "/LOG=`"$(Join-Path $work $log)`"")
    if ($tasks -ne 'inherit') { $arguments += $tasks }
    $code = Run-Setup $from $arguments
    if ($code -ne 0) { throw "Install ($log) failed with exit code $code." }
}
function Uninstall {
    $uninstaller = Join-Path $install 'unins000.exe'
    if (!(Test-Path -LiteralPath $uninstaller)) { return }
    $code = Run-Setup $uninstaller @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')
    if ($code -ne 0) { throw "Uninstall failed with exit code $code." }
    # The uninstaller hands the last of its work to a copy of itself; wait for the files to go.
    Wait-For { !(Test-Path -LiteralPath $uninstaller) } | Out-Null
}

try {
    if ($LegacySetup) {
        Install '/TASKS=autostart,desktopicon' 'legacy-install.log' $LegacySetup
        Check ((Test-Path -LiteralPath $legacyExe) -and (Test-Path -LiteralPath $legacyStartMenu)) 'the Enter Tray installer installs Enter Tray'
        Start-Process $legacyExe -ArgumentList '--startup'
        Check (Wait-For { (Copies $legacyExe).Count -eq 1 }) 'Enter Tray starts'
        Install 'inherit' 'upgrade-from-enter-tray.log'
        Check (Wait-For { (Copies $legacyExe).Count -eq 0 -and (Copies $installedExe).Count -eq 1 }) 'upgrading from Enter Tray closes it and starts Mouse Return'
        Check (!(Test-Path -LiteralPath $legacyExe)) 'upgrading from Enter Tray removes EnterTray.exe'
        Check ((Run-Value) -eq $expectedRun) 'upgrading from Enter Tray points Start with Windows at Mouse Return'
        Check (!(Test-Path -LiteralPath $legacyStartMenu) -and !(Test-Path -LiteralPath $legacyDesktop)) 'upgrading from Enter Tray removes its shortcuts'
        $shell = New-Object -ComObject WScript.Shell
        Check ($shell.CreateShortcut($startMenu).TargetPath -eq $installedExe -and (Test-Path -LiteralPath $desktop)) 'upgrading from Enter Tray adds Mouse Return shortcuts in their place'
        Check (@(Get-ChildItem -LiteralPath $install -Filter 'unins*.exe').Count -eq 1) 'upgrading from Enter Tray keeps a single uninstaller'
        Uninstall
        Check (!(Test-Path $uninstallKey)) 'the upgraded install uninstalls'
    }

    Install '/TASKS=autostart,desktopicon' 'install.log'
    Check ((Get-FileHash $installedExe).Hash -eq (Get-FileHash (Join-Path $root 'MouseReturn.exe')).Hash) 'installs the built exe'
    Check ((Test-Path -LiteralPath (Join-Path $install 'README.md')) -and (Test-Path -LiteralPath (Join-Path $install 'LICENSE.txt'))) 'installs the README and LICENSE'
    Check ((Run-Value) -eq $expectedRun) 'Start with Windows entry is the quoted path with --startup, as the app writes it'
    Check ((Get-ItemProperty $uninstallKey).DisplayVersion -eq (Get-Item $installedExe).VersionInfo.ProductVersion) 'registers an uninstaller with the exe version'
    $shell = New-Object -ComObject WScript.Shell
    Check ($shell.CreateShortcut($startMenu).TargetPath -eq $installedExe) 'Start menu shortcut points at the installed exe'
    Check (Test-Path -LiteralPath $desktop) 'desktop shortcut when asked for'

    Start-Process $installedExe -ArgumentList '--startup'
    Check (Wait-For { (Copies $installedExe).Count -eq 1 }) 'installed copy starts'
    $before = (Copies $installedExe)[0].Id
    Install 'inherit' 'upgrade.log'
    Check (Wait-For { $c = Copies $installedExe; $c.Count -eq 1 -and $c[0].Id -ne $before }) 'upgrade closes the running copy and starts the new one'
    Check ((Run-Value) -eq $expectedRun) 'upgrade keeps Start with Windows'

    foreach ($startupArg in '--startup-visible', '--startup-minimized') {
        $command = ('"' + $installedExe + '" ' + $startupArg)
        Set-ItemProperty $runKey -Name EnterTray -Value $command
        Install 'inherit' ("upgrade" + $startupArg + ".log")
        Check ((Run-Value) -eq $command) "upgrade keeps the $startupArg display mode"
    }

    Install '/TASKS=' 'autostart-off.log'
    Check ($null -eq (Run-Value)) 'unticking Start with Windows removes the entry'

    Set-ItemProperty $runKey -Name EnterTray -Value $expectedRun
    Install 'inherit' 'upgrade-after-enabling-autostart-in-tray.log'
    Check ((Run-Value) -eq $expectedRun) 'upgrade keeps startup enabled from the tray after Setup left it off'
    Install '/TASKS=autostart' 'autostart-on.log'
    Remove-ItemProperty $runKey -Name EnterTray
    Install 'inherit' 'upgrade-after-disabling-autostart-in-tray.log'
    Check ($null -eq (Run-Value)) 'upgrade keeps startup disabled from the tray after Setup had it on'

    Copy-Item (Join-Path $root 'MouseReturn.exe') $portable
    $portableExe = Join-Path $portable 'MouseReturn.exe'
    # As if MouseReturn.exe had replaced EnterTray.exe in this folder.
    Set-Content -LiteralPath (Join-Path $portable 'EnterTray.settings.json') -Value '{"Mode":2,"Theme":1,"X":120,"Y":80}'
    & $installedExe --exit; Wait-For { (Copies $installedExe).Count -eq 0 } | Out-Null
    Start-Process $portableExe -ArgumentList '--startup'
    Check (Wait-For { (Copies $portableExe).Count -eq 1 }) 'a copy from another folder starts'
    $portableSettings = Join-Path $portable 'MouseReturn.settings.json'
    Check ((Wait-For { Test-Path -LiteralPath $portableSettings }) -and (Get-Content -Raw -LiteralPath $portableSettings | ConvertFrom-Json).Mode -eq 2) 'a portable copy takes over the settings Enter Tray left beside it'
    Install '/TASKS=autostart' 'over-portable.log'
    Check (Wait-For { (Copies $portableExe).Count -eq 0 }) 'installer closes a running copy from another folder'

    Check (Wait-For { (Copies $installedExe).Count -eq 1 }) 'and starts the installed one in its place'
    Set-ItemProperty $runKey -Name EnterTray -Value ('"' + $installedExe + '" --startup-minimized')
    Uninstall
    Check ((Copies $installedExe).Count -eq 0) 'uninstall closes the running copy'
    Check (!(Test-Path -LiteralPath $installedExe) -and !(Test-Path $uninstallKey)) 'uninstall removes the exe and its registration'
    Check (!(Test-Path -LiteralPath $startMenu) -and !(Test-Path -LiteralPath $desktop)) 'uninstall removes the shortcuts'
    Check ($null -eq (Run-Value)) 'uninstall removes its Start with Windows entry'

    Install '/TASKS=autostart' 'reinstall.log'
    $foreign = '"D:\Somewhere Else\MouseReturn.exe" --startup'
    Set-ItemProperty $runKey -Name EnterTray -Value $foreign
    Uninstall
    Check ((Run-Value) -eq $foreign) "uninstall leaves another copy's Start with Windows entry alone"

    "PASS ($($checks.Count) checks):"
    $checks | ForEach-Object { "  - $_" }
} finally {
    try { Uninstall } catch { Write-Warning $_ }
    Get-Process MouseReturn, EnterTray -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$work\*" } | Stop-Process -Force
    if ($null -eq $originalRun) { Remove-ItemProperty $runKey -Name EnterTray -ErrorAction SilentlyContinue }
    else { Set-ItemProperty $runKey -Name EnterTray -Value $originalRun }
    if (Test-Path HKCU:\Software\EnterTray) { Remove-Item -Recurse HKCU:\Software\EnterTray }
    if ($hadSettings) { reg import $settingsBackup 2>&1 | Out-Null }
}
