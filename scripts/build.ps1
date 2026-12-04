# SnapFind 打包脚本：产物只写到 releases\portables 与 releases\installers，
# 发布暂存目录放在系统 TEMP，便携包只出 ZIP。
param(
    [string]$Version = "",
    [switch]$NoZip,
    [switch]$NoInstaller,
    [switch]$Full
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$workspaceRoot = (Resolve-Path "$PSScriptRoot\..").Path
$srcDir = Join-Path $workspaceRoot "src"
$installersDir = "$workspaceRoot\releases\installers"
$portablesDir = "$workspaceRoot\releases\portables"
$nextVersion = $Version.TrimStart('v')
$suffix = if ($Full) { "-full" } else { "" }
if (-not $nextVersion) {
    # 未显式指定 -Version 时，从主项目 csproj 读取版本，避免打包脚本与程序版本漂移
    $projPath = Join-Path $srcDir "SnapFind.csproj"
    $versionMatch = [regex]::Match((Get-Content -Raw $projPath), '<Version>\s*([^<\s]+)\s*</Version>')
    if ($versionMatch.Success) { $nextVersion = $versionMatch.Groups[1].Value }
}
if (-not $nextVersion) { throw "无法确定版本号：请用 -Version 指定，或在 src\SnapFind.csproj 中设置 <Version>。" }

if (-not (Test-Path $installersDir)) { New-Item -ItemType Directory -Path $installersDir -Force | Out-Null }
if (-not (Test-Path $portablesDir)) { New-Item -ItemType Directory -Path $portablesDir -Force | Out-Null }

# libs/ 不入库（~537 MB），首次构建前自动拉取。已存在则秒跳过。
$libsReady = (Test-Path "$workspaceRoot\libs\rapid\onnxruntime.dll") -and
             (Test-Path "$workspaceRoot\libs\paddle\inference\ppocrv6_dict.txt")

# -Full（离线完整包）必须真的带上 7 个语系模型：libs/ 已存在时上面的 $libsReady 会跳过拉取，
# 如果当初没加 -WithScriptModels，就会静默打出一个缺语系模型的 "-full" 包。
$scriptLanguages = @('arabic', 'cyrillic', 'devanagari', 'el', 'korean', 'latin', 'th')
$missingScriptModels = @()
if ($Full) {
    foreach ($lang in $scriptLanguages) {
        $model = "$workspaceRoot\libs\rapid\rapid_models\${lang}_PP-OCRv5_rec_mobile.onnx"
        $dict = "$workspaceRoot\libs\rapid\rapid_models\ppocrv5_${lang}_dict.txt"
        if (-not (Test-Path $model)) { $missingScriptModels += (Split-Path $model -Leaf) }
        if (-not (Test-Path $dict)) { $missingScriptModels += (Split-Path $dict -Leaf) }
    }
}

if ((-not $libsReady) -or ($missingScriptModels.Count -gt 0)) {
    Write-Host "libs/ 缺失或不完整，正在从官方源获取..." -ForegroundColor Yellow
    $fetchParams = @{}
    if ($Full) { $fetchParams = @{ Full = $true; WithScriptModels = $true } }
    & "$workspaceRoot\scripts\fetch-libs.ps1" @fetchParams
    if (-not $?) { throw "libs/ 获取失败，无法继续打包。" }
}

if ($Full) {
    # 拉取后重新校验：缺模型就不要出一个名叫 -full 的残包，直接失败更安全。
    $stillMissing = @()
    foreach ($lang in $scriptLanguages) {
        foreach ($name in @("${lang}_PP-OCRv5_rec_mobile.onnx", "ppocrv5_${lang}_dict.txt")) {
            $path = "$workspaceRoot\libs\rapid\rapid_models\$name"
            if (-not (Test-Path $path)) { $stillMissing += $name }
            elseif ((Get-Item $path).Length -le 0) { $stillMissing += $name }
        }
    }
    if ($stillMissing.Count -gt 0) {
        throw "-Full 包缺少语系模型，已中止：$($stillMissing -join ', ')。请先运行 scripts\fetch-libs.ps1 -Full -WithScriptModels。"
    }
}

Write-Host "Packaging SnapFind v$nextVersion ($(if ($Full) { 'full offline' } else { 'lite' }))" -ForegroundColor Green

Get-Process -Name "SnapFind" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

# 发布暂存目录放在系统 TEMP，不写入仓库根目录
$buildDir = Join-Path ([System.IO.Path]::GetTempPath()) "SnapFind-$nextVersion"
if (Test-Path $buildDir) {
    # 杀软/索引器可能短暂占着刚拉起的 exe，Remove-Item 会直接抛“拒绝访问”把整个打包中止。
    # 先重试；实在删不掉就用新目录，保证打包本身不会因临时目录而失败。
    $cleared = $false
    for ($i = 0; $i -lt 3 -and -not $cleared; $i++) {
        try { [System.IO.Directory]::Delete($buildDir, $true); $cleared = $true }
        catch { Start-Sleep -Milliseconds 400 }
    }
    if (-not $cleared) {
        $buildDir = Join-Path ([System.IO.Path]::GetTempPath()) "SnapFind-$nextVersion-$(Get-Random -Maximum 99999)"
        Write-Host "旧临时目录被占用，改用 $buildDir" -ForegroundColor Yellow
    }
}
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null

$includeModels = if ($Full) { "true" } else { "false" }
dotnet publish "$srcDir\SnapFind.csproj" -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:Version=$nextVersion -p:IncludeScriptModels=$includeModels -o $buildDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

$publishExe = "$buildDir\SnapFind.exe"
$rapidDir = "$buildDir\libs\rapid"
if (-not (Test-Path $publishExe)) { throw "SnapFind.exe was not produced." }
if (-not (Test-Path $rapidDir)) { throw "libs\rapid was not produced." }
if (Test-Path "$buildDir\libs\paddle") { throw "Base package must not contain libs\paddle." }

# libs/ 是外部拉取的产物，残缺时不能继续打包（见 #27）
foreach ($requiredFile in @("libs\rapid\onnxruntime.dll",
                            "libs\rapid\onnxruntime_providers_shared.dll",
                            "libs\rapid\libSkiaSharp.dll")) {
    if (-not (Test-Path (Join-Path $buildDir $requiredFile))) {
        throw "打包目录缺少 $requiredFile，请先运行 scripts\fetch-libs.ps1。"
    }
}
if (-not (Test-Path "$buildDir\libs\rapid\rapid_models")) {
    throw "打包目录缺少 libs\rapid\rapid_models。"
}

if (-not $NoZip) {
    $zipDest = "$portablesDir\SnapFindPortable_v$nextVersion$suffix.zip"
    Compress-Archive -Path "$buildDir\SnapFind.exe", "$buildDir\libs" -DestinationPath $zipDest -CompressionLevel Optimal -Force
    Write-Host "Portable ZIP: $zipDest" -ForegroundColor Green

    # 校验 ZIP 只包含 SnapFind.exe 与 libs/**，防止废弃文件被带入便携包
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zipDest)
    try {
        $invalid = @($archive.Entries | Where-Object {
            $_.FullName -notmatch '^SnapFind\.exe$' -and
            $_.FullName -notmatch '^libs[/\\]?$' -and
            $_.FullName -notmatch '^libs[/\\]rapid[/\\]?$' -and
            $_.FullName -notmatch '^libs[/\\]rapid[/\\].+'
        })
        if ($invalid.Count -gt 0) {
            throw "Portable ZIP contains unexpected files: $($invalid.FullName -join ', ')"
        }

        # 反向校验：必需的运行库必须真的在 ZIP 里（见 #27）
        $entryNames = @($archive.Entries | ForEach-Object { $_.FullName })
        foreach ($requiredEntry in @("libs/rapid/onnxruntime.dll",
                                     "libs/rapid/onnxruntime_providers_shared.dll",
                                     "libs/rapid/libSkiaSharp.dll")) {
            if ($entryNames -notcontains $requiredEntry) {
                throw "Portable ZIP 缺少 $requiredEntry（见 #27）。"
            }
        }
    } finally {
        $archive.Dispose()
    }
}

