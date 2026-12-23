# SnapFind 运行时依赖（libs/）拉取脚本
#
# libs/ 默认约 27 MB、全量约 540 MB，不入库，从官方源拉取：NuGet.org（原生库）+ ModelScope（RapidOCR 模型）。
# 版本与下载地址的后备说明见 README「获取运行时依赖 libs/」。
#
# 用法：
#   fetch-libs.ps1                        编译 / 打基础包所需
#   fetch-libs.ps1 -Full                 额外拉 Paddle 原生库（打 -Full 包）
#   fetch-libs.ps1 -Full -WithScriptModels   同时拉全部语系模型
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

$root = (Resolve-Path "$PSScriptRoot\..").Path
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
    "libs\rapid\rapid_models\PP-OCRv6_det_tiny.onnx",
    "libs\rapid\rapid_models\PP-OCRv6_rec_tiny.onnx",
    "libs\rapid\rapid_models\ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx",
    "libs\rapid\rapid_models\ppocrv6_tiny_dict.txt",
    "libs\paddle\inference\ppocrv6_dict.txt",
    "libs\paddle\inference\ppocrv6_tiny_dict.txt"
)

# 固定 SHA-256 清单（模型 v3.10.0 / NuGet 当前锁定版本）。
$ExpectedSha256 = @{
    "libs\rapid\onnxruntime.dll" = "348c3d29d6995eee37e3451825eaddb7ea7400be3afda6ca2286b12bc775f042"
    "libs\rapid\onnxruntime_providers_shared.dll" = "6caf57ac07c9cf72fb4e73c5bb0fe156f02dd60bbbd7385530c9a5654f10f950"
    "libs\rapid\rapid_models\PP-OCRv6_det_tiny.onnx" = "f42c0fbd294d95eac1a550e131b277dac97462c8025fa4b6c3cec1b7894bd3d5"
    "libs\rapid\rapid_models\PP-OCRv6_rec_tiny.onnx" = "e16e242de5937ad92609223f19bc2aff3727ee40b095f996907c24749bad251b"
    "libs\rapid\rapid_models\ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx" = "54379ae5174d026780215fc748a7f31910dee36818e63d49e17dc598ecc82df7"
    "libs\rapid\rapid_models\ppocrv6_tiny_dict.txt" = "c5cbe34ef40c29c4df07ed012bf96569cb69a2d2a01a07027e9f13cb832bd9cd"
    "libs\paddle\inference\ppocrv6_dict.txt" = "b5f2bfe2bdd9448429e3e82b51c789775d9b42f2403d082b00662eb77e401c5d"
    "libs\paddle\inference\ppocrv6_tiny_dict.txt" = "c5cbe34ef40c29c4df07ed012bf96569cb69a2d2a01a07027e9f13cb832bd9cd"
    "libs\rapid\rapid_models\cyrillic_PP-OCRv5_rec_mobile.onnx" = "90f761b4bfcce0c8c561c0cb5c887b0971d3ec01c32164bdf7374a35b0982711"
    "libs\rapid\rapid_models\ppocrv5_cyrillic_dict.txt" = "db40aa52ceb112055be80c694afdf655d5d2c4f7873704524cc16a447ca913ba"
    "libs\rapid\rapid_models\arabic_PP-OCRv5_rec_mobile.onnx" = "c1192e632d0baa9146ae5b756a0e635e3dc63c1733737ebfd1629e87144e9295"
    "libs\rapid\rapid_models\ppocrv5_arabic_dict.txt" = "7f92f7dbb9b75a4787a83bfb4f6d14a8ab515525130c9d40a9036f61cf6999e9"
    "libs\rapid\rapid_models\korean_PP-OCRv5_rec_mobile.onnx" = "cd6e2ea50f6943ca7271eb8c56a877a5a90720b7047fe9c41a2e541a25773c9b"
    "libs\rapid\rapid_models\ppocrv5_korean_dict.txt" = "a88071c68c01707489baa79ebe0405b7beb5cca229f4fc94cc3ef992328802d7"
    "libs\rapid\rapid_models\devanagari_PP-OCRv5_rec_mobile.onnx" = "d6f0a906580e3fa6b324a318718f1f31f268b6ea8ef985f91c2012a37f52c91e"
    "libs\rapid\rapid_models\ppocrv5_devanagari_dict.txt" = "09c7440bfc5477e5c41052304b6b185aff8c4a5e8b2b4c23c1c706f6fe1ee9fc"
    "libs\rapid\rapid_models\th_PP-OCRv5_rec_mobile.onnx" = "de541dd83161c241ff426f7ecfd602a0ba77d686cf3ab9a6c255ea82fd08006e"
    "libs\rapid\rapid_models\ppocrv5_th_dict.txt" = "57f5406f94bb6688fb7077f7be65f08bbd71cecf48c01ea26c522cb5c4836b7a"
    "libs\rapid\rapid_models\el_PP-OCRv5_rec_mobile.onnx" = "b4368bccd557123c702b7549fee6cd1e94b581337d1c9b65310f109131542b7f"
    "libs\rapid\rapid_models\ppocrv5_el_dict.txt" = "31defc62c0c3ad3674a82da6192226a2ba98ef4ff014a7045cb88d59f9c3de31"
    "libs\rapid\rapid_models\latin_PP-OCRv5_rec_mobile.onnx" = "b20bd37c168a570f583afbc8cd7925603890efbcdc000a59e22c269d160b5f5a"
    "libs\rapid\rapid_models\ppocrv5_latin_dict.txt" = "3c0a8a79b612653c25f765271714f71281e4e955962c153e272b7b8c1d2b13ff"
    "libs\rapid\rapid_models\eslav_PP-OCRv5_rec_mobile.onnx" = "08705d6721849b1347d26187f15a5e362c431963a2a62bfff4feac578c489aab"
    "libs\rapid\rapid_models\ppocrv5_eslav_dict.txt" = "3e95f1581557162870cacdba5af91a4c6be2890710d395b0c3c7578e7ee5e6eb"
    "libs\rapid\rapid_models\ta_PP-OCRv5_rec_mobile.onnx" = "a42448808b7dea87597336f12438935f40353f1949e8360acd9e06b4da21bfe1"
    "libs\rapid\rapid_models\ppocrv5_ta_dict.txt" = "85b541352ae18dc6ba6d47152d8bf8adff6b0266e605d2eef2990c1bf466117b"
    "libs\rapid\rapid_models\te_PP-OCRv5_rec_mobile.onnx" = "a3690451b50028a09a3316a1274f7c05728151ea3f8fd392696397a7fefcbd92"
    "libs\rapid\rapid_models\ppocrv5_te_dict.txt" = "42f83f5d3fdb50778e4fa5b66c58d99a59ab7792151c5e74f34b8ffd7b61c9d6"
}

