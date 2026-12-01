# Builds List2DiGiCo.Cli.exe with the C# compiler that ships with Windows (.NET Framework 4.x) - no SDK needed.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out  = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fw  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object FullName
& $csc /nologo /target:winexe /optimize+ /out:"$out\List2DiGiCo.Cli.exe" `
    /r:System.dll /r:System.Core.dll /r:System.Data.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll `
    /r:"$fw\System.IO.Compression.dll" /r:"$fw\System.IO.Compression.FileSystem.dll" `
    $src
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Copy-Item -Recurse -Force (Join-Path $root 'config') $out
Copy-Item -Recurse -Force (Join-Path $root 'templates') $out
Write-Host "Built $out\List2DiGiCo.Cli.exe"
