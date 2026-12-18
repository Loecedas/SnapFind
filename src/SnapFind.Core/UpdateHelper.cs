using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    public static class UpdateHelper
    {
        /// <summary>首选 GitHub 加速前缀：配置为 <c>mirror</c> 时优先使用，<c>auto</c> 时作为官方源的后备。</summary>
        public const string MirrorPrefix = "https://ghproxy.net/";

        /// <summary>备用加速前缀：首选镜像不可用时继续回退。</summary>
        public const string SecondaryMirrorPrefix = "https://gh-proxy.com/";

        /// <summary>镜像前缀按优先级排列。</summary>
        public static readonly System.Collections.Generic.IReadOnlyList<string> MirrorPrefixes =
            new[] { MirrorPrefix, SecondaryMirrorPrefix };

        /// <summary>单个地址的尝试超时：超时即换下一个源，不让用户干等。</summary>
        public static readonly System.TimeSpan AttemptTimeout = System.TimeSpan.FromSeconds(8);

        /// <summary>Release 里附带的校验清单文件名。</summary>
        public const string Sha256SumsFileName = "SHA256SUMS.txt";

        public const string InstallerSilentArgs = "/SILENT /SUPPRESSMSGBOXES /NORESTART /SP-";

        public static System.Net.Http.HttpClient CreateClient(System.TimeSpan? attemptTimeout = null)
        {
            var handler = new System.Net.Http.SocketsHttpHandler
            {
                ConnectTimeout = AttemptTimeout,
                AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
            };
            return new System.Net.Http.HttpClient(handler)
            {
                Timeout = attemptTimeout ?? System.TimeSpan.FromMinutes(2)
            };
        }

        public static string? SelectAsset(IEnumerable<string> assets, bool isInstalled)
        {
            string[] names = assets.ToArray();

            if (isInstalled)
            {
                return names.FirstOrDefault(name =>
                           name.StartsWith("SnapFindSetup_v", StringComparison.OrdinalIgnoreCase) &&
                           name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                           !name.EndsWith(".7z.exe", StringComparison.OrdinalIgnoreCase))
                       ?? names.FirstOrDefault(name =>
                           name.StartsWith("SnapFindSetup_", StringComparison.OrdinalIgnoreCase) &&
                           name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                           !name.EndsWith(".7z.exe", StringComparison.OrdinalIgnoreCase));
            }

            return names.FirstOrDefault(name =>
                       name.StartsWith("SnapFindPortable_v", StringComparison.OrdinalIgnoreCase) &&
                       name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                   ?? names.FirstOrDefault(name =>
                       name.StartsWith("SnapFindPortable_", StringComparison.OrdinalIgnoreCase) &&
                       name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                   ?? names.FirstOrDefault(name =>
                       name.StartsWith("SnapFindPortable_", StringComparison.OrdinalIgnoreCase) &&
                       name.EndsWith(".7z.exe", StringComparison.OrdinalIgnoreCase))
                   ?? names.FirstOrDefault(name =>
                       name.StartsWith("SnapFindPortable_", StringComparison.OrdinalIgnoreCase) &&
                       name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>把官方下载地址重写成加速镜像地址（多个镜像按优先级返回；Gitee 地址不套用 GitHub 代理）。</summary>
        public static System.Collections.Generic.IReadOnlyList<string> ToMirrorUrls(string officialUrl)
        {
            var list = new System.Collections.Generic.List<string>();
            if (string.IsNullOrWhiteSpace(officialUrl)) return list;
            if (officialUrl.StartsWith("https://gitee.com/", StringComparison.OrdinalIgnoreCase)
                || officialUrl.StartsWith("http://gitee.com/", StringComparison.OrdinalIgnoreCase))
            {
                return list;
            }

            foreach (string prefix in MirrorPrefixes)
            {
                if (officialUrl.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(prefix + officialUrl);
            }
            return list;
        }

        public static bool IsMirrorUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            foreach (string prefix in MirrorPrefixes)
            {
                if (url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static System.Collections.Generic.IReadOnlyList<string> BuildDownloadCandidates(
            string officialUrl, string? source, string? lastGoodSource = null)
        {
            var list = new System.Collections.Generic.List<string>();
            if (string.IsNullOrWhiteSpace(officialUrl)) return list;

            var mirrors = ToMirrorUrls(officialUrl);
            switch ((source ?? "auto").Trim().ToLowerInvariant())
            {
                case "official":
                    list.Add(officialUrl);
                    break;
                case "mirror":
                    list.AddRange(mirrors);
                    list.Add(officialUrl);
                    break;
                default: // auto
                    if (string.Equals(lastGoodSource, UpdateSourcePlanner.Mirror, System.StringComparison.OrdinalIgnoreCase))
                    {
                        list.AddRange(mirrors);
                        list.Add(officialUrl);
                    }
                    else
                    {
                        list.Add(officialUrl);
                        list.AddRange(mirrors);
                    }
                    break;
            }

            return System.Linq.Enumerable.ToList(
                System.Linq.Enumerable.Distinct(list, System.StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>在 SHA256SUMS 文本里找出指定文件名的摘要（大小写不敏感，兼容 "hash  name" 与 "hash *name"）。</summary>
        public static string? FindSha256For(string? sumsText, string fileName)
        {
            if (string.IsNullOrWhiteSpace(sumsText) || string.IsNullOrWhiteSpace(fileName)) return null;

            foreach (string raw in sumsText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;

                int split = line.IndexOfAny(new[] { ' ', '\t' });
                if (split <= 0) continue;

                string hash = line.Substring(0, split).Trim();
                string name = line.Substring(split).Trim().TrimStart('*').Trim();

                // 兼容清单里带目录前缀的情况，只比对文件名
                int slash = name.LastIndexOfAny(new[] { '/', '\\' });
                if (slash >= 0) name = name.Substring(slash + 1);

                if (string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase))
                {
                    return hash;
                }
            }
            return null;
        }

        /// <summary>把 GitHub Release 的 digest 字段（如 sha256:&lt;hex&gt;）归一为 64 位十六进制；无效返回空串。</summary>
        public static string NormalizeSha256Digest(string? digest)
        {
            if (string.IsNullOrWhiteSpace(digest)) return "";
            string value = digest.Trim();
            const string prefix = "sha256:";
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(prefix.Length).Trim();
            }
            if (value.Length != 64) return "";
            foreach (char c in value)
            {
                if (!Uri.IsHexDigit(c)) return "";
            }
            return value.ToUpperInvariant();
        }

        /// <summary>计算文件 SHA-256（大写十六进制）。</summary>
        public static async Task<string> ComputeSha256Async(string filePath, CancellationToken token)
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            byte[] hash = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("X2"));
            return sb.ToString();
        }

        /// <summary>从候选地址里依次尝试下载文本（跟随下载源策略）。</summary>
        public static async Task<string?> TryDownloadTextAsync(
            HttpClient client, string url, CancellationToken token, string? source = null, string? lastGoodSource = null)
        {
            foreach (string candidate in BuildDownloadCandidates(url, source ?? "auto", lastGoodSource))
            {
                string? text = await TryGetTextAsync(client, candidate, token).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            return null;
        }

        public static Task<byte[]?> TryGetBytesAsync(HttpClient client, string url, CancellationToken token)
            => TryGetBytesWithProgressAsync(client, url, progress: null, token);

        public static async Task<byte[]?> TryGetBytesWithProgressAsync(
            HttpClient client,
            string url,
            IProgress<(long BytesRead, long? TotalBytes)>? progress,
            CancellationToken token)
        {
            try
            {
                using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;

                long? totalBytes = response.Content.Headers.ContentLength;
                if (progress == null)
                {
                    return await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
                }

                await using Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                using var ms = totalBytes is > 0 and <= int.MaxValue
                    ? new MemoryStream((int)totalBytes.Value)
                    : new MemoryStream();
                byte[] buffer = new byte[81920];
                long totalRead = 0;
                progress.Report((0, totalBytes));

                int read;
                while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    await ms.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    totalRead += read;
                    progress.Report((totalRead, totalBytes));
                }

                return ms.ToArray();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        public static async Task<string?> TryGetTextAsync(HttpClient client, string url, CancellationToken token)
        {
            byte[]? bytes = await TryGetBytesAsync(client, url, token).ConfigureAwait(false);
            return bytes == null ? null : Encoding.UTF8.GetString(bytes);
        }
    }
}
