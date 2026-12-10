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

        // 注：发布签名链路已移除（应更新只走 GitHub + 加速镜像，包完整性由 SHA256SUMS.txt 校验）。

        /// <summary>安装包静默升级参数（集中定义，避免再手写成错拼）。</summary>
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

        public static bool IsHttpsUrl(string? url) =>
            System.Uri.TryCreate(url, System.UriKind.Absolute, out System.Uri? uri)
            && string.Equals(uri.Scheme, System.Uri.UriSchemeHttps, System.StringComparison.OrdinalIgnoreCase);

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

        public static string ToMirrorUrl(string officialUrl)
        {
            var mirrors = ToMirrorUrls(officialUrl);
            return mirrors.Count > 0 ? mirrors[0] : officialUrl;
        }

        /// <summary>
        /// 按下载源返回候选地址（按优先级）：
        /// official = 仅官方；auto = 官方优先，失败后依次尝试镜像；mirror = 镜像优先，最后回退官方。
        /// </summary>
        public static System.Collections.Generic.IReadOnlyList<string> BuildDownloadCandidates(string officialUrl, string? source)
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
                    list.Add(officialUrl);
                    list.AddRange(mirrors);
                    break;
            }

            return System.Linq.Enumerable.ToList(
                System.Linq.Enumerable.Distinct(list, System.StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>检查更新的候选源：官方 API → 各加速镜像包裹的 API。只认 GitHub。</summary>
        public static System.Collections.Generic.IReadOnlyList<string> BuildCheckCandidates(string apiUrl)
        {
            var list = new System.Collections.Generic.List<string>();
            if (string.IsNullOrWhiteSpace(apiUrl)) return list;

            list.Add(apiUrl);
            list.AddRange(ToMirrorUrls(apiUrl));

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

        /// <summary>计算文件 SHA-256（大写十六进制）。</summary>
        public static async Task<string> ComputeSha256Async(string filePath, CancellationToken token)
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            byte[] hash = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("X2"));
            return sb.ToString();
        }

        private static int s_mainlandChinaCache = -1; // -1=未知, 0=否, 1=是
        private static readonly SemaphoreSlim s_geoGate = new(1, 1);

        /// <summary>已缓存的中国大陆 IP 检测结果（未检测过时为 null）。</summary>
        public static bool? IsMainlandChinaCached => s_mainlandChinaCache switch
        {
            1 => true,
            0 => false,
            _ => null
        };

        /// <summary>检测当前公网 IP 是否位于中国大陆（结果按会话缓存，超时 2 秒自动回退）。</summary>
        public static async Task<bool> IsMainlandChinaAsync(CancellationToken token = default)
        {
            int cached = Volatile.Read(ref s_mainlandChinaCache);
            if (cached >= 0) return cached == 1;

            await s_geoGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                cached = Volatile.Read(ref s_mainlandChinaCache);
                if (cached >= 0) return cached == 1;

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));
                using var client = CreateClient(TimeSpan.FromSeconds(2));

                Task<string?> t1 = ProbeCountryFromCloudflareAsync(client, timeoutCts.Token);
                Task<string?> t2 = TryGetTextAsync(client, "https://ipinfo.io/country", timeoutCts.Token);

                var pending = new System.Collections.Generic.List<Task<string?>> { t1, t2 };
                string? country = null;
                while (pending.Count > 0)
                {
                    Task<string?> done = await Task.WhenAny(pending).ConfigureAwait(false);
                    pending.Remove(done);
                    try
                    {
                        string? code = (await done.ConfigureAwait(false))?.Trim().ToUpperInvariant();
                        if (!string.IsNullOrEmpty(code) && code.Length == 2 && char.IsLetter(code[0]) && char.IsLetter(code[1]))
                        {
                            country = code;
                            break;
                        }
                    }
                    catch { }
                }

                timeoutCts.Cancel();
                bool isCn = string.Equals(country, "CN", StringComparison.OrdinalIgnoreCase);
                Volatile.Write(ref s_mainlandChinaCache, isCn ? 1 : 0);
                return isCn;
            }
            catch
            {
                return false;
            }
            finally
            {
                s_geoGate.Release();
            }
        }

        private static async Task<string?> ProbeCountryFromCloudflareAsync(HttpClient client, CancellationToken token)
        {
            string? trace = await TryGetTextAsync(client, "https://www.cloudflare.com/cdn-cgi/trace", token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(trace)) return null;

            foreach (string raw in trace.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("loc=", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(4).Trim();
                }
            }
            return null;
        }

        /// <summary>从候选地址里依次尝试下载文本（跟随下载源策略）。</summary>
        public static async Task<string?> TryDownloadTextAsync(
            HttpClient client, string url, CancellationToken token, string? source = null)
        {
            foreach (string candidate in BuildDownloadCandidates(url, source ?? "auto"))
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