if (-not $NoInstaller) {
    $isccPath = "$workspaceRoot\tools\InnoSetup\ISCC.exe"
    if (-not (Test-Path $isccPath)) { throw "Inno Setup compiler not found: $isccPath" }

    & $isccPath /DAppVersion=$nextVersion /DOutputSuffix=$suffix /DIncludeScriptModels=$includeModels /DPublishDir="$buildDir" /O"$installersDir" "$srcDir\setup.iss"
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed: $LASTEXITCODE" }
    Write-Host "Installer: $installersDir\SnapFindSetup_v$nextVersion$suffix.exe" -ForegroundColor Green
}

# 校验清单：应用下载后会按 Release 里的 SHA256SUMS.txt 比对 SHA-256，
# 不一致直接删包不执行（第三方加速链路防换包）。生成后需和 zip/exe 一起上传到 Release。
$sumsPath = Join-Path $workspaceRoot "releases\SHA256SUMS.txt"
$sumTargets = @()
$sumTargets += @(Get-ChildItem -Path $portablesDir -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match "^SnapFindPortable_v$([regex]::Escape($nextVersion))(-full)?\.zip$" } | ForEach-Object FullName)
$sumTargets += @(Get-ChildItem -Path $installersDir -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match "^SnapFindSetup_v$([regex]::Escape($nextVersion))(-full)?\.exe$" } | ForEach-Object FullName)
$sumLines = @()
foreach ($f in $sumTargets) {
    if (Test-Path $f) {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        $fs = [System.IO.File]::OpenRead($f)
        try { $h = ([BitConverter]::ToString($sha.ComputeHash($fs))).Replace('-', '') }
        finally { $fs.Dispose(); $sha.Dispose() }
        $sumLines += "$h  $(Split-Path $f -Leaf)"
    }
}
if ($sumLines.Count -gt 0) {
    $sumLines | Set-Content -Path $sumsPath -Encoding ASCII
    Write-Host "Checksums: $sumsPath" -ForegroundColor Green
    $sumLines | ForEach-Object { Write-Host "  $_" }
} else {
    Write-Host "No artifacts to hash." -ForegroundColor Yellow
}

Write-Host "Build complete: v$nextVersion" -ForegroundColor Green
