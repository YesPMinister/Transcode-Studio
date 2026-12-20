# 一键打包：Release 发布 → 裁剪无用组件 → 组装绿色版 → 打（分卷）zip → 编译安装包
# 用法：powershell -ExecutionPolicy Bypass -File package.ps1
#        powershell -File package.ps1 -Version 1.0.1 -SkipInstaller
#        powershell -File package.ps1 -PartLimitMB 90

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
$publish = Join-Path $dist 'publish'
$stage = Join-Path $dist "TranscodeStudio-$Version-win-x64"
$rootName = "TranscodeStudio-$Version-win-x64"
$zipLimit = [int64]$PartLimitMB * 1MB

function Show-Size([int64]$bytes) { "{0:N1} MB" -f ($bytes / 1MB) }

Write-Host "[1/7] 停止正在运行的程序"
Get-Process TranscodeStudio -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Write-Host "[2/7] dotnet publish (self-contained)"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish TranscodeStudio.csproj -c Release -r win-x64 --self-contained true `
    -p:WindowsAppSDKSelfContained=true -o $publish
if ($LASTEXITCODE -ne 0) { throw "publish 失败" }

# publish 有时会漏掉资源包，缺了它程序会 0xC000027B 直接崩
$pri = Join-Path $root "bin\Release\net11.0-windows10.0.19041.0\win-x64\TranscodeStudio.pri"
if (Test-Path $pri) { Copy-Item $pri $publish -Force } else { throw "找不到 TranscodeStudio.pri" }

Write-Host "[3/7] 裁掉 WindowsAppSDK 里这个程序永远不碰的组件"
# AI / Windows ML（onnxruntime + DirectML 就占 38MB）、Widgets、调试符号读取器
$prunePatterns = @(
    'DirectML.dll',
    'onnxruntime*.dll',
    'Microsoft.ML.OnnxRuntime.dll',
    'Microsoft.Windows.AI.*',
    'Microsoft.Windows.Widgets*',
    'Microsoft.DiaSymReader.Native.amd64.dll'
)
$pruned = [int64]0
foreach ($pattern in $prunePatterns) {
    Get-ChildItem $publish -File -Filter $pattern -ErrorAction SilentlyContinue | ForEach-Object {
        $pruned += $_.Length
        Remove-Item $_.FullName -Force
    }
}
Write-Host ("  裁掉 " + (Show-Size $pruned))

Write-Host "[4/7] 组装绿色版目录"
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $stage | Out-Null
Copy-Item (Join-Path $publish '*') $stage -Recurse -Force

Write-Host "[5/7] 塞进 ffmpeg / AviSynth / VC 运行库"
if (-not (Test-Path $FfmpegBin)) {
    $fallback = 'D:\ffmpeg\bin'
    Write-Warning "找不到 $FfmpegBin，退回 $fallback（静态版，包会大很多）"
    $FfmpegBin = $fallback
}
$ffBin = Join-Path $stage 'ffmpeg\bin'
New-Item -ItemType Directory $ffBin -Force | Out-Null
# shared 版是一堆 dll 共用，静态版就两个 exe，这里一律整目录拷（跳过 ffplay）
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

Write-Host "[6/7] 拷文档与许可，打（分卷）绿色版"
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md') $stage -Force
Copy-Item (Join-Path $root 'packaging\README.txt'), (Join-Path $root 'packaging\FFMPEG-SOURCE.md'), (Join-Path $root 'packaging\使用说明.txt') $stage -Force
Copy-Item (Join-Path $root 'packaging\licenses') $stage -Recurse -Force

Get-ChildItem $dist -Filter "$rootName*-portable*.zip" -File | Remove-Item -Force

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

# 单卷超过上限就按字节数对半再拆，直到每卷都达标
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

# 分卷命名带上总卷数，方便一眼知道要下几个
$total = $parts.Count
$final = @()
for ($i = 0; $i -lt $total; $i++) {
    $p = $parts[$i]
    $newName = if ($total -gt 1) {
        Join-Path $dist ("$rootName-portable-part{0}of{1}.zip" -f ($i + 1), $total)
    } else {
        Join-Path $dist "$rootName-portable.zip"
    }
    Move-Item $p.Path $newName -Force
    $size = (Get-Item $newName).Length
    $final += [pscustomobject]@{ Path = $newName; MB = [math]::Round($size / 1MB, 1) }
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
    $notePath = Join-Path $dist "$rootName-portable-解压说明.txt"
    Set-Content -Path $notePath -Value $howTo -Encoding UTF8
    Write-Host ("  说明：" + (Split-Path $notePath -Leaf))
}

$stageSize = (Get-ChildItem $stage -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("  绿色版解压后：" + (Show-Size $stageSize))

if (-not $SkipInstaller) {
    if (-not (Test-Path $Iscc)) { throw "找不到 ISCC.exe：$Iscc（装 Inno Setup 6 或传 -Iscc 指定）" }
    Write-Host "[7/7] 编译安装包（要几分钟）…"
    & $Iscc (Join-Path $root 'installer.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC 编译失败" }
    $setup = Join-Path $dist "TranscodeStudio-$Version-setup-x64.exe"
    $setupSize = (Get-Item $setup).Length
    Write-Host ("  安装包：" + (Split-Path $setup -Leaf) + "  " + (Show-Size $setupSize))
    if ($setupSize -gt 100MB) {
        Write-Warning ("安装包超过 100 MB（" + (Show-Size $setupSize) + "）")
    }
} else {
    Write-Host "[7/7] 跳过安装包"
}

Write-Host "完成。"
