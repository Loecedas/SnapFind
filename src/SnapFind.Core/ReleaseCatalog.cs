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
        public const string GiteeApiUrl = "https://gitee.com/api/v5/repos/loecedas/SnapFind/releases/latest";
        public const string GiteeReleasesPageUrl = "https://gitee.com/loecedas/SnapFind/releases";
        public const string PluginGitHubApiUrl = "https://api.github.com/repos/Loecedas/SnapFind.Plugin/releases/latest";
        public const string PluginGiteeApiUrl = "https://gitee.com/api/v5/repos/loecedas/SnapFind.Plugin/releases/latest";
        public const string PluginReleasesPageUrl = "https://github.com/Loecedas/SnapFind.Plugin/releases";
        public const string PluginGiteeReleasesPageUrl = "https://gitee.com/loecedas/SnapFind.Plugin/releases";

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

        public static Task<GitHubRelease?> FetchAsync(bool isInstalled, CancellationToken token)
            => FetchAsync(GitHubApiUrl, isInstalled, token);

        public static async Task<GitHubRelease?> FetchAsync(string apiUrl, bool isInstalled, CancellationToken token)
        {
            var stopwatch = Stopwatch.StartNew();
            var diagnostics = new List<string>();

            // 检测到中国大陆 IP 时优先直连 Gitee 最新 Release，失败再回退 GitHub 及镜像
            string? giteeUrl = ResolveGiteeApiUrl(apiUrl, out string giteePageUrl);
            if (giteeUrl != null && await UpdateHelper.IsMainlandChinaAsync(token).ConfigureAwait(false))
            {
                var giteeWatch = Stopwatch.StartNew();
                try
                {
                    GitHubRelease? giteeRelease = await FetchFromApiAsync(giteeUrl, isInstalled, token, sourceName: "gitee", fallbackHtmlUrl: giteePageUrl).ConfigureAwait(false);
                    if (giteeRelease != null)
                    {
                        stopwatch.Stop();
                        giteeRelease.DurationMs = stopwatch.ElapsedMilliseconds;
                        LastFetchDiagnostics = $"geo=CN | {giteeUrl} ok {giteeWatch.ElapsedMilliseconds}ms | total {stopwatch.ElapsedMilliseconds}ms";
                        return giteeRelease;
                    }
                    diagnostics.Add($"geo=CN | {giteeUrl} empty {giteeWatch.ElapsedMilliseconds}ms");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    diagnostics.Add($"geo=CN | {giteeUrl} fail {giteeWatch.ElapsedMilliseconds}ms {ex.GetBaseException().Message}");
                }
            }

            var candidates = UpdateHelper.BuildCheckCandidates(apiUrl).ToList();
            var attempts = new List<(string Url, Task<GitHubRelease?> Task, Stopwatch Elapsed)>();

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
            foreach (string url in candidates)
            {
                attempts.Add((url, FetchFromApiAsync(url, isInstalled, linked.Token), Stopwatch.StartNew()));
            }

            GitHubRelease? result = null;
            while (attempts.Count > 0)
            {
                Task<GitHubRelease?> completed = await Task.WhenAny(attempts.Select(a => a.Task)).ConfigureAwait(false);
                int index = attempts.FindIndex(a => ReferenceEquals(a.Task, completed));
                var attempt = attempts[index];
                attempts.RemoveAt(index);

                try
                {
                    GitHubRelease? release = await completed.ConfigureAwait(false);
                    if (release != null)
                    {
                        diagnostics.Add($"{attempt.Url} ok {attempt.Elapsed.ElapsedMilliseconds}ms");
                        result = release;
                        break;
                    }
                    diagnostics.Add($"{attempt.Url} empty {attempt.Elapsed.ElapsedMilliseconds}ms");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    diagnostics.Add($"{attempt.Url} fail {attempt.Elapsed.ElapsedMilliseconds}ms {ex.GetBaseException().Message}");
                }
            }

            // 先记录落败的并发请求（超时/较慢被取消），再取消并观察异常，避免未观察任务异常。
            foreach (var pending in attempts)
            {
                diagnostics.Add($"{pending.Url} cancelled {pending.Elapsed.ElapsedMilliseconds}ms");
            }
            linked.Cancel();
            foreach (var pending in attempts)
            {
                _ = pending.Task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.ExecuteSynchronously);
            }

            stopwatch.Stop();
            LastFetchDiagnostics = string.Join(" | ", diagnostics) + $" | total {stopwatch.ElapsedMilliseconds}ms";

            if (result != null)
            {
                result.DurationMs = stopwatch.ElapsedMilliseconds;
            }
            return result;
        }

        /// <summary>上次检查更新的逐源耗时与失败原因（诊断日志用）。</summary>
        public static string LastFetchDiagnostics { get; private set; } = "";

        /// <summary>检查更新使用的单源超时：版本 JSON 很小，4 秒足够。</summary>
        public static TimeSpan CheckAttemptTimeout => TimeSpan.FromSeconds(4);

        private static string? ResolveGiteeApiUrl(string apiUrl, out string fallbackPageUrl)
        {
            if (string.Equals(apiUrl, GitHubApiUrl, StringComparison.OrdinalIgnoreCase))
            {
                fallbackPageUrl = GiteeReleasesPageUrl;
                return GiteeApiUrl;
            }
            if (string.Equals(apiUrl, PluginGitHubApiUrl, StringComparison.OrdinalIgnoreCase))
            {
                fallbackPageUrl = PluginGiteeReleasesPageUrl;
                return PluginGiteeApiUrl;
            }
            fallbackPageUrl = "";
            return null;
        }

        private static async Task<GitHubRelease?> FetchFromApiAsync(string url, bool isInstalled, CancellationToken token, string sourceName = "github", string fallbackHtmlUrl = "")
        {
            using var client = UpdateHelper.CreateClient(CheckAttemptTimeout);
            string? json = await UpdateHelper.TryGetTextAsync(client, url, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json)) return null;

            using var doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out JsonElement tagElement) ? tagElement.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(tagName)) return null;

            string body = root.TryGetProperty("body", out JsonElement bodyElement) ? bodyElement.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out JsonElement htmlElement) ? htmlElement.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(htmlUrl)) htmlUrl = fallbackHtmlUrl;

            var assetNames = new List<string>();
            var assets = new Dictionary<string, (string Url, long Size)>(StringComparer.OrdinalIgnoreCase);
            var assetList = new List<GitHubReleaseAsset>();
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
                    assetList.Add(new GitHubReleaseAsset { Name = name, DownloadUrl = downloadUrl, Size = size });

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
                Source = sourceName,
                PublishedAt = publishedAt,
                Assets = assetList
            };
        }

        private static readonly string[] ContainerHeadings =
        {
            "更新内容", "更新日志", "What's New", "Changelog", "Changes", "Release Notes"
        };

        private static readonly (string Token, string[] Aliases)[] KnownPluginAliases =
        {
            ("TableOcr", new[] { "表格识别", "Table OCR", "TableOcr" }),
            ("CodeScanner", new[] { "二维码与条码", "二维码", "QR & Barcode", "CodeScanner" }),
            ("CaptureStudio", new[] { "截图工坊", "Screenshot Studio", "CaptureStudio" }),
            ("Translation", new[] { "划词翻译", "翻译", "Translation", "Translate" })
        };

        /// <summary>将插件发布说明裁剪为仅包含本次可更新插件的小节，移除未安装插件与冗余汇总引用。</summary>
        public static string FilterPluginChangelogForUpdated(
            string body,
            IReadOnlyCollection<(string Name, string Id)> updatedPlugins)
        {
            if (string.IsNullOrWhiteSpace(body) || updatedPlugins == null || updatedPlugins.Count == 0)
            {
                return "";
            }

            string[] lines = body.Replace("\r\n", "\n").Split('\n');
            var kept = new List<string>(lines.Length);
            var fallback = new List<string>(lines.Length);
            string? pendingSectionHeader = null;
            bool seenPluginHeading = false;
            bool inMatchedPluginSection = false;

            foreach (string raw in lines)
            {
                string trimmed = raw.Trim();

                if (trimmed.StartsWith(">", StringComparison.Ordinal)
                    && (trimmed.Contains("本次更新", StringComparison.Ordinal)
                        || trimmed.Contains("This update", StringComparison.OrdinalIgnoreCase)
                        || trimmed.Contains("Updated extensions", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                fallback.Add(raw);

                if (trimmed.StartsWith("## ", StringComparison.Ordinal) || trimmed.StartsWith("### ", StringComparison.Ordinal))
                {
                    string cleanHeading = trimmed.TrimStart('#', ' ').Replace("**", "").Replace("`", "").Trim();
                    if (ContainerHeadings.Any(h => string.Equals(cleanHeading, h, StringComparison.OrdinalIgnoreCase)))
                    {
                        pendingSectionHeader = raw;
                        inMatchedPluginSection = false;
                        continue;
                    }

                    seenPluginHeading = true;
                    inMatchedPluginSection = MatchesUpdatedPlugin(cleanHeading, updatedPlugins);
                    if (inMatchedPluginSection)
                    {
                        if (!string.IsNullOrEmpty(pendingSectionHeader))
                        {
                            if (kept.Count > 0 && !string.IsNullOrWhiteSpace(kept[^1])) kept.Add("");
                            kept.Add(pendingSectionHeader);
                            pendingSectionHeader = null;
                        }
                        if (kept.Count > 0 && !string.IsNullOrWhiteSpace(kept[^1])) kept.Add("");
                        kept.Add(raw);
                    }
                    continue;
                }

                if (inMatchedPluginSection)
                {
                    if (kept.Count == 0 && string.IsNullOrWhiteSpace(raw)) continue;
                    kept.Add(raw);
                }
            }

            if (!seenPluginHeading)
            {
                return string.Join(Environment.NewLine, fallback).Trim();
            }

            return string.Join(Environment.NewLine, kept).Trim();
        }

        private static bool MatchesUpdatedPlugin(
            string cleanHeading,
            IReadOnlyCollection<(string Name, string Id)> updatedPlugins)
        {
            foreach (var (name, id) in updatedPlugins)
            {
                if (!string.IsNullOrWhiteSpace(name)
                    && cleanHeading.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(id))
                {
                    string trimmedId = id.Trim();
                    if (cleanHeading.Contains(trimmedId, StringComparison.OrdinalIgnoreCase)) return true;

                    int lastDot = trimmedId.LastIndexOf('.');
                    string shortId = lastDot >= 0 ? trimmedId[(lastDot + 1)..] : trimmedId;
                    if (!string.IsNullOrWhiteSpace(shortId)
                        && cleanHeading.Contains(shortId, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    foreach (var (token, aliases) in KnownPluginAliases)
                    {
                        if (trimmedId.Contains(token, StringComparison.OrdinalIgnoreCase)
                            && aliases.Any(alias => cleanHeading.Contains(alias, StringComparison.OrdinalIgnoreCase)))
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }
    }
}
