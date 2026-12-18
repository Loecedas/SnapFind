using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Microsoft.Win32;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;


namespace SnapFind
{
    public partial class SettingsWindow
    {
        // --- About & Notifications / Updater Page Code ---

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch { }
            e.Handled = true;
        }

        internal async void AboutCheckUpdateButton_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as System.Windows.Controls.Button;
            if (btn != null)
            {
                btn.IsEnabled = false;
            }

            try
            {
                var release = await GetLatestReleaseFromAllSourcesAsync();
                if (release != null)
                {
                    Version currentVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
                    string cleanTag = release.TagName.TrimStart('v', 'V');

                    if (Version.TryParse(cleanTag, out Version? latestVer) && latestVer > currentVer)
                    {
                        // 用户主动点击“检查更新”时，解除此前对版本的忽略屏蔽，允许随时反悔升级。
                        if (!string.IsNullOrEmpty(ConfigManager.Current.IgnoredVersion))
                        {
                            ConfigManager.Current.IgnoredVersion = "";
                            try { ConfigManager.Save(); } catch { }
                        }
                        SetReleaseInfo(release);
                        SelectTab("about");
                        return;
                    }
                    else
                    {
                        ModernDialog.Show(Localization.MsgAlreadyLatest($"{currentVer.Major}.{currentVer.Minor}.{currentVer.Build}"), Localization.TitleInfo, MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                }

                ModernDialog.Show(Localization.MsgNoReleaseFound, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgNoReleaseFound, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
            finally
            {
                if (btn != null)
                {
                    btn.IsEnabled = true;
                }
            }
        }

        private static string ExtractLocalizedChangelog(string rawBody)
        {
            if (string.IsNullOrEmpty(rawBody)) return "";

            bool isEn = Localization.IsEnglish;
            string content = rawBody;

            if (isEn)
            {
                int enIdx = rawBody.IndexOf("English", StringComparison.OrdinalIgnoreCase);
                if (enIdx != -1)
                {
                    int startDetails = rawBody.LastIndexOf("<details", enIdx, StringComparison.OrdinalIgnoreCase);
                    if (startDetails != -1)
                    {
                        int endDetails = rawBody.IndexOf("</details>", enIdx, StringComparison.OrdinalIgnoreCase);
                        if (endDetails != -1)
                        {
                            content = rawBody.Substring(startDetails, (endDetails + 10) - startDetails);
                        }
                    }
                }
            }
            else
            {
                int cnIdx = rawBody.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase);
                if (cnIdx == -1) cnIdx = rawBody.IndexOf("中文", StringComparison.OrdinalIgnoreCase);
                if (cnIdx != -1)
                {
                    int startDetails = rawBody.LastIndexOf("<details", cnIdx, StringComparison.OrdinalIgnoreCase);
                    if (startDetails != -1)
                    {
                        int endDetails = rawBody.IndexOf("</details>", cnIdx, StringComparison.OrdinalIgnoreCase);
                        if (endDetails != -1)
                        {
                            content = rawBody.Substring(startDetails, (endDetails + 10) - startDetails);
                        }
                    }
                }
            }

            int startSummary = content.IndexOf("<summary>", StringComparison.OrdinalIgnoreCase);
            if (startSummary != -1)
            {
                int endSummary = content.IndexOf("</summary>", startSummary, StringComparison.OrdinalIgnoreCase);
                if (endSummary != -1)
                {
                    content = content.Remove(startSummary, (endSummary + 10) - startSummary);
                }
            }

            // Remove HTML comments <!-- ... -->
            content = Regex.Replace(content, @"<!--[\s\S]*?-->", "");

            content = content.Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("<p>", "", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("</p>", "\n", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("<ul>", "", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("</ul>", "", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("<li>", "- ", StringComparison.OrdinalIgnoreCase);
            content = content.Replace("</li>", "\n", StringComparison.OrdinalIgnoreCase);

            // Strip any remaining html wrapper tags (like <details>, </details>, etc.)
            content = Regex.Replace(content, @"<[^>]+>", "");

            return content.Trim();
        }

        internal static void RenderChangelog(System.Windows.Controls.Panel target, string markdown)
        {
            target.Children.Clear();
            if (string.IsNullOrWhiteSpace(markdown)) return;

            bool isDark = ThemeService.IsWindowsDarkMode();
            var textColor = (System.Windows.Media.Brush)System.Windows.Application.Current.TryFindResource("ThemeText");
            var subTextColor = (System.Windows.Media.Brush)System.Windows.Application.Current.TryFindResource("ThemeSubText");
            var borderColor = (System.Windows.Media.Brush)System.Windows.Application.Current.TryFindResource("ThemeInputBorder");
            var codeBgColor = new System.Windows.Media.SolidColorBrush(isDark ? System.Windows.Media.Color.FromRgb(45, 45, 52) : System.Windows.Media.Color.FromRgb(235, 235, 238));
            var codeFgColor = new System.Windows.Media.SolidColorBrush(isDark ? System.Windows.Media.Color.FromRgb(255, 179, 102) : System.Windows.Media.Color.FromRgb(199, 37, 78));

            string[] lines = markdown.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            bool inList = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string rawLine = lines[i];
                string trimmed = rawLine.Trim();

                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    inList = false;
                    continue;
                }

                // 0. Filter redundant top-level release title headings (e.g. "### 🚀 SnapFind v2.5.2 更新说明" or "SnapFind v...")
                // whether they start with markdown hashtags (#) or plain text
                string cleanCheck = trimmed.TrimStart('#', ' ', '\t');
                if ((trimmed.StartsWith('#') || i <= 2) && (cleanCheck.Contains("更新说明") || cleanCheck.Contains("Changelog") || cleanCheck.Contains("Release Notes") || cleanCheck.StartsWith("SnapFind v", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                // 1. Horizontal Rule (---, ***, ___)
                if (trimmed == "---" || trimmed == "***" || trimmed == "___")
                {
                    inList = false;
                    var divider = new Border
                    {
                        Height = 1,
                        Background = borderColor,
                        Margin = new Thickness(0, 14, 0, 14),
                        Opacity = 0.7
                    };
                    target.Children.Add(divider);
                    continue;
                }

                // 2. Headings (#, ##, ###, ####)
                if (trimmed.StartsWith('#'))
                {
                    inList = false;
                    int level = 0;
                    while (level < trimmed.Length && trimmed[level] == '#') level++;
                    string titleText = trimmed.Substring(level).Trim();

                    // Skip redundant top-level release title headings if they duplicate card header ("版本发布说明")
                    if (level <= 3 && (titleText.Contains("更新说明") || titleText.Contains("Changelog") || titleText.Contains("SnapFind v") || titleText.Contains("Release Notes")))
                    {
                        continue;
                    }

                    double fontSize = level switch
                    {
                        1 => 15.0,
                        2 => 14.0,
                        3 => 13.0,
                        _ => 12.5
                    };
                    Thickness margin = level switch
                    {
                        1 => new Thickness(0, 16, 0, 6),
                        2 => new Thickness(0, 16, 0, 6),
                        3 => new Thickness(0, 12, 0, 4),
                        _ => new Thickness(0, 8, 0, 3)
                    };

                    var tb = new TextBlock
                    {
                        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Emoji, Segoe UI Variable Text, Microsoft YaHei UI, sans-serif"),
                        FontSize = fontSize,
                        FontWeight = FontWeights.Bold,
                        Foreground = textColor,
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    AppendInlineMarkdown(tb.Inlines, titleText, codeBgColor, codeFgColor, isDark);

                    // 分组标题带 3px 竖线：只靠字号差，滚动时难以区分标题与正文
                    if (level <= 3)
                    {
                        var accent = (System.Windows.Media.Brush?)System.Windows.Application.Current.TryFindResource("BrandBlue")
                                     ?? subTextColor;
                        var bar = new Border
                        {
                            Width = 3,
                            CornerRadius = new CornerRadius(1.5),
                            Background = accent,
                            Margin = new Thickness(0, 1, 9, 1),
                            VerticalAlignment = VerticalAlignment.Stretch
                        };

                        var head = new System.Windows.Controls.Grid { Margin = margin };
                        head.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
                        head.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        System.Windows.Controls.Grid.SetColumn(bar, 0);
                        head.Children.Add(bar);
                        System.Windows.Controls.Grid.SetColumn(tb, 1);
                        head.Children.Add(tb);
                        target.Children.Add(head);
                    }
                    else
                    {
                        tb.Margin = margin;
                        target.Children.Add(tb);
                    }
                    continue;
                }

                // 3. Bullet List Items (- , * , • )
                bool isBullet = trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• ");
                if (isBullet)
                {
                    inList = true;
                    string itemText = trimmed.Substring(2).Trim();

                    var dock = new DockPanel
                    {
                        Margin = new Thickness(6, 2, 0, 2)
                    };

                    var bullet = new TextBlock
                    {
                        Text = "•",
                        FontSize = 13,
                        FontWeight = FontWeights.Bold,
                        Foreground = subTextColor,
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Top
                    };
                    DockPanel.SetDock(bullet, Dock.Left);
                    dock.Children.Add(bullet);

                    var contentTb = new TextBlock
                    {
                        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Emoji, Segoe UI Variable Text, Microsoft YaHei UI, sans-serif"),
                        FontSize = 12.5,
                        Foreground = textColor,
                        LineHeight = 20,
                        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                        TextWrapping = TextWrapping.Wrap
                    };
                    AppendInlineMarkdown(contentTb.Inlines, itemText, codeBgColor, codeFgColor, isDark);
                    dock.Children.Add(contentTb);

                    target.Children.Add(dock);
                    continue;
                }

                // 3.5 Blockquote (> ...)
                if (trimmed.StartsWith("> "))
                {
                    inList = false;
                    string quoteText = trimmed.Substring(2).Trim();
                    var quoteBorder = new Border
                    {
                        BorderBrush = (System.Windows.Media.Brush?)System.Windows.Application.Current.TryFindResource("BrandBlueBorder") ?? borderColor,
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Background = System.Windows.Media.Brushes.Transparent,
                        Padding = new Thickness(10, 2, 0, 2),
                        Margin = new Thickness(0, 4, 0, 6)
                    };
                    var quoteTb = new TextBlock
                    {
                        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Emoji, Segoe UI Variable Text, Microsoft YaHei UI, sans-serif"),
                        FontSize = 12.5,
                        Foreground = textColor,
                        LineHeight = 20,
                        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                        TextWrapping = TextWrapping.Wrap
                    };
                    AppendInlineMarkdown(quoteTb.Inlines, quoteText, codeBgColor, codeFgColor, isDark);
                    quoteBorder.Child = quoteTb;
                    target.Children.Add(quoteBorder);
                    continue;
                }

                // 4. Regular Paragraph / Text
                var paraTb = new TextBlock
                {
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI Emoji, Segoe UI Variable Text, Microsoft YaHei UI, sans-serif"),
                    FontSize = 12.5,
                    Foreground = textColor,
                    LineHeight = 20,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                    Margin = new Thickness(0, inList ? 3 : 4, 0, 4),
                    TextWrapping = TextWrapping.Wrap
                };
                AppendInlineMarkdown(paraTb.Inlines, trimmed, codeBgColor, codeFgColor, isDark);
                target.Children.Add(paraTb);
            }
        }

        private const string RepoIssuesUrl = "https://github.com/Loecedas/SnapFind/issues/";

        // 行内语法：**粗体**、`代码`、[文字](链接)、#123（GitHub issue 引用）
        private static readonly Regex InlineTokenRegex = new Regex(
            @"(?<bold>\*\*(?<boldText>.+?)\*\*)"
            + @"|(?<code>`(?<codeText>[^`]+)`)"
            + @"|(?<link>\[(?<linkText>[^\]]+)\]\((?<linkUrl>[^)\s]+)\))"
            + @"|(?<issue>(?<![\w/#])#(?<issueNum>\d+))",
            RegexOptions.Compiled);

        private static void AppendInlineMarkdown(InlineCollection inlines, string text, System.Windows.Media.Brush codeBg, System.Windows.Media.Brush codeFg, bool isDark)
        {
            if (string.IsNullOrEmpty(text)) return;

            int lastIndex = 0;
            foreach (Match match in InlineTokenRegex.Matches(text))
            {
                if (match.Index > lastIndex)
                {
                    inlines.Add(new Run(text.Substring(lastIndex, match.Index - lastIndex)));
                }

                if (match.Groups["bold"].Success)
                {
                    var boldRun = new Bold();
                    AppendInlineMarkdown(boldRun.Inlines, match.Groups["boldText"].Value, codeBg, codeFg, isDark);
                    inlines.Add(boldRun);
                }
                else if (match.Groups["code"].Success)
                {
                    inlines.Add(BuildInlineCode(match.Groups["codeText"].Value, codeBg, codeFg));
                }
                else if (match.Groups["link"].Success)
                {
                    var link = BuildHyperlink("", match.Groups["linkUrl"].Value);
                    link.Inlines.Clear();
                    AppendInlineMarkdown(link.Inlines, match.Groups["linkText"].Value, codeBg, codeFg, isDark);
                    inlines.Add(link);
                }
                else if (match.Groups["issue"].Success)
                {
                    string issueNumber = match.Groups["issueNum"].Value;
                    inlines.Add(BuildHyperlink("#" + issueNumber, RepoIssuesUrl + issueNumber));
                }

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < text.Length)
            {
                inlines.Add(new Run(text.Substring(lastIndex)));
            }
        }

        private static InlineUIContainer BuildInlineCode(string code, System.Windows.Media.Brush codeBg, System.Windows.Media.Brush codeFg)
        {
            var border = new Border
            {
                Background = codeBg,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 2),
                Margin = new Thickness(2, 0, 2, 0),
                // InlineUIContainer 按基线对齐，整体下移 2px 才和正文视觉居中。
                RenderTransform = new System.Windows.Media.TranslateTransform(0, 2),
                Child = new TextBlock
                {
                    Text = code,
                    FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                    FontSize = 11,
                    Foreground = codeFg,
                    LineHeight = double.NaN
                }
            };

            return new InlineUIContainer(border)
            {
                BaselineAlignment = BaselineAlignment.Center
            };
        }

        private static Hyperlink BuildHyperlink(string text, string url)
        {
            Uri? uri = Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed) ? parsed : null;
            var link = new Hyperlink(new Run(text))
            {
                NavigateUri = uri,
                ToolTip = url,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            link.RequestNavigate += (_, e) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                }
                catch { }
                e.Handled = true;
            };
            return link;
        }

        private async Task<GitHubRelease?> FetchReleaseFromGitHubAsync()
        {
            try
            {
                GitHubRelease? release = await ReleaseCatalog.FetchAsync(
                    ReleaseCatalog.IsInstalledEdition(),
                    CancellationToken.None,
                    ConfigManager.Current.UpdateDownloadSource,
                    ConfigManager.Current.LastGoodUpdateSource);

                if (release == null)
                {
                    try { DiagLog.Warn("Update", $"all release sources failed: {ReleaseCatalog.LastFetchDiagnostics}"); } catch { }
                    return null;
                }

                ConfigManager.RememberUpdateSource(release.Source);

                try
                {
                    DiagLog.Info("Update", $"release {release.TagName} via {release.Source} in {release.DurationMs} ms | {ReleaseCatalog.LastFetchDiagnostics}");
                }
                catch { }

                return release;
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Update", "GitHub release fetch failed", ex); } catch { }
                return null;
            }
        }

        private Task<GitHubRelease?>? _ensureReleaseTask;

        /// <summary>
        /// 保证内存里有可用的发布信息：先用本地缓存秒回，超过 24 小时或强制时才联网。
        /// 关于页展示与「更新日志」都走这里，避免必须先手动点一次“检查更新”。
        /// </summary>
        private async Task<GitHubRelease?> EnsureReleaseInfoAsync(bool force)
        {
            if (!force && _releaseInfo != null && !string.IsNullOrWhiteSpace(_releaseInfo.Body)) return _releaseInfo;

            var cached = LastReleaseCache.Load();
            if (cached != null && !string.IsNullOrWhiteSpace(cached.Body))
            {
                if (_releaseInfo == null)
                {
                    _releaseInfo = cached.ToRelease();
                    try { DisplayReleaseInfo(_releaseInfo); } catch { }
                }
                if (!force && cached.CachedAtUtc > DateTime.UtcNow.AddHours(-24)) return _releaseInfo;
            }

            if (_ensureReleaseTask != null) return await _ensureReleaseTask;

            _ensureReleaseTask = FetchAndCacheReleaseAsync();
            try { return await _ensureReleaseTask; }
            finally { _ensureReleaseTask = null; }
        }

        private async Task<GitHubRelease?> FetchAndCacheReleaseAsync()
        {
            GitHubRelease? release = await GetLatestReleaseFromAllSourcesAsync();
            if (release == null || string.IsNullOrWhiteSpace(release.Body)) return _releaseInfo;

            _releaseInfo = release;
            _ = LastReleaseCache.SaveAsync(release);
            try { DisplayReleaseInfo(release); } catch { }
            return release;
        }

        private async Task<GitHubRelease?> GetLatestReleaseFromAllSourcesAsync()
        {
            return await FetchReleaseFromGitHubAsync();
        }

        private void DisplayReleaseInfo(GitHubRelease release)
        {
            Version currentVer = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            string cleanTag = release.TagName.TrimStart('v', 'V');

            RenderChangelog(ChangelogPanel, ExtractLocalizedChangelog(release.Body));

            bool isIgnored = !string.IsNullOrEmpty(ConfigManager.Current.IgnoredVersion) &&
                             string.Equals(ConfigManager.Current.IgnoredVersion.TrimStart('v', 'V'), cleanTag, StringComparison.OrdinalIgnoreCase);

            if (Version.TryParse(cleanTag, out Version? latestVer) && latestVer > currentVer && !isIgnored)
            {
                if (string.IsNullOrWhiteSpace(release.Sha256SumsUrl))
                {
                    NotificationTitleText.Text = Localization.IsEnglish
                        ? $"New version {release.TagName} is still syncing checksums, please check again shortly"
                        : $"发现新版本 {release.TagName}（校验文件同步中，请稍后再试）";
                    DownloadButton.Visibility = Visibility.Collapsed;
                    IgnoreButton.Visibility = Visibility.Collapsed;
                    if (BtnCheckUpdateNow != null) BtnCheckUpdateNow.Visibility = Visibility.Visible;
                    return;
                }

                NotificationTitleText.Text = Localization.UpdateTitleNew(release.TagName);
                DownloadButton.Visibility = Visibility.Visible;
                DownloadButton.Content = Localization.BtnDownloadNow;
                IgnoreButton.Visibility = Visibility.Visible;
                IgnoreButton.Content = Localization.BtnIgnoreVersion;
                // 有新版本时把「检查更新」收起，避免右侧同时出现三个按钮
                if (BtnCheckUpdateNow != null) BtnCheckUpdateNow.Visibility = Visibility.Collapsed;
            }
            else
            {
                NotificationTitleText.Text = Localization.UpdateTitleUpToDate;
                DownloadButton.Visibility = Visibility.Collapsed;
                IgnoreButton.Visibility = Visibility.Collapsed;
                if (BtnCheckUpdateNow != null) BtnCheckUpdateNow.Visibility = Visibility.Visible;
            }
        }

        private void DisplayOfflineLog()
        {
            var cached = LastReleaseCache.Load();
            if (cached != null && !string.IsNullOrWhiteSpace(cached.DownloadUrl))
            {
                _releaseInfo = cached.ToRelease();
                DisplayReleaseInfo(_releaseInfo);
                NotificationTitleText.Text = Localization.IsEnglish
                    ? $"Offline · cached version {cached.TagName} (checked {cached.CachedAtUtc.ToLocalTime():g})"
                    : $"离线 · 缓存版本 {cached.TagName}（{cached.CachedAtUtc.ToLocalTime():g} 检查）";
                return;
            }

            if (cached != null && !string.IsNullOrWhiteSpace(cached.Body))
            {
                NotificationTitleText.Text = Localization.IsEnglish
                    ? $"Latest release notes ({cached.TagName})"
                    : $"最新更新日志（{cached.TagName}）";
                RenderChangelog(ChangelogPanel, ExtractLocalizedChangelog(cached.Body));
                return;
            }

            NotificationTitleText.Text = Localization.IsEnglish ? "Latest release notes" : "最新更新日志";
            RenderChangelog(ChangelogPanel, Localization.IsEnglish
                ? "No cached release notes yet. Check for updates to load the latest notes."
                : "暂无缓存的更新日志。检查更新后可获取最新版本说明。");
        }

        internal async void DownloadButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading)
            {
                CancelDownload();
                return;
            }

            if (_releaseInfo == null || string.IsNullOrEmpty(_releaseInfo.DownloadUrl))
            {
                string fallbackUrl = _releaseInfo?.HtmlUrl ?? "https://github.com/Loecedas/SnapFind/releases/latest";
                ModernDialog.Show(Localization.MsgNoDownloadLink, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error);
                try { Process.Start(new ProcessStartInfo(fallbackUrl) { UseShellExecute = true }); } catch { }
                return;
            }

            string fileName = Path.GetFileName(_releaseInfo.DownloadUrl);
            if (string.IsNullOrEmpty(fileName))
            {
                fileName = $"SnapFindUpdate_{_releaseInfo.TagName}.exe";
            }
            string cacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache");
            string filePath = Path.Combine(cacheDir, fileName);

            _isDownloading = true;
            DownloadButton.Content = Localization.BtnCancel;
            IgnoreButton.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            DownloadProgressBar.Value = 0;
            ProgressPercentText.Text = Localization.UpdateProgressPercent(0);
            ProgressBytesText.Text = Localization.UpdateConnecting;

            // Disable sidebar radio buttons to prevent switching tabs mid-download
            RadioGeneral.IsEnabled = false;
            RadioHotkeys.IsEnabled = false;
            RadioCapture.IsEnabled = false;
            RadioOcr.IsEnabled = false;
            RadioPlugins.IsEnabled = false;
            RadioAbout.IsEnabled = false;

            await StartDownloadAsync(_releaseInfo.DownloadUrl, filePath);
        }

        private async Task StartDownloadAsync(string url, string filePath)
        {
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            var candidates = new List<string>();
            candidates.AddRange(UpdateHelper.BuildDownloadCandidates(
                url, ConfigManager.Current.UpdateDownloadSource, ConfigManager.Current.LastGoodUpdateSource));
            candidates = candidates.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (candidates.Count == 0) candidates = new List<string> { url };

            try
            {
                using var client = UpdateHelper.CreateClient(Timeout.InfiniteTimeSpan);
                client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

                HttpResponseMessage? response = null;
                string? lastError = null;
                string? selectedCandidate = null;
                foreach (string candidate in candidates)
                {
                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    attemptCts.CancelAfter(UpdateHelper.AttemptTimeout);
                    try
                    {
                        var attempt = await client.GetAsync(candidate, HttpCompletionOption.ResponseHeadersRead, attemptCts.Token);
                        if (attempt.IsSuccessStatusCode)
                        {
                            response = attempt;
                            selectedCandidate = candidate;
                            break;
                        }
                        lastError = $"HTTP {(int)attempt.StatusCode}";
                        attempt.Dispose();
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        lastError = "timeout";
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { lastError = ex.Message; }
                }

                if (response == null)
                {
                    throw new HttpRequestException(lastError ?? "download failed");
                }

                using var _response = response;
                if (!response.IsSuccessStatusCode) response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength;
                using var contentStream = await response.Content.ReadAsStreamAsync(token);

                string dir = Path.GetDirectoryName(filePath)!;
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                byte[] buffer = new byte[8192];
                long totalReadBytes = 0;
                int readBytes;

                while ((readBytes = await contentStream.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                {
                    await fileStream.WriteAsync(buffer, 0, readBytes, token);
                    totalReadBytes += readBytes;

                    if (totalBytes.HasValue)
                    {
                        double progress = (double)totalReadBytes / totalBytes.Value * 100;

                        Dispatcher.Invoke(() =>
                        {
                            DownloadProgressBar.Value = progress;
                            ProgressPercentText.Text = Localization.UpdateProgressPercent((int)progress);

                            double readMb = (double)totalReadBytes / (1024 * 1024);
                            double totalMb = (double)totalBytes.Value / (1024 * 1024);
                            ProgressBytesText.Text = $"{readMb:F2} MB / {totalMb:F2} MB";
                        });
                    }
                }

                await fileStream.FlushAsync(token);
                fileStream.Close();

                if (UpdateHelper.IsMirrorUrl(selectedCandidate))
                {
                    ConfigManager.RememberUpdateSource(UpdateSourcePlanner.Mirror);
                }

                // Run installer or deploy portable zip, then exit
                _ = Dispatcher.InvokeAsync(async () =>
                {
                    try
                    {
                        bool isPortable = filePath.EndsWith(".7z.exe", StringComparison.OrdinalIgnoreCase) ||
                                          filePath.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) ||
                                          filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

                        if (isPortable)
                        {
                            string currentDir = AppDomain.CurrentDomain.BaseDirectory;
                            string cacheDir = Path.Combine(currentDir, "cache");
                            string currentExe = Process.GetCurrentProcess().MainModule?.FileName
                                ?? Path.Combine(currentDir, "SnapFind.exe");
                            string tempUpdater = Path.Combine(cacheDir, "temp_updater.exe");

                            if (!await VerifyDownloadedPackageAsync(filePath))
                            {
                                throw new InvalidDataException(Localization.IsEnglish
                                    ? "The downloaded package does not match the release checksum and was discarded."
                                    : "下载内容与 Release 的 SHA256SUMS.txt 不一致，已删除该文件、未执行。");
                            }

                            if (!Directory.Exists(cacheDir))
                            {
                                Directory.CreateDirectory(cacheDir);
                            }

                            File.Copy(currentExe, tempUpdater, true);

                            int currentPid = Process.GetCurrentProcess().Id;
                            string safeDest = currentDir.TrimEnd('\\');
                            string safePackage = filePath.TrimEnd('\\');

                            Process.Start(new ProcessStartInfo(tempUpdater)
                            {
                                Arguments = $"--update-mode --pid {currentPid} --package \"{safePackage}\" --zip \"{safePackage}\" --dest \"{safeDest}\"",
                                UseShellExecute = true
                            });
                        }
                        else
                        {
                            // 安装版同样先校验，不匹配则直接抛错、不启动安装程序
                            if (!await VerifyDownloadedPackageAsync(filePath))
                            {
                                throw new InvalidDataException(Localization.IsEnglish
                                    ? "The downloaded package does not match the release checksum and was discarded."
                                    : "下载内容与 Release 的 SHA256SUMS.txt 不一致，已删除该文件、未执行。");
                            }

                            Process.Start(new ProcessStartInfo(filePath)
                            {
                                Arguments = UpdateHelper.InstallerSilentArgs,
                                UseShellExecute = true
                            });
                        }
                        Application.Current.Shutdown();
                    }
                    catch (Exception ex)
                    {
                        bool isPortable = filePath.EndsWith(".7z.exe", StringComparison.OrdinalIgnoreCase) ||
                                          filePath.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) ||
                                          filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                        string mode = isPortable
                            ? (Localization.IsEnglish ? "Auto deploy portable package" : "自动部署便携包")
                            : (Localization.IsEnglish ? "Launch installer" : "启动安装程序");
                        ModernDialog.Show(Localization.MsgUpdateApplyFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: $"{ex.Message}\n{filePath}");
                    }
                });
            }
            catch (OperationCanceledException)
            {
                if (File.Exists(filePath))
                {
                    try { File.Delete(filePath); } catch { }
                }
            }
            catch (Exception ex)
            {
                if (File.Exists(filePath))
                {
                    try { File.Delete(filePath); } catch { }
                }
                ModernDialog.Show(Localization.UpdateDownloadFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                _isDownloading = false;

                Dispatcher.Invoke(() =>
                {
                    ResetUiAfterDownload();
                });
            }
        }

        private void CancelDownload()
        {
            if (_cts != null)
            {
                _cts.Cancel();
            }
        }

        private void ResetUiAfterDownload()
        {
            DownloadButton.Content = Localization.BtnDownloadNow;
            IgnoreButton.IsEnabled = true;
            ProgressPanel.Visibility = Visibility.Collapsed;

            // Re-enable sidebar
            RadioGeneral.IsEnabled = true;
            RadioHotkeys.IsEnabled = true;
            RadioCapture.IsEnabled = true;
            RadioOcr.IsEnabled = true;
            RadioPlugins.IsEnabled = true;
            RadioAbout.IsEnabled = true;
        }

        internal void IgnoreButton_Click(object sender, RoutedEventArgs e)
        {
            if (_releaseInfo != null)
            {
                ConfigManager.Current.IgnoredVersion = _releaseInfo.TagName;
                ConfigManager.Save();
            }
            Close();
        }


        internal async void BtnOpenReleaseNotes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                GitHubRelease? release = await EnsureReleaseInfoAsync(force: false);

                string markdown = "";
                string tagName = "SnapFind";
                string? url = null;
                if (release != null && !string.IsNullOrWhiteSpace(release.Body))
                {
                    markdown = ExtractLocalizedChangelog(release.Body);
                    tagName = release.TagName;
                    url = release.HtmlUrl;
                }

                bool needFetch = string.IsNullOrWhiteSpace(markdown);
                if (needFetch)
                {
                    markdown = Localization.IsEnglish ? "Loading release notes…" : "正在获取更新日志…";
                }

                var win = new ReleaseNotesWindow(tagName, url, markdown, Localization.IsEnglish) { Owner = this };
                if (!needFetch)
                {
                    win.ShowDialog();
                    return;
                }

                // 没有缓存时：先开窗显示“正在获取”，后台拉取后再填充
                win.Show();
                try
                {
                    GitHubRelease? fetched = await GetLatestReleaseFromAllSourcesAsync();
                    if (fetched != null && !string.IsNullOrWhiteSpace(fetched.Body))
                    {
                        _releaseInfo = fetched;
                        _ = LastReleaseCache.SaveAsync(fetched);
                        win.UpdateBody(ExtractLocalizedChangelog(fetched.Body));
                    }
                    else
                    {
                        win.UpdateBody(Localization.IsEnglish
                            ? "Couldn't load the release notes.\n\n" +
                              "The GitHub request may have timed out. You can:\n" +
                              "- Click \"Open release page\" below to read them in the browser\n" +
                              "- Close this window and try again later"
                            : "暂时没能获取更新日志。\n\n" +
                              "可能是 GitHub 连接超时。你可以：\n" +
                              "- 点击下方「打开发布页」在浏览器查看\n" +
                              "- 关闭本窗口，稍后重试");
                    }
                }
                catch
                {
                    win.UpdateBody(Localization.IsEnglish
                        ? "Couldn't load the release notes. Use \"Open release page\" below instead."
                        : "暂时没能获取更新日志，可点击下方「打开发布页」查看。");
                }
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.IsEnglish ? "Could not open release notes." : "无法打开更新日志。",
                    Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
            }
        }
    }
}

