using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Button = System.Windows.Controls.Button;

namespace SnapFind
{
    public partial class SettingsWindow
    {
        private GitHubRelease? _pluginReleaseInfo;

        /// <summary>「获取扩展插件」：在浏览器中打开插件仓库 Releases 页面（中国大陆 IP 优先跳转 Gitee）。</summary>
        internal void BtnGetPlugins_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string url = UpdateHelper.IsMainlandChinaCached == true
                    ? ReleaseCatalog.PluginGiteeReleasesPageUrl
                    : ReleaseCatalog.PluginReleasesPageUrl;
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }

        /// <summary>「检查更新」：比对插件仓库 GitHub 最新发布的插件列表与本地已安装插件（支持自动下载并更新/安装）。</summary>
        internal async void BtnCheckPluginUpdate_Click(object sender, RoutedEventArgs e)
        {
            var installed = PluginManager.GetInstalledPlugins()
                .ToDictionary(p => p.Id, p => p, StringComparer.OrdinalIgnoreCase);
            if (installed.Count == 0)
            {
                ShowNoExtensionsImportedDialog(sender, e);
                return;
            }

            if (BtnCheckPluginUpdate != null) BtnCheckPluginUpdate.IsEnabled = false;
            if (BtnCheckPluginUpdateText != null)
            {
                BtnCheckPluginUpdateText.Text = Localization.IsEnglish ? "Checking…" : "检查中…";
            }

            try
            {
                GitHubRelease? release = await ReleaseCatalog.FetchAsync(
                    ReleaseCatalog.PluginGitHubApiUrl,
                    isInstalled: false,
                    CancellationToken.None);

                if (!IsLoaded) return;

                if (release == null)
                {
                    ShowPluginUpdateCheckUnavailableDialog(sender, e);
                    return;
                }

                _pluginReleaseInfo = release;

                var updatedPlugins = new List<(string Name, string Id, string LocalVer, string RemoteVer, GitHubReleaseAsset Asset)>();
                var newPlugins = new List<(string Id, string RemoteVer, GitHubReleaseAsset Asset)>();

                foreach (GitHubReleaseAsset asset in release.Assets)
                {
                    if (!TryParsePluginAsset(asset.Name, out string pluginId, out string remoteVerStr)) continue;

                    if (installed.TryGetValue(pluginId, out PluginInfo? local))
                    {
                        string localVerStr = local.Version.TrimStart('v', 'V');
                        if (Version.TryParse(remoteVerStr, out Version? remoteVer)
                            && Version.TryParse(localVerStr, out Version? localVer))
                        {
                            if (remoteVer > localVer)
                            {
                                updatedPlugins.Add((local.Name, pluginId, localVerStr, remoteVerStr, asset));
                            }
                        }
                        else if (!string.Equals(remoteVerStr, localVerStr, StringComparison.OrdinalIgnoreCase))
                        {
                            updatedPlugins.Add((local.Name, pluginId, localVerStr, remoteVerStr, asset));
                        }
                    }
                    else
                    {
                        newPlugins.Add((pluginId, remoteVerStr, asset));
                    }
                }

                // 若没有任何插件资产可解析（异常情况），回退为整仓 tag 比对
                if (release.Assets.Count == 0 || (updatedPlugins.Count == 0 && newPlugins.Count == 0))
                {
                    string cleanTag = release.TagName.TrimStart('v', 'V');
                    bool isAllLatest = Version.TryParse(cleanTag, out Version? latestVer)
                        && installed.Values.All(p =>
                            Version.TryParse(p.Version.TrimStart('v', 'V'), out Version? cur) && cur >= latestVer);
                    if (isAllLatest)
                    {
                        ShowAllExtensionsLatestDialog(installed.Count);
                        return;
                    }
                    ShowPluginReleaseNotesDialog(release, includeStatusHeader: true);
                    return;
                }

                if (updatedPlugins.Count == 0)
                {
                    ShowAllExtensionsLatestDialog(installed.Count);
                    return;
                }

                string diffMarkdown = BuildPluginDiffMarkdown(release, updatedPlugins, new List<(string Id, string RemoteVer, GitHubReleaseAsset Asset)>());
                string pageUrl = string.Equals(release.Source, "gitee", StringComparison.OrdinalIgnoreCase)
                    ? ReleaseCatalog.PluginGiteeReleasesPageUrl
                    : ReleaseCatalog.PluginReleasesPageUrl;
                var win = new ReleaseNotesWindow(
                    release.TagName,
                    pageUrl,
                    diffMarkdown,
                    Localization.IsEnglish,
                    Localization.IsEnglish ? "Extension Updates" : "扩展插件更新")
                {
                    Owner = this
                };

                var all = updatedPlugins.Select(x => (x.Id, x.Asset)).ToList();
                string label = Localization.IsEnglish
                    ? $"Download & update ({updatedPlugins.Count})"
                    : $"自动下载并更新 ({updatedPlugins.Count})";
                var installBtn = FluentDialogWindow.CreateFooterButton(label, primary: true);
                installBtn.Click += async (_, _) =>
                {
                    installBtn.IsEnabled = false;
                    await DownloadAndInstallPluginAssetsAsync(win, installBtn, all);
                };

                win.SetPrimaryActions(installBtn);
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                ShowPluginUpdateCheckUnavailableDialog(sender, e, ex.Message);
            }
            finally
            {
                if (BtnCheckPluginUpdateText != null) BtnCheckPluginUpdateText.Text = Localization.BtnCheckPluginUpdate;
                if (BtnCheckPluginUpdate != null) BtnCheckPluginUpdate.IsEnabled = true;
            }
        }

