# Builds a Windows release into dist\:
#   List2DiGiCo-<version>-win-x64-portable.zip   unzip anywhere and run (rule files live next to the exe)
#   List2DiGiCo-<version>-Setup.exe              per-user installer (Start menu, optional desktop shortcut, .l2dg, uninstaller)
# Needs the .NET 8 SDK (for the app) and the .NET Framework 4 compiler that ships with Windows (for the setup).
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = Split-Path $here
$app  = Join-Path $root 'List2DiGiCo.App'
$dist = Join-Path $root 'dist'
$version = ([xml](Get-Content (Join-Path $app 'List2DiGiCo.App.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'no <Version> in List2DiGiCo.App.csproj' }
Write-Host "List2DiGiCo $version"

$work = Join-Path $dist 'work'
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory -Force $work | Out-Null

# 1. the app: one self-contained exe plus config\ and templates\
$pub = Join-Path $work 'List2DiGiCo'
& dotnet publish (Join-Path $app 'List2DiGiCo.App.csproj') -c Release -r win-x64 -o $pub -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
Get-ChildItem $pub -Filter *.pdb | Remove-Item
$readme = @"
List2DiGiCo $version
From a band's input / output list (PDF, Excel, CSV) to a DiGiCo Quantum showfile (.ses).

Start: List2DiGiCo.exe
Rule files (mic library, instruments, stagebox models): config\*.txt next to the exe. Edit them, or use Build in the app.
Logs: %LOCALAPPDATA%\List2DiGiCo\logs
"@
[IO.File]::WriteAllText((Join-Path $pub 'README.txt'), $readme.Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding($false)))

Add-Type -AssemblyName System.IO.Compression.FileSystem
function Zip($dir, $zip, $withFolder) {
  if (Test-Path $zip) { Remove-Item $zip }
  [IO.Compression.ZipFile]::CreateFromDirectory($dir, $zip, [IO.Compression.CompressionLevel]::Optimal, $withFolder)
}

# 2. portable zip (a List2DiGiCo folder inside)
$portable = Join-Path $dist "List2DiGiCo-$version-win-x64-portable.zip"
Zip $pub $portable $true

# 3. setup: Uninstall.exe first (embedded into Setup.exe), then Setup.exe with the app as payload
$fw  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$refs = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', "/r:$fw\System.IO.Compression.dll", "/r:$fw\System.IO.Compression.FileSystem.dll")
$icon = Join-Path $app 'Assets\app.ico'
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', "/win32icon:$icon", "/win32manifest:$here\app.manifest") + $refs
$uninst = Join-Path $work 'Uninstall.exe'
& $csc @common /define:UNINSTALLER "/out:$uninst" "$here\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw 'uninstaller build failed' }
$payload = Join-Path $work 'payload.zip'
Zip $pub $payload $false
[IO.File]::WriteAllText((Join-Path $work 'version.txt'), $version)
$setup = Join-Path $dist "List2DiGiCo-$version-Setup.exe"
# an earlier build can be held open for a moment (virus scan, Explorer preview)
for ($i = 0; $i -lt 10 -and (Test-Path $setup); $i++) { try { Remove-Item $setup -ErrorAction Stop } catch { Start-Sleep 2 } }
& $csc @common "/out:$setup" "/resource:$payload,payload.zip" "/resource:$uninst,uninstall.bin" "/resource:$work\version.txt,version.txt" "$here\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw 'setup build failed' }

Remove-Item -Recurse -Force $work
Get-ChildItem $dist -File | ForEach-Object { '{0}  {1:N1} MB' -f $_.Name, ($_.Length / 1MB) }
