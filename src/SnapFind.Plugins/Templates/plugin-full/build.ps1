# 构建示例插件并打包为可导入的 zip
$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$root = $PSScriptRoot
$project = Join-Path $root "SnapFind.Plugin.Sample.csproj"
$out = Join-Path $root "out"
$zip = Join-Path $root "SnapFind.Plugin.Sample.zip"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

dotnet publish $project -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

Copy-Item (Join-Path $root "plugin.json") $out -Force

# 移除宿主自带/不应打包的框架程序集（契约由宿主共享；Windows SDK / WinRT / WPF 宿主已自带），
# 否则 zip 会膨胀到 20MB+ 并可能与宿主重复加载。
$strip = @(
    'SnapFind.Plugin.Abstractions.dll',
    'Microsoft.Windows.SDK.NET.dll',
    'WinRT.Runtime.dll',
    'WindowsBase.dll',
    'PresentationCore.dll',
    'PresentationFramework.dll',
    'System.Xaml.dll'
)
foreach ($name in $strip) {
    $p = Join-Path $out $name
    if (Test-Path $p) { Remove-Item $p -Force }
}

Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip -Force
Write-Host "Plugin package: $zip" -ForegroundColor Green
