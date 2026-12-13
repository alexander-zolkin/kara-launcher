# The installer's pictures in the launcher's colours, and its licence page: out\installer\{banner,dialog}.bmp and license.rtf
param([string]$Root = (Split-Path $PSScriptRoot), [string]$Out = (Join-Path (Split-Path $PSScriptRoot) 'out\installer'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$bg = [Drawing.Color]::FromArgb(13, 13, 18); $accent = [Drawing.Color]::FromArgb(255, 79, 168); $accent2 = [Drawing.Color]::FromArgb(255, 154, 60)
$pfc = New-Object Drawing.Text.PrivateFontCollection; $pfc.AddFontFile((Join-Path $Root 'assets\fonts\Yellowtail-Regular.ttf')); $script = $pfc.Families[0]
function Art([int]$w, [int]$h, [Drawing.Rectangle]$dark, [scriptblock]$draw, [string]$file) {
  $b = New-Object Drawing.Bitmap $w, $h, ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
  $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
  $g.Clear([Drawing.Color]::White)
  $g.FillRectangle((New-Object Drawing.SolidBrush $bg), $dark)
  $lg = New-Object Drawing.Drawing2D.LinearGradientBrush ((New-Object Drawing.Point $dark.Left, $dark.Bottom), (New-Object Drawing.Point $dark.Right, $dark.Bottom), $accent, $accent2)
  $g.FillRectangle($lg, $dark.Left, $dark.Bottom - 4, $dark.Width, 4)
  & $draw $g $dark
  $g.Dispose(); $b.Save($file, [Drawing.Imaging.ImageFormat]::Bmp); $b.Dispose()
}
# the welcome and finish pages: the picture on the left 164 px, the dialog's text on the white rest
Art 493 312 (New-Object Drawing.Rectangle 0, 0, 164, 312) {
  param($g, $r)
  $f1 = New-Object Drawing.Font 'Segoe UI', 30, ([Drawing.FontStyle]::Bold), ([Drawing.GraphicsUnit]::Pixel)
  $f2 = New-Object Drawing.Font $script, 34, ([Drawing.FontStyle]::Regular), ([Drawing.GraphicsUnit]::Pixel)
  $g.DrawString('KARA', $f1, [Drawing.Brushes]::White, 18, 96)
  $g.DrawString('Launcher', $f2, (New-Object Drawing.SolidBrush $accent), 22, 132)
} (Join-Path $Out 'dialog.bmp')
# the other pages' banner: the title on its white left, a small mark at the right
Art 493 58 (New-Object Drawing.Rectangle 423, 0, 70, 58) {
  param($g, $r)
  $f = New-Object Drawing.Font 'Segoe UI', 26, ([Drawing.FontStyle]::Bold), ([Drawing.GraphicsUnit]::Pixel)
  $sf = New-Object Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
  $g.DrawString('K', $f, (New-Object Drawing.SolidBrush $accent), (New-Object Drawing.RectangleF 423, 0, 70, 54), $sf)
} (Join-Path $Out 'banner.bmp')
# GPL-3.0 as RTF for the licence page
$t = [IO.File]::ReadAllText((Join-Path $Root 'LICENSE'))
$t = $t.Replace('\', '\\').Replace('{', '\{').Replace('}', '\}').Replace("`r`n", "`n").Replace("`n", "\par`r`n")
[IO.File]::WriteAllText((Join-Path $Out 'license.rtf'), "{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fnil Segoe UI;}}\fs16`r`n" + $t + "}", (New-Object Text.ASCIIEncoding))
"art in $Out"