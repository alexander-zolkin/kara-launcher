# Builds out\KaraLauncher.exe with the C# compiler of .NET Framework 4 (it is in every Windows 10/11), and the release zip.
param([switch]$Package)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $root 'out'
New-Item -ItemType Directory -Force $out | Out-Null
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/win32icon:$root\assets\kara-larp.ico" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll `
  /r:System.IO.Compression.FileSystem.dll /r:System.Management.dll "/out:$out\KaraLauncher.exe" "$root\src\KaraLauncher.cs"
if ($LASTEXITCODE) { throw "csc failed ($LASTEXITCODE)" }
New-Item -ItemType Directory -Force "$out\fonts" | Out-Null
Copy-Item "$root\assets\fonts\*" "$out\fonts\" -Force
"built $out\KaraLauncher.exe"
if ($Package) {
  $ver = ([regex]::Match((Get-Content "$root\src\KaraLauncher.cs" -Raw), 'LauncherVersion = "([0-9.]+)"')).Groups[1].Value
  $stage = Join-Path $root "dist\stage\KaraLauncher"
  Remove-Item (Join-Path $root 'dist\stage') -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force "$stage\fonts" | Out-Null
  Copy-Item "$out\KaraLauncher.exe" $stage; Copy-Item "$out\fonts\*" "$stage\fonts\"; Copy-Item "$root\LICENSE" "$stage\LICENSE.txt"; Copy-Item "$root\README.md" "$stage\README.md"
  $zip = Join-Path $root "dist\KaraLauncher-$ver.zip"; Remove-Item $zip -ErrorAction SilentlyContinue
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [IO.Compression.ZipFile]::CreateFromDirectory((Split-Path $stage), $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
  "packaged $zip"
}