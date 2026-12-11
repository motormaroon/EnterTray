# Draws MouseReturn.ico from the same IconArt code the tray icon uses.
# Run it again only if the icon's look changes; build.ps1 uses the saved MouseReturn.ico.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$sources = (Join-Path $PSScriptRoot 'MouseReturn.cs'), (Join-Path $PSScriptRoot 'UpdateRelease.cs')
Add-Type -Path $sources -ReferencedAssemblies System.Drawing, System.Windows.Forms, System.Net.Http, System.Web.Extensions
$artType = [AppDomain]::CurrentDomain.GetAssemblies() | ForEach-Object { $_.GetType('IconArt') } | Where-Object { $_ } | Select-Object -First 1
$draw = $artType.GetMethod('Draw', [Reflection.BindingFlags]'NonPublic, Static')

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = foreach ($size in $sizes) {
    $bitmap = $draw.Invoke($null, @([int]$size))
    $stream = New-Object IO.MemoryStream
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , $stream.ToArray()
}

# ICO layout: a 6-byte header, a 16-byte entry per image, then the PNG data.
$out = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter $out
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $side = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }   # 0 means 256
    $writer.Write([byte]$side); $writer.Write([byte]$side); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write($image) }
$writer.Flush()
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'MouseReturn.ico'), $out.ToArray())
Write-Output "Wrote $(Join-Path $PSScriptRoot 'MouseReturn.ico') ($($sizes -join ', ') px)"
