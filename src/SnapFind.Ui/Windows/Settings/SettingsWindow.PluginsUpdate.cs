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

        /// <summary>「更新日志」：查看插件仓库最新版本的更新日志。</summary>
        internal async void BtnPluginReleaseNotes_Click(object sender, RoutedEventArgs e)
        {
            if (BtnPluginReleaseNotes != null) BtnPluginReleaseNotes.IsEnabled = false;
            try
            {
                GitHubRelease? release = _pluginReleaseInfo ?? await ReleaseCatalog.FetchAsync(
                    ReleaseCatalog.PluginGitHubApiUrl,
                    isInstalled: false,
                    CancellationToken.None);

                if (!IsLoaded) return;

                if (release == null)
                {
                    ModernDialog.Show(Localization.MsgNoReleaseFound, Localization.TitleError,
                        MessageBoxButton.OK, MessageBoxImage.Error, owner: this);
                    return;
                }

                _pluginReleaseInfo = release;
                ShowPluginReleaseNotesDialog(release, includeStatusHeader: false);
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgNoReleaseFound, Localization.TitleError,
                    MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
            }
            finally
            {
                if (BtnPluginReleaseNotes != null) BtnPluginReleaseNotes.IsEnabled = true;
            }
        }

        /// <summary>「检查更新」：比对插件仓库 GitHub 最新发布的插件列表与本地已安装插件（支持自动下载并更新/安装）。</summary>
        internal async void BtnCheckPluginUpdate_Click(object sender, RoutedEventArgs e)
        {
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
                    ModernDialog.Show(Localization.MsgNoReleaseFound, Localization.TitleError,
                        MessageBoxButton.OK, MessageBoxImage.Error, owner: this);
                    return;
                }

                _pluginReleaseInfo = release;

                var installed = PluginManager.GetInstalledPlugins()
                    .ToDictionary(p => p.Id, p => p, StringComparer.OrdinalIgnoreCase);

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
                if (release.Assets.Count == 0 || (updatedPlugins.Count == 0 && newPlugins.Count == 0 && installed.Count == 0))
                {
                    string cleanTag = release.TagName.TrimStart('v', 'V');
                    bool isAllLatest = Version.TryParse(cleanTag, out Version? latestVer)
                        && installed.Count > 0
                        && installed.Values.All(p =>
                            Version.TryParse(p.Version.TrimStart('v', 'V'), out Version? cur) && cur >= latestVer);
                    if (isAllLatest)
                    {
                        ModernDialog.Show(Localization.MsgAlreadyLatest(cleanTag), Localization.TitleInfo,
                            MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
                        return;
                    }
                    ShowPluginReleaseNotesDialog(release, includeStatusHeader: true);
                    return;
                }

                if (updatedPlugins.Count == 0 && newPlugins.Count == 0)
                {
                    string msg = Localization.IsEnglish
                        ? $"All installed extensions are up to date ({release.TagName})."
                        : $"当前已安装插件均为最新版本（{release.TagName}），暂无新增或更新。";
                    ModernDialog.Show(msg, Localization.TitleInfo,
                        MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
                    return;
                }

                string diffMarkdown = BuildPluginDiffMarkdown(release, updatedPlugins, newPlugins);
                string pageUrl = string.Equals(release.Source, "gitee", StringComparison.OrdinalIgnoreCase)
                    ? ReleaseCatalog.PluginGiteeReleasesPageUrl
                    : ReleaseCatalog.PluginReleasesPageUrl;
                var win = new ReleaseNotesWindow(
                    release.TagName,
                    pageUrl,
                    diffMarkdown,
                    Localization.IsEnglish)
                {
                    Owner = this
                };

                var actionButtons = new List<Button>();
                if (updatedPlugins.Count > 0 && newPlugins.Count > 0)
                {
                    var updateOnlyBtn = FluentDialogWindow.CreateFooterButton(
                        Localization.IsEnglish ? $"Update installed ({updatedPlugins.Count})" : $"仅更新已有 ({updatedPlugins.Count})",
                        primary: false);
                    var installAllBtn = FluentDialogWindow.CreateFooterButton(
                        Localization.IsEnglish ? $"Download & install all ({updatedPlugins.Count + newPlugins.Count})" : $"全部下载并安装 ({updatedPlugins.Count + newPlugins.Count})",
                        primary: true);

                    updateOnlyBtn.Click += async (_, _) =>
                    {
                        updateOnlyBtn.IsEnabled = false;
                        installAllBtn.IsEnabled = false;
                        await DownloadAndInstallPluginAssetsAsync(win, updateOnlyBtn, updatedPlugins.Select(x => (x.Id, x.Asset)).ToList());
                    };
                    installAllBtn.Click += async (_, _) =>
                    {
                        updateOnlyBtn.IsEnabled = false;
                        installAllBtn.IsEnabled = false;
                        var all = updatedPlugins.Select(x => (x.Id, x.Asset))
                            .Concat(newPlugins.Select(x => (x.Id, x.Asset)))
                            .ToList();
                        await DownloadAndInstallPluginAssetsAsync(win, installAllBtn, all);
                    };

                    actionButtons.Add(updateOnlyBtn);
                    actionButtons.Add(installAllBtn);
                }
                else
                {
                    var all = updatedPlugins.Select(x => (x.Id, x.Asset))
                        .Concat(newPlugins.Select(x => (x.Id, x.Asset)))
                        .ToList();
                    string label = updatedPlugins.Count > 0
                        ? (Localization.IsEnglish ? $"Download & update ({updatedPlugins.Count})" : $"自动下载并更新 ({updatedPlugins.Count})")
                        : (Localization.IsEnglish ? $"Download & install ({newPlugins.Count})" : $"自动下载并安装 ({newPlugins.Count})");
                    var installBtn = FluentDialogWindow.CreateFooterButton(label, primary: true);
                    installBtn.Click += async (_, _) =>
                    {
                        installBtn.IsEnabled = false;
                        await DownloadAndInstallPluginAssetsAsync(win, installBtn, all);
                    };
                    actionButtons.Add(installBtn);
                }

                win.SetPrimaryActions(actionButtons.ToArray());
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgNoReleaseFound, Localization.TitleError,
                    MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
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
                    progressButton.Content = Localization.IsEnglish
                        ? $"Downloading {i + 1}/{targets.Count}…"
                        : $"正在下载 {i + 1}/{targets.Count}…";

                    byte[]? data = null;
                    foreach (string url in UpdateHelper.BuildDownloadCandidates(asset.DownloadUrl, source))
                    {
                        if (cts.IsCancellationRequested) break;
                        byte[]? candidate = await UpdateHelper.TryGetBytesAsync(client, url, cts.Token);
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

                    if (TryInstallPluginZip(tempZip, id, out bool staged, out string folderName, out string targetDir))
                    {
                        if (staged)
                        {
                            stagedNames.Add(folderName);
                        }
                        else if (ActivateAndHotLoad(targetDir, folderName))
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
                        failed.Add(id);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 用户主动关闭弹窗取消下载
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

            if (cts.IsCancellationRequested || !IsLoaded) return;

            try { dialog.Close(); } catch { }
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

            string body = ExtractLocalizedChangelog(release.Body);
            if (!string.IsNullOrWhiteSpace(body))
            {
                sb.AppendLine();
                sb.AppendLine("---");
                sb.AppendLine();
                sb.AppendLine(body);
            }

            return sb.ToString().TrimEnd();
        }

        private void ShowPluginReleaseNotesDialog(GitHubRelease release, bool includeStatusHeader)
        {
            string cleanTag = release.TagName.TrimStart('v', 'V');
            string body = ExtractLocalizedChangelog(release.Body);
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
