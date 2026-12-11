$ErrorActionPreference = 'Stop'
if (Get-Process EnterTray -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $PSScriptRoot 'EnterTray.exe') }) {
    throw 'Exit Enter Tray from its tray menu before rebuilding.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /optimize+ /warnaserror+ /langversion:5 "/out:$PSScriptRoot\EnterTray.exe" "/win32icon:$PSScriptRoot\EnterTray.ico" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll "$PSScriptRoot\EnterTray.cs" "$PSScriptRoot\UpdateRelease.cs"
if ($LASTEXITCODE -ne 0) { throw 'Enter Tray build failed.' }
