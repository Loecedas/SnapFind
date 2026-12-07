using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    /// <summary>
    /// RapidOCR 档位模型的按需下载（默认只随包 tiny；small 由用户点下载）。
    ///
    /// 刻意不复用 ModelPacks：那套是“语系包”清单驱动、带安装/卸载/状态机；
    /// 档位只有两档、文件固定，硬编码三件套 + 校验 sha256 更简单（KISS）。
    /// </summary>
    public static class RapidTierInstaller
    {
        private const string BaseUrl = "https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0";

        private sealed record TierFile(string UrlPath, string FileName, string Sha256, long Bytes);

        private static readonly Dictionary<string, TierFile[]> Tiers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["PP-OCRv6_small"] = new[]
            {
                new TierFile("onnx/PP-OCRv6/det/PP-OCRv6_det_small.onnx",
                    "PP-OCRv6_det_small.onnx", "090f04abcd9d9a7498bc4ebf677e4cb9bdce1fe4197ddb7e529f1ef44e1ff94f", 9929594),
                new TierFile("onnx/PP-OCRv6/rec/PP-OCRv6_rec_small.onnx",
                    "PP-OCRv6_rec_small.onnx", "6f327246b50388f3c176ae304bd95767ea6dc0c9ae92153ef8cbe210b3c14884", 21234383),
                new TierFile("paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt",
                    "ppocrv6_dict.txt", "b5f2bfe2bdd9448429e3e82b51c789775d9b42f2403d082b00662eb77e401c5d", 74947)
            }
        };

        /// <summary>该档位是否可下载（有清单）。</summary>
        public static bool IsDownloadable(string tier) => Tiers.ContainsKey(tier);

        /// <summary>下载该档位到程序目录的 rapid_models，校验大小与 sha256 后原子落盘。</summary>
        public static async Task InstallAsync(string tier, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            if (!Tiers.TryGetValue(tier, out TierFile[]? files))
            {
                throw new InvalidOperationException($"Unknown tier: {tier}");
            }

            string modelsDir = OcrHelper.ResolveRapidModelsDirectoryForInstall();
            Directory.CreateDirectory(modelsDir);

            long totalBytes = files.Sum(f => f.Bytes);
            long doneBytes = 0;

            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(AppUserAgent.Value);

            foreach (TierFile file in files)
            {
                string target = Path.Combine(modelsDir, file.FileName);
                if (File.Exists(target) && new FileInfo(target).Length == file.Bytes)
                {
                    doneBytes += file.Bytes;
                    progress?.Report(totalBytes == 0 ? 1 : doneBytes / (double)totalBytes);
                    continue;
                }

                string temp = target + ".download";
                using (var response = await client.GetAsync($"{BaseUrl}/{file.UrlPath}",
                    HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    await using var destination = File.Create(temp);

                    var buffer = new byte[81920];
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        doneBytes += read;
                        progress?.Report(totalBytes == 0 ? 1 : Math.Min(1, doneBytes / (double)totalBytes));
                    }
                }

                var info = new FileInfo(temp);
                if (info.Length != file.Bytes)
                {
                    File.Delete(temp);
                    throw new InvalidDataException($"尺寸不符：{file.FileName}");
                }

                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(temp))
                {
                    string actual = Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
                    if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        stream.Dispose();
                        File.Delete(temp);
                        throw new InvalidDataException($"校验失败：{file.FileName}");
                    }
                }

                File.Move(temp, target, overwrite: true);
            }

            progress?.Report(1);
        }
    }
}
