$ErrorActionPreference = 'Stop'
if (Get-Process MouseReturn -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $PSScriptRoot 'MouseReturn.exe') }) {
    throw 'Exit Mouse Return from its tray menu before rebuilding.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /optimize+ /warnaserror+ /langversion:5 "/out:$PSScriptRoot\MouseReturn.exe" "/win32icon:$PSScriptRoot\MouseReturn.ico" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll "$PSScriptRoot\MouseReturn.cs" "$PSScriptRoot\UpdateRelease.cs"
if ($LASTEXITCODE -ne 0) { throw 'Mouse Return build failed.' }
