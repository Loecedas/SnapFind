# SnapFind 运行时依赖（libs/）拉取脚本
#
# libs/ 约 537 MB，不入库，从官方源拉取：NuGet.org（原生库）+ ModelScope（RapidOCR 模型）。
# 版本与下载地址的后备说明见 README「获取运行时依赖 libs/」。
#
# 用法：
#   fetch-libs.ps1                        编译 / 打基础包所需
#   fetch-libs.ps1 -Full                 额外拉 Paddle 原生库（打 -Full 包）
#   fetch-libs.ps1 -Full -WithScriptModels   同时拉 7 个语系模型
#   fetch-libs.ps1 -Force                强制重新下载

param(
    [switch]$Full,
    [switch]$WithScriptModels,
    [switch]$Force,
    [switch]$VerifyOnly,
    [string]$ModelRevision = "v3.10.0"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Set-StrictMode -Version Latest

$root = Resolve-Path "$PSScriptRoot\.."
$libs = Join-Path $root "libs"
$rapid = Join-Path $libs "rapid"
$rapidModels = Join-Path $rapid "rapid_models"
$paddle = Join-Path $libs "paddle"
$paddleInference = Join-Path $paddle "inference"
$temp = Join-Path ([IO.Path]::GetTempPath()) "snapfind-libs"

# 运行时必需文件：下载后的完整性校验与打包前校验共用同一份清单
$required = @(
    "libs\rapid\onnxruntime.dll",
    "libs\rapid\onnxruntime_providers_shared.dll",
    "libs\rapid\libSkiaSharp.dll",
    "libs\rapid\rapid_models\PP-OCRv6_det_tiny.onnx",
    "libs\rapid\rapid_models\PP-OCRv6_rec_tiny.onnx",
    "libs\rapid\rapid_models\ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx",
    "libs\rapid\rapid_models\ppocrv6_tiny_dict.txt",
    "libs\paddle\inference\ppocrv6_dict.txt",
    "libs\paddle\inference\ppocrv6_tiny_dict.txt"
)

# -VerifyOnly：只校验现有 libs/ 是否完整，不下载任何东西。
# 打包链路用它兜住"缓存恢复了一份残缺 libs"的情况（见 #27）。
if ($VerifyOnly) {
    Write-Host "`n=== 校验 libs/ 完整性（不下载）===" -ForegroundColor Cyan
    $missing = @($required | Where-Object { -not (Test-Path (Join-Path $root $_)) })
    if ($missing.Count -gt 0) {
        Write-Host "缺少以下必需文件：" -ForegroundColor Red
        $missing | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        exit 1
    }
    $sizeMb = [math]::Round(((Get-ChildItem $libs -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB, 1)
    Write-Host "libs/ 完整性校验通过（$sizeMb MB）" -ForegroundColor Green
    exit 0
}

$NUGET = "https://api.nuget.org/v3-flatcontainer"
$MS = "https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/$ModelRevision"

Add-Type -AssemblyName System.IO.Compression.FileSystem

function Say($msg, $color = "Gray") { Write-Host $msg -ForegroundColor $color }

function Invoke-Download([string]$url, [string]$dest) {
    if ((Test-Path $dest) -and -not $Force -and (Get-Item $dest).Length -gt 0) { return }
    $dir = Split-Path $dest -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing -TimeoutSec 600
}

# 从 .nupkg / .zip 里按相对路径抽出文件并保持目录结构
function Expand-Selection([string]$archive, [string]$prefix, [string]$destRoot, [string[]]$onlyNames = @()) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($e in $zip.Entries) {
            $name = $e.FullName.Replace('\', '/')
            if (-not $name.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
            if ($name.EndsWith('/')) { continue }
            $rel = $name.Substring($prefix.Length)
            if ($onlyNames.Count -gt 0 -and ($onlyNames -notcontains $rel)) { continue }
            # 跳过 import library（.lib）与符号（.pdb）：运行时只用 .dll，打包时 SnapFind.csproj 也会剔除
            if ($rel -match '\.(lib|pdb)$') { continue }
            $target = Join-Path $destRoot $rel.Replace('/', '\')
            $tdir = Split-Path $target -Parent
            if (-not (Test-Path $tdir)) { New-Item -ItemType Directory -Path $tdir -Force | Out-Null }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, $target, $true)
        }
    } finally { $zip.Dispose() }
}

function Get-NuGet([string]$id, [string]$version) {
    $file = Join-Path $temp "$id.$version.nupkg"
    $url = "$NUGET/$($id.ToLower())/$version/$($id.ToLower()).$version.nupkg"
    Say "  ↓ $id $version"
    Invoke-Download $url $file
    return $file
}

function Get-Model([string]$relativeUrl, [string]$target) {
    Say "  ↓ $(Split-Path $target -Leaf)"
    Invoke-Download "$MS/$relativeUrl" $target
    if (-not (Test-Path $target) -or (Get-Item $target).Length -lt 1024) {
        throw "下载失败或文件异常：$relativeUrl"
    }
}

if (-not (Test-Path $temp)) { New-Item -ItemType Directory -Path $temp -Force | Out-Null }

Write-Host "`n=== SnapFind libs/ 获取（官方源）===" -ForegroundColor Cyan
Say "目标目录: $libs"
Say "模式: $(if ($Full) { '完整（含 Paddle 原生库）' } else { '基础（编译 / 打基础包所需）' })"

# ─────────────────────────────────────────────
# 1. ONNX Runtime + SkiaSharp 原生库
# ─────────────────────────────────────────────
Write-Host "`n[1/4] ONNX Runtime & SkiaSharp" -ForegroundColor Yellow
$ort = Get-NuGet "microsoft.ml.onnxruntime" "1.32.0"
Expand-Selection $ort "runtimes/win-x64/native/" $rapid
$skia = Get-NuGet "skiasharp.nativeassets.win32" "3.119.1"
Expand-Selection $skia "runtimes/win-x64/native/" $rapid

# ─────────────────────────────────────────────
# 2. RapidOCR 默认模型与词表（ModelScope 官方）
# ─────────────────────────────────────────────
Write-Host "`n[2/4] RapidOCR 默认模型与词表" -ForegroundColor Yellow
$mainModels = @(
    @{ u = "onnx/PP-OCRv6/det/PP-OCRv6_det_tiny.onnx";                        f = "PP-OCRv6_det_tiny.onnx";                     size = 1829618 },
    @{ u = "onnx/PP-OCRv6/rec/PP-OCRv6_rec_tiny.onnx";                        f = "PP-OCRv6_rec_tiny.onnx";                     size = 4489813 },
    @{ u = "onnx/PP-OCRv5/cls/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"; f = "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"; size = 1018508 },
    @{ u = "paddle/PP-OCRv6/rec/PP-OCRv6_rec_tiny/ppocrv6_tiny_dict.txt";      f = "ppocrv6_tiny_dict.txt";                      size = 27156 }
)
foreach ($m in $mainModels) {
    $target = Join-Path $rapidModels $m.f
    Get-Model $m.u $target
    if ($m.size -gt 0 -and (Get-Item $target).Length -ne $m.size) {
        Write-Host "     ! 大小与预期不符（$((Get-Item $target).Length) ≠ $($m.size)），可能官方已更新版本" -ForegroundColor Yellow
    }
}

# 可选的 7 个语系模型（运行时也可由设置页按需下载）
if ($WithScriptModels) {
    Write-Host "`n[2b]  语系模型（可选）" -ForegroundColor Yellow
    foreach ($lang in @('arabic', 'cyrillic', 'devanagari', 'el', 'korean', 'latin', 'th', 'eslav', 'ta', 'te')) {
        Get-Model "onnx/PP-OCRv5/rec/${lang}_PP-OCRv5_rec_mobile.onnx" `
                  (Join-Path $rapidModels "${lang}_PP-OCRv5_rec_mobile.onnx")
        Get-Model "paddle/PP-OCRv5/rec/${lang}_PP-OCRv5_rec_mobile/ppocrv5_${lang}_dict.txt" `
                  (Join-Path $rapidModels "ppocrv5_${lang}_dict.txt")
    }
}

# ─────────────────────────────────────────────
# 3. PaddleOCR 词表（EmbeddedResource，编译硬依赖）
# ─────────────────────────────────────────────
Write-Host "`n[3/4] PaddleOCR 词表（编译必需）" -ForegroundColor Yellow
Get-Model "paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt" (Join-Path $paddleInference "ppocrv6_dict.txt")
Get-Model "paddle/PP-OCRv6/rec/PP-OCRv6_rec_tiny/ppocrv6_tiny_dict.txt" (Join-Path $paddleInference "ppocrv6_tiny_dict.txt")

# ─────────────────────────────────────────────
# 4. Paddle 运行库（仅 -Full）
# ─────────────────────────────────────────────
if ($Full) {
    Write-Host "`n[4/4] Paddle 运行库（约 310 MB）" -ForegroundColor Yellow
    $prt = Get-NuGet "paddle.runtime.win_x64" "3.4.0"
    Expand-Selection $prt "build/win_x64/" $paddle

    $pocr = Get-NuGet "paddleocrsharp" "6.2.0"
    Expand-Selection $pocr "build/ytLib/" $paddle -onlyNames @("PaddleOCR.dll")
    # 模型目录：PP-OCRv6_{tiny,small}_{det,rec}_infer + PP-OCRv5_mobile_cls_infer
    $zip = [System.IO.Compression.ZipFile]::OpenRead($pocr)
    try {
        foreach ($e in $zip.Entries) {
            $n = $e.FullName.Replace('\', '/')
            if ($n.StartsWith("build/ytLib/inference/PP-OCRv6_", [StringComparison]::OrdinalIgnoreCase) -or
                $n.StartsWith("build/ytLib/inference/PP-OCRv5_mobile_cls_infer/", [StringComparison]::OrdinalIgnoreCase)) {
                $rel = $n.Substring("build/ytLib/".Length)
                $target = Join-Path $paddle $rel.Replace('/', '\')
                $tdir = Split-Path $target -Parent
                if (-not (Test-Path $tdir)) { New-Item -ItemType Directory -Path $tdir -Force | Out-Null }
                if (-not $n.EndsWith('/')) { [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, $target, $true) }
            }
        }
    } finally { $zip.Dispose() }
} else {
    Write-Host "`n[4/4] 跳过 Paddle 原生库（需要打 -Full 离线包时加 -Full 参数）" -ForegroundColor DarkGray
}

# ─────────────────────────────────────────────
# 汇总
# ─────────────────────────────────────────────
$missing = @()
foreach ($r in $required) { if (-not (Test-Path (Join-Path $root $r))) { $missing += $r } }

$sizeMb = [math]::Round(((Get-ChildItem $libs -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB, 1)
Write-Host ""
if ($missing.Count -gt 0) {
    Write-Host "缺少以下必需文件，请对照 README「获取运行时依赖 libs/」手动补齐：" -ForegroundColor Red
    $missing | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    exit 1
}
Write-Host "libs/ 就绪（$sizeMb MB）。现在可以 dotnet build 或运行 scripts\build.ps1。" -ForegroundColor Green
if (-not $Full) { Write-Host "提示：打 -Full 离线包前需重新运行并加 -Full 参数。" -ForegroundColor DarkGray }
