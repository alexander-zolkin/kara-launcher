# Builds out\KaraLauncher.exe with the C# compiler of .NET Framework 4 (it is in every Windows 10/11): one file, with its script font
# and the RT fixes of rtfix\lib inside. -Package makes the release in dist\<version>\:
#   KaraLauncher-<version>.msi   installer for one user (WiX 5: dotnet tool install --global wix --version 5.0.2,
#                                then wix extension add -g WixToolset.UI.wixext/5.0.2 WixToolset.Util.wixext/5.0.2)
#   KaraLauncher.exe             the same launcher without installing: it keeps everything next to itself
#   KaraLauncher-<version>.zip   what launchers 1.2.x update themselves from
#   SHA256SUMS.txt
param([switch]$Package, [string]$Wix = 'wix')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $root 'out'
New-Item -ItemType Directory -Force $out | Out-Null
$res = @("/resource:$root\assets\fonts\Yellowtail-Regular.ttf,fonts.Yellowtail-Regular.ttf")
Get-ChildItem "$root\rtfix\lib\*.dxil" | Sort-Object Name | ForEach-Object { $res += "/resource:$($_.FullName),rtfix.$($_.Name)" }
& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/win32icon:$root\assets\kara-larp.ico" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll `
  /r:System.IO.Compression.FileSystem.dll /r:System.Management.dll @res "/out:$out\KaraLauncher.exe" "$root\src\KaraLauncher.cs" "$root\src\KaraPorts.cs" "$root\src\KaraDlss5.cs"
if ($LASTEXITCODE) { throw "csc failed ($LASTEXITCODE)" }
"built $out\KaraLauncher.exe"
if ($Package) {
  $ver = ([regex]::Match((Get-Content "$root\src\KaraLauncher.cs" -Raw -Encoding UTF8), 'LauncherVersion = "([0-9.]+)"')).Groups[1].Value
  $dist = Join-Path $root "dist\$ver"; $stage = Join-Path $root 'dist\stage\KaraLauncher'
  Remove-Item (Join-Path $root 'dist\stage'), $dist -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $dist, "$stage\fonts" | Out-Null
  Copy-Item "$out\KaraLauncher.exe" $stage; Copy-Item "$root\assets\fonts\*" "$stage\fonts\"; Copy-Item "$root\LICENSE" "$stage\LICENSE.txt"; Copy-Item "$root\README.md" "$stage\README.md"
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [IO.Compression.ZipFile]::CreateFromDirectory((Split-Path $stage), "$dist\KaraLauncher-$ver.zip", [IO.Compression.CompressionLevel]::Optimal, $false)
  Copy-Item "$out\KaraLauncher.exe" "$dist\KaraLauncher.exe"
  & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\installer\make-art.ps1" -Root $root -Out "$out\installer" | Out-Null
  & $Wix build -arch x64 -culture ru-RU -loc "$root\installer\ru-RU.wxl" -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -d "Version=$ver" -d "Root=$root" -d "Exe=$out\KaraLauncher.exe" -d "Art=$out\installer" `
    -o "$dist\KaraLauncher-$ver.msi" "$root\installer\KaraLauncher.wxs"
  if ($LASTEXITCODE) { throw "wix failed ($LASTEXITCODE)" }
  Remove-Item "$dist\*.wixpdb" -ErrorAction SilentlyContinue
  $sums = Get-ChildItem $dist -File | Where-Object Name -ne 'SHA256SUMS.txt' | Sort-Object Name | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name }
  [IO.File]::WriteAllLines("$dist\SHA256SUMS.txt", [string[]]$sums, (New-Object Text.ASCIIEncoding))
  "packaged $dist"; $sums
}