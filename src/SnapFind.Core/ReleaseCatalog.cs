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

        public static Task<GitHubRelease?> FetchAsync(bool isInstalled, CancellationToken token,
            string? endpoint = null, string? lastGoodSource = null)
            => FetchAsync(GitHubApiUrl, isInstalled, token, endpoint, lastGoodSource);

        public static async Task<GitHubRelease?> FetchAsync(string apiUrl, bool isInstalled, CancellationToken token,
            string? endpoint = null, string? lastGoodSource = null)
        {
            var stopwatch = Stopwatch.StartNew();
            var diagnostics = new List<string>();

            string? giteeUrl = ResolveGiteeApiUrl(apiUrl, out string giteePageUrl);
            IReadOnlyList<string> order = UpdateSourcePlanner.BuildOrder(endpoint, lastGoodSource, giteeUrl != null);

            foreach (string source in order)
            {
                foreach (var candidate in ExpandSourceCandidates(apiUrl, source, giteeUrl, giteePageUrl))
                {
                    var attempt = Stopwatch.StartNew();
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeoutCts.CancelAfter(CheckAttemptTimeout);
                    try
                    {
                        GitHubRelease? release = await FetchFromApiAsync(
                            candidate.Url, isInstalled, timeoutCts.Token, candidate.Source, candidate.FallbackHtmlUrl).ConfigureAwait(false);
                        if (release != null)
                        {
                            stopwatch.Stop();
                            release.DurationMs = stopwatch.ElapsedMilliseconds;
                            diagnostics.Add($"{candidate.Source} ok {attempt.ElapsedMilliseconds}ms");
                            LastFetchDiagnostics = string.Join(" | ", diagnostics) + $" | total {stopwatch.ElapsedMilliseconds}ms";
                            return release;
                        }
                        diagnostics.Add($"{candidate.Source} empty {attempt.ElapsedMilliseconds}ms");
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        diagnostics.Add($"{candidate.Source} timeout {attempt.ElapsedMilliseconds}ms");
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        diagnostics.Add($"{candidate.Source} fail {attempt.ElapsedMilliseconds}ms {ex.GetBaseException().Message}");
                    }
                }
            }

            stopwatch.Stop();
            LastFetchDiagnostics = string.Join(" | ", diagnostics) + $" | total {stopwatch.ElapsedMilliseconds}ms";
            return null;
        }

        private static IEnumerable<(string Url, string Source, string FallbackHtmlUrl)> ExpandSourceCandidates(
            string apiUrl, string source, string? giteeUrl, string giteePageUrl)
        {
            if (source == UpdateSourcePlanner.GitHub)
            {
                yield return (apiUrl, UpdateSourcePlanner.GitHub, "");
                yield break;
            }

            if (source == UpdateSourcePlanner.Gitee)
            {
                if (giteeUrl != null) yield return (giteeUrl, UpdateSourcePlanner.Gitee, giteePageUrl);
                yield break;
            }

            if (source == UpdateSourcePlanner.Mirror)
            {
                foreach (string mirrorUrl in UpdateHelper.ToMirrorUrls(apiUrl))
                {
                    yield return (mirrorUrl, UpdateSourcePlanner.Mirror, "");
                }
            }
        }

        /// <summary>上次检查更新的逐源耗时与失败原因（诊断日志用）。</summary>
        public static string LastFetchDiagnostics { get; private set; } = "";

        /// <summary>检查更新使用的单源超时：版本 JSON 很小，3 秒足够；超时即回退下一个源。</summary>
        public static TimeSpan CheckAttemptTimeout => TimeSpan.FromSeconds(3);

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
                    string digest = asset.TryGetProperty("digest", out JsonElement digestElement) ? digestElement.GetString() ?? "" : "";

                    if (name.Length == 0 || downloadUrl.Length == 0) continue;
                    assetNames.Add(name);
                    assets[name] = (downloadUrl, size);
                    assetList.Add(new GitHubReleaseAsset { Name = name, DownloadUrl = downloadUrl, Size = size, Digest = digest });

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
