using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    public sealed record PaddleInstallProgress(string Message, double? Percent = null);

    public static class PaddleRuntimeManager
    {
        private const string PaddleOcrVersion = "6.2.0";
        private const string PaddleRuntimeVersion = "3.3.0.1";
        private const string PaddleOcrSha256 = "6D4EFD3D7B63579A0B728EAE45E7EC45FB41415688FE58DAE10BF332C5E82FF2";
        private const string PaddleRuntimeSha256 = "2198A0D8E48E1DFE8B5AD55DC4F16A109D5CE6DC1188C048C75A19E52B4F255A";

        private static readonly HttpClient Http = CreateHttpClient();

        private static readonly string[] SharedFiles =
        {
            "PaddleOCRSharp.dll",
            "PaddleOCR.dll",
            "paddle_inference.dll",
            "paddle_yt_common.dll",
            "paddle_yt_phi.dll",
            "concrt140.dll",
            "libiomp5md.dll",
            "mkldnn.dll",
            "mklml.dll",
            "msvcp140.dll",
            "msvcp140_1.dll",
            "msvcp140_2.dll",
            "opencv_world470.dll",
            "tbb12.dll",
            "tbbmalloc.dll",
            "tbbmalloc_proxy.dll",
            "vcamp140.dll",
            "vccorlib140.dll",
            "vcomp140.dll",
            "vcruntime140.dll",
            "vcruntime140_1.dll",
            "yaml-cpp.dll",
            Path.Combine("inference", "PP-OCRv5_mobile_cls_infer", "inference.json"),
            Path.Combine("inference", "PP-OCRv5_mobile_cls_infer", "inference.pdiparams"),
            Path.Combine("inference", "PP-OCRv5_mobile_cls_infer", "inference.yml")
        };

        public static string RuntimeDirectory => Path.Combine(AppContext.BaseDirectory, "libs", "paddle");

        /// <summary>
        /// Paddle 目录写锁：运行库安装/删除与语系包安装/删除（ModelPacks）共用，
        /// 避免运行库重建 staging 时与语系包文件写入/清理互相踩踏。
        /// </summary>
        internal static SemaphoreSlim FileOperationGate { get; } = new SemaphoreSlim(1, 1);

        public static bool IsInstalled => IsInstalledFor(ConfigManager.Current.OcrModel);

        public static bool IsInstalledFor(string model)
        {
            return SharedFiles.Concat(GetModelFiles(model))
                .All(file => File.Exists(Path.Combine(RuntimeDirectory, file)));
        }

        public static string GetStatusText(bool english)
        {
            return GetStatusText(ConfigManager.Current.OcrModel, english);
        }

        public static string GetStatusText(string model, bool english)
        {
            if (IsInstalledFor(model))
            {
                return english ? "PaddleOCR is ready" : "PaddleOCR 已就绪";
            }

            bool hasRuntime = Directory.Exists(RuntimeDirectory)
                && Directory.EnumerateFileSystemEntries(RuntimeDirectory).Any();
            if (!hasRuntime)
            {
                return english ? "Not installed" : "尚未下载";
            }

            return english ? "Current model is incomplete · repair needed" : "当前模型不完整 · 需要修复";
        }

        public static async Task InstallAsync(
            string source,
            string model,
            IProgress<PaddleInstallProgress>? progress,
            CancellationToken cancellationToken)
        {
            string normalizedSource = ConfigManager.NormalizePaddleDownloadSource(source);
            string normalizedModel = NormalizeModel(model);
            List<string> failures = new List<string>();

            // 与 ModelPacks 的 Paddle 语系包安装/删除互斥：运行库替换 staging 期间不允许写 libs\paddle。
            await FileOperationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                foreach (string candidate in GetSourceOrder(normalizedSource))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        await InstallFromSourceAsync(candidate, normalizedModel, progress, cancellationToken).ConfigureAwait(false);
                        return;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{GetSourceName(candidate, false)}: {ex.Message}");
                        progress?.Report(new PaddleInstallProgress(
                            Localization.IsEnglish ? "Download source failed, trying fallback…" : "下载源失败，正在尝试备用源…"));
                    }
                }
            }
            finally
            {
                FileOperationGate.Release();
            }

            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        }

        public static bool TryRemove(out string error)
        {
            error = string.Empty;

            // 不做长时间阻塞：运行库安装或语系包下载/删除进行中时直接返回失败，由 UI 提示稍后重试。
            if (!FileOperationGate.Wait(0))
            {
                error = Localization.IsEnglish
                    ? "Another Paddle operation is in progress. Try again later."
                    : "另一个 Paddle 操作正在进行，请稍后重试。";
                return false;
            }

            try
            {
                if (Directory.Exists(RuntimeDirectory))
                {
                    // 递归删除整个 libs\paddle：运行库、主模型，以及仍位于程序目录的 Paddle 语系包
                    // （inference\{lang}_PP-OCRv5_rec_infer 与 ppocrv5_{lang}_dict.txt）会随运行库一起清理。
                    // 用户自定义存储根（ModelPackStorageRoot）或 %LOCALAPPDATA% 回退目录中的语系包不在 libs\paddle 下，不会被删除。
                    // 若只想移除语系包而保留运行库，请用 ModelPacks.RemoveAsync(ModelPackEngine.Paddle, id)。
                    Directory.Delete(RuntimeDirectory, true);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                FileOperationGate.Release();
            }
        }

        public static string GetSourceName(string source, bool english)
        {
            return ConfigManager.NormalizePaddleDownloadSource(source) switch
            {
                "official" => english ? "NuGet official" : "NuGet 官方源",
                "huawei" => english ? "Huawei Cloud mirror" : "华为云加速源",
                _ => english ? "Automatic" : "自动选择"
            };
        }

        private static async Task InstallFromSourceAsync(
            string source,
            string model,
            IProgress<PaddleInstallProgress>? progress,
            CancellationToken cancellationToken)
        {
            string operationRoot = Path.Combine(AppContext.BaseDirectory, "cache", $"paddle-install-{Guid.NewGuid():N}");
            string stagingRoot = Path.Combine(operationRoot, "runtime");
            string backupRoot = Path.Combine(operationRoot, "previous");
            Directory.CreateDirectory(stagingRoot);

            try
            {
                if (Directory.Exists(RuntimeDirectory))
                {
                    // 保留现有运行库目录内容（含仍位于程序目录的语系包）：重新安装运行库不应删掉程序目录里的语系模型。
                    // 用户自定义存储根/LOCALAPPDATA 回退目录中的语系包不受运行库重装影响。
                    CopyDirectory(RuntimeDirectory, stagingRoot);
                }

                string paddlePackage = Path.Combine(operationRoot, $"paddleocrsharp.{PaddleOcrVersion}.nupkg");
                string runtimePackage = Path.Combine(operationRoot, $"paddle.runtime.win_x64.{PaddleRuntimeVersion}.nupkg");

                progress?.Report(new PaddleInstallProgress(
                    Localization.IsEnglish ? $"Downloading runtime from {GetSourceName(source, true)}…" : $"正在从{GetSourceName(source, false)}下载运行库…", 0));
                await DownloadAsync(
                    GetPackageUri(source, "paddle.runtime.win_x64", PaddleRuntimeVersion),
                    runtimePackage,
                    progress,
                    0,
                    42,
                    cancellationToken).ConfigureAwait(false);

                progress?.Report(new PaddleInstallProgress(
                    Localization.IsEnglish ? "Downloading OCR engine and model…" : "正在下载 OCR 引擎与模型…", 43));
                await DownloadAsync(
                    GetPackageUri(source, "paddleocrsharp", PaddleOcrVersion),
                    paddlePackage,
                    progress,
                    43,
                    74,
                    cancellationToken).ConfigureAwait(false);

                progress?.Report(new PaddleInstallProgress(Localization.IsEnglish ? "Verifying packages…" : "正在校验安装包…", 76));
                VerifySha256(runtimePackage, PaddleRuntimeSha256);
                VerifySha256(paddlePackage, PaddleOcrSha256);

                progress?.Report(new PaddleInstallProgress(Localization.IsEnglish ? "Installing PaddleOCR…" : "正在安装 PaddleOCR…", 82));
                ExtractRuntimePackage(runtimePackage, stagingRoot);
                ExtractPaddlePackage(paddlePackage, stagingRoot, model);
                WriteBundledDictionary(stagingRoot, model);
                ValidateStaging(stagingRoot, model);
                WriteManifest(stagingRoot, source, model);

                Directory.CreateDirectory(Path.GetDirectoryName(RuntimeDirectory)!);
                if (Directory.Exists(RuntimeDirectory))
                {
                    Directory.Move(RuntimeDirectory, backupRoot);
                }

                try
                {
                    Directory.Move(stagingRoot, RuntimeDirectory);
                }
                catch
                {
                    if (Directory.Exists(backupRoot) && !Directory.Exists(RuntimeDirectory))
                    {
                        Directory.Move(backupRoot, RuntimeDirectory);
                    }
                    throw;
                }

                progress?.Report(new PaddleInstallProgress(
                    Localization.IsEnglish ? "PaddleOCR is ready" : "PaddleOCR 已下载并可切换使用", 100));
            }
            finally
            {
                TryDeleteDirectory(operationRoot);
            }
        }

        private static IEnumerable<string> GetModelFiles(string model)
        {
            string size = GetModelSize(model);
            yield return Path.Combine("inference", $"PP-OCRv6_{size}_det_infer", "inference.json");
            yield return Path.Combine("inference", $"PP-OCRv6_{size}_det_infer", "inference.pdiparams");
            yield return Path.Combine("inference", $"PP-OCRv6_{size}_det_infer", "inference.yml");
            yield return Path.Combine("inference", $"PP-OCRv6_{size}_rec_infer", "inference.json");
            yield return Path.Combine("inference", $"PP-OCRv6_{size}_rec_infer", "inference.pdiparams");
            yield return Path.Combine("inference", $"PP-OCRv6_{size}_rec_infer", "inference.yml");
            yield return Path.Combine("inference", size == "tiny" ? "ppocrv6_tiny_dict.txt" : "ppocrv6_dict.txt");
        }

        private static string NormalizeModel(string model)
        {
            return string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase)
                ? "PP-OCRv6_tiny"
                : "PP-OCRv6_small";
        }

        private static string GetModelSize(string model) => NormalizeModel(model) == "PP-OCRv6_tiny" ? "tiny" : "small";

        // 解压白名单只有：PaddleOCR.dll、PaddleOCRSharp.dll、PP-OCRv5_mobile_cls_infer、当前模型的 PP-OCRv6_{size}_det/rec_infer。
        // 刻意不含 PP-OCRv5 语系 rec 模型（*_PP-OCRv5_rec_infer）与 ppocrv5_*_dict，且 ValidateStaging / WriteBundledDictionary
        // 也只校验/写入主模型词典，因此 PaddleOCR 运行库不提供 OcrHelper 的 7 个语系包（OcrHelper.ModelPackSource.Unsupported）。
        private static void ExtractPaddlePackage(string packagePath, string destinationRoot, string model)
        {
            string size = GetModelSize(model);
            string modelPrefix = $"build/ytLib/inference/PP-OCRv6_{size}_";

            using ZipArchive archive = ZipFile.OpenRead(packagePath);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string normalized = entry.FullName.Replace('\\', '/');
                string? relative = normalized switch
                {
                    "lib/net8.0/PaddleOCRSharp.dll" => "PaddleOCRSharp.dll",
                    "build/ytLib/PaddleOCR.dll" => "PaddleOCR.dll",
                    _ when normalized.StartsWith("build/ytLib/inference/PP-OCRv5_mobile_cls_infer/", StringComparison.OrdinalIgnoreCase) =>
                        normalized["build/ytLib/".Length..],
                    _ when normalized.StartsWith(modelPrefix, StringComparison.OrdinalIgnoreCase) =>
                        normalized["build/ytLib/".Length..],
                    _ => null
                };

                if (relative != null)
                {
                    ExtractEntry(entry, destinationRoot, relative);
                }
            }
        }

        private static void WriteBundledDictionary(string destinationRoot, string model)
        {
            string fileName = GetModelSize(model) == "tiny" ? "ppocrv6_tiny_dict.txt" : "ppocrv6_dict.txt";
            string resourceName = $"SnapFind.Resources.{fileName}";
            using Stream resource = typeof(PaddleRuntimeManager).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidDataException($"Bundled Paddle dictionary is missing: {resourceName}");
            string destination = Path.Combine(destinationRoot, "inference", fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using FileStream target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            resource.CopyTo(target);
        }

        private static void ExtractRuntimePackage(string packagePath, string destinationRoot)
        {
            using ZipArchive archive = ZipFile.OpenRead(packagePath);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string normalized = entry.FullName.Replace('\\', '/');
                if (normalized.StartsWith("build/win_x64/", StringComparison.OrdinalIgnoreCase))
                {
                    ExtractEntry(entry, destinationRoot, normalized["build/win_x64/".Length..]);
                }
            }
        }

        private static void ExtractEntry(ZipArchiveEntry entry, string destinationRoot, string relative)
        {
            string normalizedRelative = relative.Replace('/', Path.DirectorySeparatorChar);
            string destination = Path.GetFullPath(Path.Combine(destinationRoot, normalizedRelative));
            string root = Path.GetFullPath(destinationRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Paddle package contains an unsafe path.");
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, true);
        }

        private static void ValidateStaging(string stagingRoot, string model)
        {
            // 只校验运行库与主模型；语系包属于可选内容（实际位置由 ModelPacks.GetStorageRoot 决定，
            // 可能在程序目录 proxy/overlay 也可能在用户存储根），由 ModelPacks 单独安装/校验，缺失不影响运行库本身可用。
            string? missing = SharedFiles.Concat(GetModelFiles(model))
                .FirstOrDefault(file => !File.Exists(Path.Combine(stagingRoot, file)));
            if (missing != null)
            {
                throw new InvalidDataException($"Paddle package is missing {missing}.");
            }
        }

        private static void WriteManifest(string stagingRoot, string source, string model)
        {
            var manifest = new
            {
                paddleocrsharp = PaddleOcrVersion,
                paddleRuntime = PaddleRuntimeVersion,
                model = NormalizeModel(model),
                source,
                installedAtUtc = DateTime.UtcNow
            };
            File.WriteAllText(
                Path.Combine(stagingRoot, "snapfind-runtime.json"),
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }

        private static async Task DownloadAsync(
            Uri uri,
            string destination,
            IProgress<PaddleInstallProgress>? progress,
            double startPercent,
            double endPercent,
            CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using FileStream target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);

            byte[] buffer = new byte[81920];
            long received = 0;
            int lastPercent = -1;
            while (true)
            {
                int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                received += read;
                if (total is not > 0) continue;

                double ratio = Math.Clamp((double)received / total.Value, 0, 1);
                int percent = (int)Math.Floor(startPercent + ((endPercent - startPercent) * ratio));
                if (percent == lastPercent) continue;
                lastPercent = percent;
                progress?.Report(new PaddleInstallProgress(
                    Localization.IsEnglish ? $"Downloading… {percent}%" : $"正在下载… {percent}%", percent));
            }
        }

        private static void VerifySha256(string path, string expected)
        {
            using FileStream stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"SHA256 mismatch for {Path.GetFileName(path)}.");
            }
        }

        private static Uri GetPackageUri(string source, string packageId, string version)
        {
            string normalizedSource = ConfigManager.NormalizePaddleDownloadSource(source);
            string root = normalizedSource == "huawei"
                ? "https://mirrors.huaweicloud.com/artifactory/api/nuget/v3/nuget-remote"
                : "https://api.nuget.org/v3-flatcontainer";
            return new Uri($"{root}/{packageId}/{version}/{packageId}.{version}.nupkg");
        }

        private static IEnumerable<string> GetSourceOrder(string source)
        {
            return ConfigManager.NormalizePaddleDownloadSource(source) switch
            {
                "official" => new[] { "official" },
                "huawei" => new[] { "huawei" },
                _ => new[] { "official", "huawei" }
            };
        }

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SnapFind/2.5.5");
            return client;
        }

        private static void CopyDirectory(string sourceRoot, string destinationRoot)
        {
            Directory.CreateDirectory(destinationRoot);
            foreach (string directory in Directory.EnumerateDirectories(sourceRoot, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(Path.Combine(destinationRoot, Path.GetRelativePath(sourceRoot, directory)));
            }

            foreach (string file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(destinationRoot, Path.GetRelativePath(sourceRoot, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, true);
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }
    }
}
