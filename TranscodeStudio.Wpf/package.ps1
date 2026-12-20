# Transcode Studio 兼容版（.NET Framework 4.8 / WPF）一键打包
# 用法：
#   powershell -ExecutionPolicy Bypass -File package.ps1
#   powershell -File package.ps1 -Version 1.0.1 -SkipInstaller
#   powershell -File package.ps1 -PartLimitMB 90

param(
    [string]$Version = "1.0.0",
    [string]$FfmpegBin = "D:\ffmpeg-shared\bin",
    [string]$AviSynthDir = "C:\Program Files (x86)\AviSynth+",
    [string]$Iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    [int]$PartLimitMB = 100,
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$dist = Join-Path $root 'dist'
$build = Join-Path $root 'bin\Release\net48'
$stage = Join-Path $dist "TranscodeStudio-Classic-$Version-win64"
$rootName = "TranscodeStudio-Classic-$Version-win64"
$zipLimit = [int64]$PartLimitMB * 1MB

function Show-Size([int64]$bytes) { "{0:N1} MB" -f ($bytes / 1MB) }

Write-Host "[1/6] 停止正在运行的程序"
Get-Process TranscodeStudio -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Write-Host "[2/6] 编译 Release"
dotnet build TranscodeStudio.Wpf.csproj -c Release --no-incremental | Out-Host
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

Write-Host "[3/6] 组装绿色版目录"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory $stage -Force | Out-Null

Copy-Item (Join-Path $build '*') $stage -Recurse -Force
Remove-Item (Join-Path $stage 'TranscodeStudio.pdb') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $stage '*.xml') -Force -ErrorAction SilentlyContinue

Write-Host "[4/6] 塞进 ffmpeg / AviSynth / VC 运行库"
if (-not (Test-Path $FfmpegBin)) {
    $fallback = 'D:\ffmpeg\bin'
    Write-Warning "找不到 $FfmpegBin，退回 $fallback（静态版，包会大很多）"
    $FfmpegBin = $fallback
}
$ffBin = Join-Path $stage 'ffmpeg\bin'
New-Item -ItemType Directory $ffBin -Force | Out-Null
Get-ChildItem $FfmpegBin -File | Where-Object { $_.Name -notlike 'ffplay*' } | Copy-Item -Destination $ffBin

$avsDll = Join-Path $env:WINDIR 'System32\avisynth.dll'
if (Test-Path $avsDll) {
    Copy-Item $avsDll $ffBin
    $plugins = Join-Path $AviSynthDir 'plugins64+'
    if (Test-Path $plugins) { Copy-Item $plugins (Join-Path $ffBin 'plugins64+') -Recurse }
} else {
    Write-Warning "系统里没有 64 位 avisynth.dll，跳过 AviSynth 打包"
}

foreach ($dll in 'msvcp140.dll', 'msvcp140_1.dll', 'msvcp140_2.dll', 'vcruntime140.dll', 'vcruntime140_1.dll', 'concrt140.dll') {
    $src = Join-Path $env:WINDIR "System32\$dll"
    if (Test-Path $src) { Copy-Item $src $stage -Force }
}

Write-Host "[5/6] 拷文档与许可，打（分卷）绿色版"
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md'), (Join-Path $root '使用说明.txt') $stage -Force
Copy-Item (Join-Path $root 'packaging\README.txt'), (Join-Path $root 'packaging\FFMPEG-SOURCE.md') $stage -Force
Copy-Item (Join-Path $root 'packaging\licenses') $stage -Recurse -Force

Get-ChildItem $dist -Filter "$rootName*-portable*.zip" -File -ErrorAction SilentlyContinue | Remove-Item -Force

$entries = Get-ChildItem $stage -Recurse -File | ForEach-Object {
    [pscustomobject]@{
        Full = $_.FullName
        Rel  = "$rootName\" + $_.FullName.Substring($stage.Length + 1)
        Size = $_.Length
    }
}

function Write-ZipPart {
    param($Items, [string]$Path)
    if (Test-Path $Path) { Remove-Item $Path -Force }
    $zip = [System.IO.Compression.ZipFile]::Open($Path, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($it in $Items) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $it.Full, $it.Rel, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
}

$parts = New-Object System.Collections.ArrayList
function Split-Part {
    param($Items, [string]$BaseName)

    $index = $parts.Count + 1
    $path = Join-Path $dist ("$BaseName-part{0:D2}.zip" -f $index)
    Write-ZipPart $Items $path
    $size = (Get-Item $path).Length

    if ($size -le $zipLimit -or $Items.Count -le 1) {
        [void]$parts.Add([pscustomobject]@{ Path = $path; Size = $size; Files = $Items.Count })
        return
    }

    Remove-Item $path -Force
    $ordered = $Items | Sort-Object Size -Descending
    $half = ($ordered | Measure-Object Size -Sum).Sum / 2
    $left = New-Object System.Collections.ArrayList
    $right = New-Object System.Collections.ArrayList
    $acc = [int64]0
    foreach ($it in $ordered) {
        if ($acc -lt $half) { [void]$left.Add($it); $acc += $it.Size } else { [void]$right.Add($it) }
    }
    Split-Part $left.ToArray() $BaseName
    Split-Part $right.ToArray() $BaseName
}

Split-Part $entries "$rootName-portable"

$total = $parts.Count
for ($i = 0; $i -lt $total; $i++) {
    $p = $parts[$i]
    $newName = if ($total -gt 1) {
        Join-Path $dist ("$rootName-portable-part{0}of{1}.zip" -f ($i + 1), $total)
    } else {
        Join-Path $dist "$rootName-portable.zip"
    }
    Move-Item $p.Path $newName -Force
    $size = (Get-Item $newName).Length
    Write-Host ("  " + (Split-Path $newName -Leaf) + "  " + (Show-Size $size))
}

if ($total -gt 1) {
    $howTo = @"
这些是分卷压缩包，内容加起来才是完整的绿色版。

用法：把全部 $total 个 part*.zip 下载完，然后按顺序解压到同一个文件夹
（右键 → 全部解压缩，或者用 7-Zip / WinRAR 逐个解压到同一个位置）。
解压完会得到一个 $rootName 文件夹，里面的 TranscodeStudio.exe 双击就能用。

解压顺序：part1 → part$total，顺序其实无所谓，千万别只解压其中一个。
"@
    Set-Content -Path (Join-Path $dist "$rootName-portable-解压说明.txt") -Value $howTo -Encoding UTF8
}

$stageSize = (Get-ChildItem $stage -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("  绿色版解压后：" + (Show-Size $stageSize))

if (-not $SkipInstaller) {
    if (-not (Test-Path $Iscc)) { throw "找不到 ISCC.exe：$Iscc（装 Inno Setup 6 或传 -Iscc 指定）" }
    Write-Host "[6/6] 编译安装包（要几分钟）…"
    & $Iscc (Join-Path $root 'installer.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC 编译失败" }
    $setup = Join-Path $dist "TranscodeStudio-Classic-$Version-setup-win64.exe"
    if (Test-Path $setup) {
        Write-Host ("  安装包：" + (Split-Path $setup -Leaf) + "  " + (Show-Size (Get-Item $setup).Length))
    } else {
        Write-Warning "没找到预期的安装包文件名，请检查 installer.iss 里的 OutputBaseFilename"
    }
} else {
    Write-Host "[6/6] 跳过安装包"
}

Write-Host "完成。"