$PackageSha256 = @{
    "microsoft.ml.onnxruntime.1.32.0.nupkg" = "a9150bc2992cbbb6722070da9910e1ffa989a8bfc67bdd5bb8e745ca755641db"
    "paddle.runtime.win_x64.3.4.0.nupkg" = "3f0fa981b3c915231614172e07b8ec478e671be587a42f5461c038292933681e"
    "paddleocrsharp.6.2.0.nupkg" = "6d4efd3d7b63579a0b728eae45e7ec45fb41415688fe58dae10bf332c5e82ff2"
}

# -VerifyOnly：只校验现有 libs/ 是否完整，不下载任何东西。
# 打包链路用它兜住"缓存恢复了一份残缺 libs"的情况（见 #27）。
if ($VerifyOnly) {
    Write-Host "`n=== 校验 libs/ 完整性（不下载）===" -ForegroundColor Cyan
    $missing = @($required | Where-Object { -not (Test-Path (Join-Path $root $_)) })
    $mismatched = @()
    foreach ($rel in $ExpectedSha256.Keys) {
        $path = Join-Path $root $rel
        if (-not (Test-Path $path)) { continue }
        $actual = (Get-FileHash -Algorithm SHA256 -Path $path).Hash.ToLowerInvariant()
        if ($actual -ne $ExpectedSha256[$rel].ToLowerInvariant()) { $mismatched += $rel }
    }
    if ($missing.Count -gt 0 -or $mismatched.Count -gt 0) {
        foreach ($m in $missing) { Write-Host "  缺少：$m" -ForegroundColor Red }
        foreach ($m in $mismatched) { Write-Host "  哈希不符：$m" -ForegroundColor Red }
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

function Invoke-Download([string]$url, [string]$dest, [string]$expectedSha256 = "") {
    if (-not ((Test-Path $dest) -and -not $Force -and (Get-Item $dest).Length -gt 0)) {
        $dir = Split-Path $dest -Parent
        if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing -TimeoutSec 600
    }
    if (-not [string]::IsNullOrWhiteSpace($expectedSha256)) {
        $actual = (Get-FileHash -Algorithm SHA256 -Path $dest).Hash.ToLowerInvariant()
        if ($actual -ne $expectedSha256.ToLowerInvariant()) {
            Remove-Item $dest -Force -ErrorAction SilentlyContinue
            throw "SHA256 mismatch: $dest`n  expected=$expectedSha256`n  actual=$actual"
        }
    }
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
    $fileName = "$id.$version.nupkg"
    if (-not $PackageSha256.ContainsKey($fileName)) { throw "Missing expected SHA256 for $fileName" }
    $url = "$NUGET/$($id.ToLower())/$version/$($id.ToLower()).$version.nupkg"
    Say "  ↓ $id $version"
    Invoke-Download $url $file $PackageSha256[$fileName]
    return $file
}

function Get-Model([string]$relativeUrl, [string]$target) {
    Say "  ↓ $(Split-Path $target -Leaf)"
    $rel = $target.Substring($root.Length).TrimStart('\', '/')
    if (-not $ExpectedSha256.ContainsKey($rel)) { throw "Missing expected SHA256 for $rel" }
    Invoke-Download "$MS/$relativeUrl" $target $ExpectedSha256[$rel]
    if (-not (Test-Path $target) -or (Get-Item $target).Length -lt 1024) {
        throw "下载失败或文件异常：$relativeUrl"
    }
}

if (-not (Test-Path $temp)) { New-Item -ItemType Directory -Path $temp -Force | Out-Null }

Write-Host "`n=== SnapFind libs/ 获取（官方源）===" -ForegroundColor Cyan
Say "目标目录: $libs"
Say "模式: $(if ($Full) { '完整（含 Paddle 原生库）' } else { '基础（编译 / 打基础包所需）' })"

# 1. ONNX Runtime 原生库
# ─────────────────────────────────────────────
Write-Host "`n[1/4] ONNX Runtime" -ForegroundColor Yellow
$ort = Get-NuGet "microsoft.ml.onnxruntime" "1.32.0"
Expand-Selection $ort "runtimes/win-x64/native/" $rapid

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

# 可选的语系模型（运行时也可由设置页按需下载；列表与 modelpacks.json 保持一致）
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
