# Dot-source to get Find-InnoCompiler: the path to Inno Setup 6's ISCC.exe.
function Find-InnoCompiler {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $folders = @("${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6", "$env:LOCALAPPDATA\Programs\Inno Setup 6")
    # Wherever Inno Setup's own installer put it (it may be outside Program Files).
    foreach ($key in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
                     'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
                     'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1') {
        $location = (Get-ItemProperty $key -ErrorAction SilentlyContinue).InstallLocation
        if ($location) { $folders += $location }
    }
    foreach ($folder in $folders) {
        $path = Join-Path $folder 'ISCC.exe'
        if (Test-Path -LiteralPath $path) { return $path }
    }
    throw 'Inno Setup 6 was not found. Install it (winget install JRSoftware.InnoSetup) or pass -InnoCompiler with the path to ISCC.exe.'
}
