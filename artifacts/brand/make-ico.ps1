param(
  [string]$EdgePath = "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
)

$ErrorActionPreference = "Stop"
$brandRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectRoot = Split-Path -Parent (Split-Path -Parent $brandRoot)
$pngDir = Join-Path $brandRoot "png"
New-Item -ItemType Directory -Force -Path $pngDir | Out-Null
$udDir = Join-Path $env:TEMP "edge-headless-icon"
New-Item -ItemType Directory -Force -Path $udDir | Out-Null

function Render([string]$SvgPath, [int]$Size, [string]$OutPng) {
  & $EdgePath --headless=new --disable-gpu --hide-scrollbars `
    --user-data-dir="$udDir" --default-background-color=00000000 `
    --screenshot="$OutPng" "--window-size=$($Size),$($Size)" --timeout=15000 --no-first-run $SvgPath | Out-Null
  Start-Sleep -Milliseconds 800
  if (-not (Test-Path $OutPng)) { throw "render failed: $OutPng" }
}

function Pack-Ico([string]$OutPath, [object[]]$Items) {
  $ms = New-Object System.IO.MemoryStream
  $bw = New-Object System.IO.BinaryWriter($ms)
  $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$Items.Count)
  $offset = 6 + 16 * $Items.Count
  foreach ($it in $Items) {
    $dim = if ($it.Width -ge 256) { [byte]0 } else { [byte]$it.Width }
    $bw.Write($dim); $bw.Write($dim)
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$it.Bytes.Length)
    $bw.Write([UInt32]$offset)
    $offset += $it.Bytes.Length
  }
  foreach ($it in $Items) { $bw.Write($it.Bytes) }
  $bw.Flush()
  [System.IO.File]::WriteAllBytes($OutPath, $ms.ToArray())
  $bw.Dispose(); $ms.Dispose()
}

$full = Join-Path $brandRoot "icon.svg"
$small = Join-Path $brandRoot "icon-small.svg"
$items = @()
foreach ($size in 256,128,64,48) {
  $out = Join-Path $pngDir ("icon-full-{0}.png" -f $size)
  Render $full $size $out
  $items += @{ Width = $size; Bytes = [System.IO.File]::ReadAllBytes($out) }
}
foreach ($size in 32,16) {
  $out =Join-Path $pngDir ("icon-small-{0}.png" -f $size)
  Render $small $size $out
  $items += @{ Width = $size; Bytes = [System.IO.File]::ReadAllBytes($out) }
}

$assetsDir = Join-Path $projectRoot "src\Yijing\Assets"
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null
$icoPath = Join-Path $assetsDir "Yijing.ico"
Pack-Ico $icoPath $items

Add-Type -AssemblyName System.Drawing
$icon = New-Object System.Drawing.Icon($icoPath)
if ($icon.Width -le 0) { throw "ico validation failed" }
$icon.Dispose()
Write-Output ("OK " + $icoPath + " entries=" + $Items.Count + " bytes=" + (Get-Item $icoPath).Length)