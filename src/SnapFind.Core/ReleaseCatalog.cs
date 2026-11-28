using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    /// <summary>
    /// 更新信息获取：GitHub API 直连 → 加速镜像包裹的 API，逐级回退。
    /// 只认 GitHub，不读取任何自建站点或第三方镜像站点的清单。
    /// </summary>
    public static class ReleaseCatalog
    {
        public const string GitHubApiUrl = "https://api.github.com/repos/Loecedas/SnapFind/releases/latest";

        public static bool IsInstalledEdition()
        {
            try
            {
                return Directory.EnumerateFiles(AppContext.BaseDirectory, "unins*.exe")
                    .Any(path => Path.GetFileName(path).StartsWith("unins", StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return false;
            }
        }

        public static async Task<GitHubRelease?> FetchAsync(bool isInstalled, CancellationToken token)
        {
            var stopwatch = Stopwatch.StartNew();
            foreach (string candidate in UpdateHelper.BuildCheckCandidates(GitHubApiUrl))
            {
                GitHubRelease? release;
                try
                {
                    release = await FetchFromApiAsync(candidate, isInstalled, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    continue;
                }

                if (release != null)
                {
                    stopwatch.Stop();
                    release.DurationMs = stopwatch.ElapsedMilliseconds;
                    return release;
                }
            }

            return null;
        }

        private static async Task<GitHubRelease?> FetchFromApiAsync(string url, bool isInstalled, CancellationToken token)
        {
            using var client = UpdateHelper.CreateClient(UpdateHelper.AttemptTimeout);
            string? json = await UpdateHelper.TryGetTextAsync(client, url, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json)) return null;

            using var doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out JsonElement tagElement) ? tagElement.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(tagName)) return null;

            string body = root.TryGetProperty("body", out JsonElement bodyElement) ? bodyElement.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out JsonElement htmlElement) ? htmlElement.GetString() ?? "" : "";

            var assetNames = new List<string>();
            var assets = new Dictionary<string, (string Url, long Size)>(StringComparer.OrdinalIgnoreCase);
            string sumsUrl = "";

            if (root.TryGetProperty("assets", out JsonElement assetsValue) && assetsValue.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assetsValue.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out JsonElement nameElement) ? nameElement.GetString() ?? "" : "";
                    string downloadUrl = asset.TryGetProperty("browser_download_url", out JsonElement urlElement) ? urlElement.GetString() ?? "" : "";
                    long size = asset.TryGetProperty("size", out JsonElement sizeElement) && sizeElement.TryGetInt64(out long parsedSize) ? parsedSize : 0;

                    if (name.Length == 0 || downloadUrl.Length == 0) continue;
                    assetNames.Add(name);
                    assets[name] = (downloadUrl, size);

                    if (string.Equals(name, UpdateHelper.Sha256SumsFileName, StringComparison.OrdinalIgnoreCase)) sumsUrl = downloadUrl;
                }
            }

            string? matchedName = UpdateHelper.SelectAsset(assetNames, isInstalled);
            string downloadCandidate = "";
            long packageSize = 0;
            if (matchedName != null && assets.TryGetValue(matchedName, out var matched))
            {
                downloadCandidate = matched.Url;
                packageSize = matched.Size;
            }
            if (downloadCandidate.Length == 0) downloadCandidate = htmlUrl;

            DateTimeOffset? publishedAt = null;
            if (root.TryGetProperty("published_at", out JsonElement publishedElement)
                && DateTimeOffset.TryParse(publishedElement.GetString(), out DateTimeOffset parsedPublished))
            {
                publishedAt = parsedPublished;
            }

            return new GitHubRelease
            {
                TagName = tagName,
                Body = body,
                HtmlUrl = htmlUrl,
                DownloadUrl = downloadCandidate,
                Sha256SumsUrl = sumsUrl,
                Size = packageSize,
                Source = "github",
                PublishedAt = publishedAt
            };
        }
    }
}