        private async Task DownloadAndInstallPluginAssetsAsync(
            ReleaseNotesWindow dialog,
            Button progressButton,
            List<(string Id, GitHubReleaseAsset Asset)> targets)
        {
            var tempFiles = new List<string>();
            var failed = new List<string>();
            var stagedNames = new List<string>();
            int installedCount = 0;

            using var cts = new CancellationTokenSource();
            void OnDialogClosed(object? s, EventArgs e) { try { cts.Cancel(); } catch { } }
            dialog.Closed += OnDialogClosed;

            try
            {
                using var client = UpdateHelper.CreateClient(TimeSpan.FromSeconds(45));
                string source = ConfigManager.Current.UpdateDownloadSource ?? "auto";

                for (int i = 0; i < targets.Count; i++)
                {
                    if (cts.IsCancellationRequested || !IsLoaded) break;

                    (string id, GitHubReleaseAsset asset) = targets[i];
                    int index = i;
                    long lastReportTick = 0;
                    var progress = new Progress<(long BytesRead, long? TotalBytes)>(p =>
                    {
                        if (cts.IsCancellationRequested || !IsLoaded) return;
                        long now = Environment.TickCount64;
                        if (p.BytesRead > 0 && p.BytesRead != p.TotalBytes && now - lastReportTick < 100) return;
                        lastReportTick = now;

                        if (p.TotalBytes is > 0)
                        {
                            int pct = (int)Math.Clamp(p.BytesRead * 100 / p.TotalBytes.Value, 0, 100);
                            progressButton.Content = Localization.IsEnglish
                                ? $"Downloading {index + 1}/{targets.Count} ({pct}%)…"
                                : $"正在下载 {index + 1}/{targets.Count} ({pct}%)…";
                        }
                        else
                        {
                            progressButton.Content = Localization.IsEnglish
                                ? $"Downloading {index + 1}/{targets.Count}…"
                                : $"正在下载 {index + 1}/{targets.Count}…";
                        }
                    });

                    progressButton.Content = Localization.IsEnglish
                        ? $"Downloading {i + 1}/{targets.Count}…"
                        : $"正在下载 {i + 1}/{targets.Count}…";

                    byte[]? data = null;
                    foreach (string url in UpdateHelper.BuildDownloadCandidates(asset.DownloadUrl, source))
                    {
                        if (cts.IsCancellationRequested) break;
                        byte[]? candidate = await UpdateHelper.TryGetBytesWithProgressAsync(client, url, progress, cts.Token);
                        if (candidate != null && candidate.Length >= 4
                            && candidate[0] == (byte)'P' && candidate[1] == (byte)'K'
                            && (asset.Size <= 0 || candidate.Length == asset.Size))
                        {
                            data = candidate;
                            break;
                        }
                    }

                    if (cts.IsCancellationRequested) break;

                    if (data == null || data.Length == 0)
                    {
                        failed.Add(id);
                        continue;
                    }

                    string tempZip = Path.Combine(Path.GetTempPath(), $"SnapFind_Plugin_Dl_{Guid.NewGuid():N}_{asset.Name}");
                    await File.WriteAllBytesAsync(tempZip, data, cts.Token);
                    tempFiles.Add(tempZip);

                    progressButton.Content = Localization.IsEnglish
                        ? $"Installing {i + 1}/{targets.Count}…"
                        : $"正在安装 {i + 1}/{targets.Count}…";

                    var installResult = await Task.Run(() =>
                    {
                        bool ok = TryInstallPluginZip(tempZip, id, out bool stagedOut, out string folderOut, out string targetOut, out string? errOut);
                        return (ok, stagedOut, folderOut, targetOut, errOut);
                    });

                    if (installResult.ok)
                    {
                        if (installResult.stagedOut)
                        {
                            stagedNames.Add(installResult.folderOut);
                        }
                        else if (await ActivateAndHotLoadAsync(installResult.targetOut, installResult.folderOut))
                        {
                            installedCount++;
                        }
                        else
                        {
                            failed.Add(id);
                        }
                    }
                    else
                    {
                        failed.Add(string.IsNullOrWhiteSpace(installResult.errOut) ? id : $"{id}: {installResult.errOut}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 用户主动关闭弹窗取消剩余下载
            }
            catch (Exception ex)
            {
                failed.Add(ex.Message);
            }
            finally
            {
                dialog.Closed -= OnDialogClosed;
                foreach (string f in tempFiles)
                {
                    try { if (File.Exists(f)) File.Delete(f); } catch { }
                }
            }

            if (!IsLoaded) return;
            if (cts.IsCancellationRequested && stagedNames.Count == 0 && installedCount == 0) return;

            if (!cts.IsCancellationRequested)
            {
                try { dialog.Close(); } catch { }
            }
            RefreshPluginsList(force: true);
            RefreshPluginHotkeysInHotkeysTab();

            if (failed.Count > 0)
            {
                string detail = string.Join("\n", failed);
                ModernDialog.Show(
                    Localization.IsEnglish
                        ? $"Completed with {failed.Count} failure(s)."
                        : $"部分扩展插件下载或安装失败（{failed.Count} 个）。",
                    Localization.TitleWarning,
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning,
                    owner: this,
                    details: detail);
            }

            if (stagedNames.Count > 0)
            {
                PromptRestartForPluginUpdate(string.Join(", ", stagedNames));
            }
            else if (installedCount > 0)
            {
                string msg = Localization.IsEnglish
                    ? $"Installed/updated {installedCount} extension(s)."
                    : $"已自动下载并安装/更新 {installedCount} 个扩展插件。";
                ShowPluginsNotice(msg);
            }
        }

        private static readonly Regex PluginAssetRegex = new Regex(
            @"^(?<id>.+?)[_-]v?(?<ver>\d+(?:\.\d+){1,3})\.zip$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static bool TryParsePluginAsset(string assetName, out string pluginId, out string version)
        {
            pluginId = "";
            version = "";
            if (string.IsNullOrWhiteSpace(assetName)) return false;

            Match m = PluginAssetRegex.Match(assetName.Trim());
            if (!m.Success) return false;

            pluginId = m.Groups["id"].Value;
            version = m.Groups["ver"].Value;
            return !string.IsNullOrWhiteSpace(pluginId) && !string.IsNullOrWhiteSpace(version);
        }

        private static string BuildPluginDiffMarkdown(
            GitHubRelease release,
            List<(string Name, string Id, string LocalVer, string RemoteVer, GitHubReleaseAsset Asset)> updated,
            List<(string Id, string RemoteVer, GitHubReleaseAsset Asset)> added)
        {
            var sb = new StringBuilder();
            if (updated.Count > 0)
            {
                sb.AppendLine(Localization.IsEnglish
                    ? $"### Updated extensions ({updated.Count})"
                    : $"### 可更新插件 ({updated.Count})");
                foreach (var item in updated)
                {
                    string displayName = string.IsNullOrWhiteSpace(item.Name) || string.Equals(item.Name, item.Id, StringComparison.OrdinalIgnoreCase)
                        ? $"`{item.Id}`"
                        : $"**{item.Name}** (`{item.Id}`)";
                    sb.AppendLine($"- {displayName}：v{item.LocalVer} → **v{item.RemoteVer}**");
                }
            }

            if (added.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(Localization.IsEnglish
                    ? $"### New extensions ({added.Count})"
                    : $"### 新增插件 ({added.Count})");
                foreach (var item in added)
                {
                    sb.AppendLine($"- **{item.Id}** `v{item.RemoteVer}`");
                }
            }

            string rawBody = TrimPluginCatalogAndInstallSections(ExtractLocalizedChangelog(release.Body));
            string body = updated.Count > 0
                ? ReleaseCatalog.FilterPluginChangelogForUpdated(rawBody, updated.Select(x => (x.Name, x.Id)).ToList())
                : rawBody;
            if (!string.IsNullOrWhiteSpace(body))
            {
                sb.AppendLine();
                sb.AppendLine("---");
                sb.AppendLine();
                sb.AppendLine(body);
            }

            return sb.ToString().TrimEnd();
        }

        /// <summary>插件更新弹窗只展示“本次更新 / 更新内容”，裁掉后半段的静态“插件列表 / 安装方式”说明。</summary>
        private static string TrimPluginCatalogAndInstallSections(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";

            string[] lines = body.Replace("\r\n", "\n").Split('\n');
            var kept = new List<string>(lines.Length);
            foreach (string raw in lines)
            {
                string trimmed = raw.Trim();
                if (trimmed.StartsWith("## ", StringComparison.Ordinal) || trimmed.StartsWith("### ", StringComparison.Ordinal))
                {
                    string heading = trimmed.TrimStart('#', ' ');
                    if (heading.Contains("插件列表", StringComparison.Ordinal)
                        || heading.Contains("包含插件", StringComparison.Ordinal)
                        || heading.Contains("包含的插件", StringComparison.Ordinal)
                        || heading.Contains("安装方式", StringComparison.Ordinal)
                        || heading.Contains("如何安装", StringComparison.Ordinal)
                        || heading.Contains("Included Extension", StringComparison.OrdinalIgnoreCase)
                        || heading.Contains("Plugin List", StringComparison.OrdinalIgnoreCase)
                        || heading.Contains("Installation", StringComparison.OrdinalIgnoreCase)
                        || heading.Contains("How to Install", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                }
                kept.Add(raw);
            }

            return string.Join(Environment.NewLine, kept).Trim();
        }

        private void ShowPluginReleaseNotesDialog(GitHubRelease release, bool includeStatusHeader)
        {
            string cleanTag = release.TagName.TrimStart('v', 'V');
            string body = TrimPluginCatalogAndInstallSections(ExtractLocalizedChangelog(release.Body));
            string markdown;
            if (includeStatusHeader)
            {
                string statusHeader = BuildPluginUpdateStatusLine(cleanTag, release.TagName);
                markdown = string.IsNullOrWhiteSpace(body)
                    ? statusHeader
                    : $"{statusHeader}\n\n{body}";
            }
            else
            {
                markdown = string.IsNullOrWhiteSpace(body)
                    ? release.TagName
                    : body;
            }

            string pageUrl = string.Equals(release.Source, "gitee", StringComparison.OrdinalIgnoreCase)
                ? ReleaseCatalog.PluginGiteeReleasesPageUrl
                : ReleaseCatalog.PluginReleasesPageUrl;
            var win = new ReleaseNotesWindow(
                release.TagName,
                pageUrl,
                markdown,
                Localization.IsEnglish)
            {
                Owner = this
            };
            win.ShowDialog();
        }

        private void ShowNoExtensionsImportedDialog(object sender, RoutedEventArgs e)
        {
            string title = Localization.IsEnglish ? "Extension Updates" : "扩展插件更新";
            string lead = Localization.IsEnglish
                ? "No extensions imported yet."
                : "当前尚未导入任何扩展插件";
            string sub = Localization.IsEnglish
                ? "Download extension packages from the releases page and import them to use."
                : "可前往发布页下载插件包，再导入使用。";
            MessageBoxResult choice = ModernDialog.Show(
                lead,
                title,
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information,
                owner: this,
                confirmLabel: Localization.IsEnglish ? "Get Extensions" : "获取扩展插件",
                cancelLabel: Localization.IsEnglish ? "Close" : "关闭",
                customContent: CreateMutedSubText(sub),
                primaryLast: true);
            if (choice == MessageBoxResult.OK)
            {
                BtnGetPlugins_Click(sender, e);
            }
        }

        private void ShowAllExtensionsLatestDialog(int installedCount)
        {
            string title = Localization.IsEnglish ? "Extension Updates" : "扩展插件更新";
            string lead = Localization.IsEnglish
                ? $"All {installedCount} installed extension(s) are up to date."
                : $"当前已安装的 {installedCount} 个扩展插件均为最新版本";
            string sub = Localization.IsEnglish
                ? "Checked against the latest release; no updates are needed."
                : "已与云端最新发布核对完毕，暂无需要更新的内容。";
            ModernDialog.Show(
                lead,
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Information,
                owner: this,
                confirmLabel: Localization.IsEnglish ? "OK" : "知道了",
                customContent: CreateMutedSubText(sub));
        }

        private void ShowPluginUpdateCheckUnavailableDialog(object sender, RoutedEventArgs e, string? details = null)
        {
            string title = Localization.IsEnglish ? "Extension Updates" : "扩展插件更新";
            string lead = Localization.IsEnglish
                ? "Unable to fetch update information right now."
                : "暂时无法获取更新信息";
            string sub = Localization.IsEnglish
                ? "Please check your network connection and try again, or open the releases page."
                : "请检查网络连接后重试，也可前往发布页手动查看。";
            MessageBoxResult choice = ModernDialog.Show(
                lead,
                title,
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning,
                owner: this,
                details: details,
                confirmLabel: Localization.IsEnglish ? "Open Releases" : "打开发布页",
                cancelLabel: Localization.IsEnglish ? "Close" : "关闭",
                customContent: CreateMutedSubText(sub),
                primaryLast: true);
            if (choice == MessageBoxResult.OK)
            {
                BtnGetPlugins_Click(sender, e);
            }
        }

        private System.Windows.Controls.TextBlock CreateMutedSubText(string text)
        {
            return new System.Windows.Controls.TextBlock
            {
                Text = text,
                FontSize = 13,
                LineHeight = 20,
                Foreground = TryFindResource("TextMuted") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray,
                TextWrapping = TextWrapping.Wrap
            };
        }

        private static string BuildPluginUpdateStatusLine(string cleanTag, string rawTag)
        {
            var installed = PluginManager.GetInstalledPlugins();
            if (Version.TryParse(cleanTag, out Version? latestVer) && installed.Count > 0)
            {
                bool hasOlder = installed.Any(p =>
                    Version.TryParse(p.Version.TrimStart('v', 'V'), out Version? cur) && cur < latestVer);
                if (hasOlder)
                {
                    return Localization.IsEnglish
                        ? $"> New extension release available: **{rawTag}**"
                        : $"> 发现新版本发布：**{rawTag}**";
                }
                return Localization.IsEnglish
                    ? $"> Installed extensions are up to date (latest release: **{rawTag}**)"
                    : $"> 当前已安装插件均为最新版本（最新发布：**{rawTag}**）";
            }

            return Localization.IsEnglish
                ? $"> Latest extension release: **{rawTag}**"
                : $"> 插件仓库最新版本：**{rawTag}**";
        }
    }
}
