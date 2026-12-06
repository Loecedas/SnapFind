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
        // --- Plugins Page Code ---

        private string GetPluginsDirectory()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "plugins");
        }

        /// <summary>「获取扩展插件」：在浏览器中打开插件仓库 Releases 页面。</summary>
        internal void BtnGetPlugins_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(ReleaseCatalog.PluginReleasesPageUrl) { UseShellExecute = true });
            }
            catch { }
        }

        private GitHubRelease? _pluginReleaseInfo;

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

        /// <summary>「检查更新」：比对插件仓库 GitHub 最新发布的插件列表与本地已安装插件（检查新增插件与版本号更新）。</summary>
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

                var updatedPlugins = new List<(string Name, string Id, string LocalVer, string RemoteVer)>();
                var newPlugins = new List<(string Id, string RemoteVer)>();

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
                                updatedPlugins.Add((local.Name, pluginId, localVerStr, remoteVerStr));
                            }
                        }
                        else if (!string.Equals(remoteVerStr, localVerStr, StringComparison.OrdinalIgnoreCase))
                        {
                            updatedPlugins.Add((local.Name, pluginId, localVerStr, remoteVerStr));
                        }
                    }
                    else
                    {
                        newPlugins.Add((pluginId, remoteVerStr));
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
                var win = new ReleaseNotesWindow(
                    release.TagName,
                    ReleaseCatalog.PluginReleasesPageUrl,
                    diffMarkdown,
                    Localization.IsEnglish)
                {
                    Owner = this
                };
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
            List<(string Name, string Id, string LocalVer, string RemoteVer)> updated,
            List<(string Id, string RemoteVer)> added)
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

            var win = new ReleaseNotesWindow(
                release.TagName,
                ReleaseCatalog.PluginReleasesPageUrl,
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

        /// <summary>「导入扩展插件」：先选导入方式（.zip 插件包 / 插件文件夹），再打开对应的选择器。</summary>
        internal void BtnImportPlugin_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 只暴露「导入 .zip」这一个入口。
                // 之前弹二选一对话框会让普通用户去选"插件文件夹"，
                // 很容易选中插件源码目录（没有编译好的 dll），
                // 既导入失败又往 plugins/ 里留下垃圾。
                // 文件夹导入仍然可用：直接把文件夹拖到插件列表即可（开发者场景）。
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = Localization.IsEnglish ? "Select Plugin Package" : "选择插件安装包",
                    Filter = Localization.PluginsFilterText
                };

                if (dlg.ShowDialog() == true)
                {
                    ImportPluginPackage(dlg.FileName);
                }
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.PluginsImportFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
        }

        /// <summary>导入单个插件包（.zip）。</summary>
        private void ImportPluginPackage(string fileName)
        {
            string pluginsDir = GetPluginsDirectory();
            if (!Directory.Exists(pluginsDir))
            {
                Directory.CreateDirectory(pluginsDir);
            }

            string ext = Path.GetExtension(fileName).ToLowerInvariant();
            string detectedPluginName = Path.GetFileNameWithoutExtension(fileName);
            string targetPluginDir = "";

            if (ext == ".zip")
            {
                string tempExtract = Path.Combine(Path.GetTempPath(), "SnapFind_Plugin_Ext_" + Guid.NewGuid().ToString("N"));
                bool stagedUpdate = false;
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(fileName, tempExtract);

                    var topDirs = Directory.GetDirectories(tempExtract);
                    var topFiles = Directory.GetFiles(tempExtract);

                    string sourceRoot;
                    string folderName;
                    if (topDirs.Length == 1 && topFiles.Length == 0)
                    {
                        sourceRoot = topDirs[0];
                        folderName = Path.GetFileName(topDirs[0]);
                    }
                    else
                    {
                        sourceRoot = tempExtract;
                        folderName = detectedPluginName.Split(new[] { '_' })[0];
                    }

                    targetPluginDir = Path.Combine(pluginsDir, folderName);
                    detectedPluginName = folderName;

                    if (PluginManager.IsPluginDirectoryLoaded(targetPluginDir))
                    {
                        // 已加载的插件覆盖更新：暂存到 .pending，重启时在加载 DLL 前原子替换，避开文件锁与 WPF BAML 缓存。
                        PluginManager.StagePendingPluginUpdate(sourceRoot, pluginsDir, folderName);
                        stagedUpdate = true;
                    }
                    else
                    {
                        if (Directory.Exists(targetPluginDir))
                        {
                            try { Directory.Delete(targetPluginDir, true); } catch { }
                        }
                        Directory.CreateDirectory(targetPluginDir);
                        CopyDirectoryRecursive(sourceRoot, targetPluginDir);
                    }
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(tempExtract)) Directory.Delete(tempExtract, true);
                    }
                    catch { }
                }

                if (stagedUpdate)
                {
                    PromptRestartForPluginUpdate(detectedPluginName);
                    return;
                }
            }
            else
            {
                // 不再把「什么都没装」当成功：不支持的类型直接报错退出
                ModernDialog.Show(
                    Localization.IsEnglish
                        ? "Select a .zip plugin package. To import a folder, choose Plugin folder in the previous step."
                        : "请选择 .zip 插件包；要导入文件夹，请在上一步选择「插件文件夹」。",
                    Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool loaded = ActivateAndHotLoad(targetPluginDir, detectedPluginName);

            // 加载失败绝不能报「导入成功」——那正是用户看到"导入了但列表里没有"的直接原因。
            if (!loaded)
            {
                ShowPluginLoadFailure();
                return;
            }

            // 只有翻译插件用固定的「翻译热键」文案；其余插件一律用通用成功文案。
            // 之前无条件拼接翻译热键，会给"智能段落整理"这类插件谎报一个它根本没有的快捷键。
            // 导入结果走页内提示（自动淡出），不再弹 ModalDialog：
            // 弹窗既打断操作，又会和热键冲突通知打架（一条说「已就绪」一条说「未生效」）。
            (string noticeText, string noticeHotkey) = BuildPluginImportMessage(targetPluginDir, detectedPluginName);
            ShowPluginsNotice(noticeText, noticeHotkey);
        }

        private System.Windows.Threading.DispatcherTimer? _pluginsNoticeTimer;

        /// <summary>
        /// 导入结果提示：左下角浮层，淡入 → 停 4 秒 → 淡出。
        /// 曾经是列表上方的一条流内提示，出现/消失会把整张列表上下顶一下。
        /// <paramref name="hotkey"/> 非空时在右侧显示一枚键帽；文案与键帽分列，
        /// 键帽不会被压缩，三个 / 四个键的快捷键都能完整显示。
        /// </summary>
        private void ShowPluginsNotice(string text, string? hotkey = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return;

                PluginsNoticeText.Text = text;

                bool hasHotkey = !string.IsNullOrWhiteSpace(hotkey);
                PluginsNoticeHotkeyText.Text = hasHotkey ? hotkey : "";
                PluginsNoticeHotkeyBorder.Visibility = hasHotkey ? Visibility.Visible : Visibility.Collapsed;

                PluginsNoticeBorder.Visibility = Visibility.Visible;
                PluginsNoticeBorder.BeginAnimation(
                    OpacityProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));

                _pluginsNoticeTimer?.Stop();
                var timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(4)
                };
                _pluginsNoticeTimer = timer;
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    HidePluginsNotice();
                };
                timer.Start();
            }
            catch
            {
                // 提示失败不影响导入结果。
            }
        }

        private void HidePluginsNotice()
        {
            var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (_, _) => PluginsNoticeBorder.Visibility = Visibility.Collapsed;
            PluginsNoticeBorder.BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>导入整个插件文件夹：源目录已在 plugins 内则就地加载，否则复制一份进去。</summary>
        private void ImportPluginDirectory(string sourceDir)
        {
            string? pluginRoot = ResolvePluginRoot(sourceDir);
            if (string.IsNullOrEmpty(pluginRoot))
            {
                ModernDialog.Show(
                    Localization.IsEnglish
                        ? "No plugin.json in the selected folder, so it cannot be imported as a plugin."
                        : "所选文件夹里没有 plugin.json，不能作为扩展插件导入。",
                    Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 复制之前先确认这是"能直接加载的插件目录"。
            // 用户很容易选中插件源码目录（只有 .cs/csproj，没有编译产物），
            // 先复制再加载会把一份没用的源码留在 plugins/ 里，还会给出难以理解的报错。
            if (!LooksLikeLoadablePlugin(pluginRoot!, out string missing))
            {
                ModernDialog.Show(
                    (Localization.IsEnglish
                        ? "This folder was not imported because it cannot be loaded directly.\n\n"
                        : "该文件夹没有导入，因为它不是可以直接加载的插件目录。\n\n")
                    + missing
                    + (Localization.IsEnglish
                        ? "\n\nTip: pick the folder that contains the built .dll and plugin.json "
                          + "(the publish output, or the folder you get by unzipping the plugin package), "
                          + "not the plugin's source-code folder."
                        : "\n\n提示：请选择包含编译好的 .dll 和 plugin.json 的目录"
                          + "（即 dotnet publish 的输出目录，或解压插件包得到的目录），不要选插件的源码目录。"),
                    Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string pluginsDir = GetPluginsDirectory();
            if (!Directory.Exists(pluginsDir)) Directory.CreateDirectory(pluginsDir);

            string pluginsFull = Path.GetFullPath(pluginsDir).TrimEnd(Path.DirectorySeparatorChar);
            string sourceFull = Path.GetFullPath(pluginRoot).TrimEnd(Path.DirectorySeparatorChar);
            string folderName = Path.GetFileName(sourceFull);
            if (string.IsNullOrWhiteSpace(folderName)) folderName = "plugin";

            string targetDir = sourceFull;
            bool alreadyInPlace =
                sourceFull.Length > pluginsFull.Length &&
                sourceFull.StartsWith(pluginsFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

            if (!alreadyInPlace)
            {
                targetDir = Path.Combine(pluginsDir, folderName);
                if (PluginManager.IsPluginDirectoryLoaded(targetDir))
                {
                    PluginManager.StagePendingPluginUpdate(sourceFull, pluginsDir, folderName);
                    PromptRestartForPluginUpdate(folderName);
                    return;
                }
                if (Directory.Exists(targetDir))
                {
                    try { Directory.Delete(targetDir, true); } catch { }
                }
                CopyDirectoryRecursive(sourceFull, targetDir);
            }

            if (!ActivateAndHotLoad(targetDir, folderName))
            {
                ShowPluginLoadFailure();
                return;
            }

            (string noticeText, string noticeHotkey) = BuildPluginImportMessage(targetDir, folderName);
            ShowPluginsNotice(noticeText, noticeHotkey);
        }

        private void PromptRestartForPluginUpdate(string pluginName)
        {
            string msg = Localization.IsEnglish
                ? $"A new version of \"{pluginName}\" is ready and will take effect after restarting SnapFind (your settings are preserved).\n\nRestart now?"
                : $"插件「{pluginName}」的新版本已准备就绪，重启 SnapFind 后生效（个人设置将保留）。\n\n是否立即重启？";
            string title = Localization.IsEnglish ? "Plugin Update Ready" : "插件更新就绪";
            string restartLabel = Localization.IsEnglish ? "Restart Now" : "立即重启";
            string laterLabel = Localization.IsEnglish ? "Later" : "稍后重启";

            var result = ModernDialog.Show(
                msg, title, MessageBoxButton.OKCancel, MessageBoxImage.Information,
                confirmLabel: restartLabel, cancelLabel: laterLabel);

            if (result == MessageBoxResult.OK)
            {
                try
                {
                    string? exe = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exe))
                    {
                        Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true });
                    }
                    System.Windows.Application.Current?.Shutdown();
                }
                catch { }
            }
            else
            {
                string tip = Localization.IsEnglish
                    ? $"\"{pluginName}\" update staged; restart SnapFind to apply."
                    : $"「{pluginName}」更新已暂存，重启 SnapFind 后生效";
                ShowPluginsNotice(tip);
            }
        }

        /// <summary>目录本身含 plugin.json 就用它；否则只在「恰好一个子目录含清单」时下沉一层。</summary>
        private static string? ResolvePluginRoot(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;
            if (File.Exists(Path.Combine(dir, "plugin.json"))) return dir;

            string? only = null;
            foreach (var sub in Directory.GetDirectories(dir))
            {
                if (!File.Exists(Path.Combine(sub, "plugin.json"))) continue;
                if (only != null) return null;
                only = sub;
            }
            return only;
        }

        /// <summary>把最近一次加载失败的原因如实告诉用户，而不是继续弹「导入成功」。</summary>
        private void ShowPluginLoadFailure()
        {
            string reason = PluginManager.LoadFailures.Count > 0
                ? PluginManager.LoadFailures[^1]
                : (Localization.IsEnglish ? "the plugin could not be loaded" : "插件无法加载");
            ModernDialog.Show(
                (Localization.IsEnglish
                    ? "The plugin was copied, but it failed to load.\n\nReason:\n"
                    : "插件已复制到扩展插件目录，但加载失败。\n\n原因：\n") + reason,
                Localization.TitleError,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        /// <summary>
        /// 激活 + 热加载 + 刷新列表；导入包与导入文件夹共用这段收尾。
        /// 返回 false 表示插件最终没有被加载成功（调用方必须据此决定是否报「导入成功」）。
        /// </summary>
        private bool ActivateAndHotLoad(string pluginDir, string pluginName)
        {
            // 1) 先激活。失败不该中断后续加载（配置写失败也要尽量把插件挂上来）。
            try
            {
                string idToActivate = pluginName.Contains("Translation", StringComparison.OrdinalIgnoreCase)
                    ? "SnapFind.Plugin.Translation"
                    : pluginName;
                PluginManager.SetPluginActive(idToActivate, true);
            }
            catch (Exception ex)
            {
                DiagLog.Warn("Plugins", $"激活插件失败（继续加载）：{pluginName} - {ex.Message}");
            }

            // 2) 热键与托盘是"顺带"的副作用，任何一边抛异常都不得阻断加载。
            try { HostActions.Current?.ReRegisterPluginHotkeys(); }
            catch (Exception ex) { DiagLog.Warn("Plugins", "重注册插件热键失败：" + ex.Message); }

            try { HostActions.Current?.UpdateTrayMenuLanguage(); }
            catch (Exception ex) { DiagLog.Warn("Plugins", "重建托盘菜单失败：" + ex.Message); }

            // 3) 真正加载：返回值必须检查，否则失败会被完全静默（正是"导入后不显示"的成因）。
            bool loaded = false;
            if (!string.IsNullOrEmpty(pluginDir) && Directory.Exists(pluginDir))
            {
                var instance = PluginManager.LoadAndRegisterPlugin(pluginDir);
                loaded = instance != null;
                if (!loaded)
                {
                    string reason = PluginManager.LoadFailures.Count > 0
                        ? PluginManager.LoadFailures[^1]
                        : PluginLoader.LastLoadFailure;
                    DiagLog.Warn("Plugins", $"插件加载失败：{pluginDir} — {reason}");
                }

                try { EnsurePluginOcrEngineItems(); }
                catch (Exception ex) { DiagLog.Warn("Plugins", "刷新 OCR 引擎列表失败：" + ex.Message); }
            }

            // 4) 只重画列表。
            // 这里不能调 RescanPluginsDirectory：它会把插件目录整体卸载重载，
            // 而加载是 UI 线程同步等待（单个最长 10 秒），会让导入直接卡住界面。
            RefreshPluginsList();
            return loaded;
        }

        // 插件页拖拽：直接拖 zip / dll / 插件文件夹进来
        internal void PluginsDropZone_DragOver(object sender, System.Windows.DragEventArgs e)
        {
            e.Effects = System.Windows.DragDropEffects.None;
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                var paths = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                if (paths != null && paths.Length == 1)
                {
                    string ext = Path.GetExtension(paths[0]).ToLowerInvariant();
                    if (Directory.Exists(paths[0]) || ext == ".zip")
                    {
                        e.Effects = System.Windows.DragDropEffects.Copy;
                    }
                }
            }
            e.Handled = true;
        }

        internal void PluginsDropZone_Drop(object sender, System.Windows.DragEventArgs e)
        {
            try
            {
                if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return;
                var paths = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                if (paths == null || paths.Length == 0) return;

                if (paths.Length > 1)
                {
                    ModernDialog.Show(
                        Localization.IsEnglish ? "Drop one plugin at a time." : "一次只能拖入一个插件。",
                        Localization.TitleInfo, MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (Directory.Exists(paths[0])) ImportPluginDirectory(paths[0]);
                else ImportPluginPackage(paths[0]);
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.PluginsImportFailed, Localization.TitleError,
                    MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
        }

        private static void CopyDirectoryRecursive(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string targetFile = Path.Combine(targetDir, Path.GetFileName(file));
                File.Copy(file, targetFile, true);
            }
            foreach (var subDir in Directory.GetDirectories(sourceDir))
            {
                string targetSubDir = Path.Combine(targetDir, Path.GetFileName(subDir));
                CopyDirectoryRecursive(subDir, targetSubDir);
            }
        }

        private void BtnToggleReleaseNotes_Click(object sender, RoutedEventArgs e)
        {
            bool expand = Motion.ToggleExpand(ChangelogPanel, Motion.SlowMs);
            BtnToggleReleaseNotes.Content = expand ? Localization.UpdateReleaseNotesHide : Localization.UpdateReleaseNotesToggle;
        }

        private void PopulateDiagnostics()
        {
            OcrHelper.OcrDiagnosticSnapshot? snapshot = null;
            try { snapshot = OcrHelper.GetDiagnosticSnapshot(); } catch { }

            bool paddleInstalled = false;
            try { paddleInstalled = PaddleRuntimeManager.IsInstalledFor(ConfigManager.Current.OcrModel); } catch { }

            (bool screenshotHotkey, bool panelHotkey, bool _) = (RuntimeStatus.HotkeyRegistration.Screenshot, RuntimeStatus.HotkeyRegistration.ControlPanel, RuntimeStatus.HotkeyRegistration.Translate);

            string engine = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);
            string? model = snapshot?.CurrentModel;
            if (string.IsNullOrWhiteSpace(model))
            {
                model = ConfigManager.Current.OcrModel;
            }

            string initError = snapshot?.InitError ?? "";
            // 以“上次注册是否真的请求了翻译热键”为准：未请求（插件未启用/热键被清空）不算失败。
            bool translateExpected = PluginManager.IsTranslationPluginAvailable;
            bool translateOk = !translateExpected || RuntimeStatus.TranslationHotkeyRegistered;
            // v4：懒加载下“引擎尚未初始化”是正常状态，不再当成异常；只有初始化真的报错才算问题
            bool statusOk = initError.Length == 0 && screenshotHotkey && panelHotkey && translateOk;

            string statusText;
            if (statusOk)
            {
                statusText = Localization.IsEnglish ? "Ready" : "正常";
            }
            else
            {
                var reasons = new List<string>();
                if (initError.Length > 0)
                {
                    reasons.Add(initError);
                }
                if (!screenshotHotkey)
                {
                    reasons.Add(Localization.IsEnglish ? "screenshot hotkey not registered" : "截图快捷键未注册");
                }
                if (!panelHotkey)
                {
                    reasons.Add(Localization.IsEnglish ? "control center hotkey not registered" : "控制中心快捷键未注册");
                }
                if (!translateOk)
                {
                    reasons.Add(Localization.StatusTranslateHotkeyNotRegistered);
                }
                statusText = string.Join(Localization.IsEnglish ? "; " : "；", reasons);
            }

            // 「环境状态」行已与顶部徽章合并，不再单独占一行
            if (AboutBentoDiagBadgeText != null)
            {
                AboutBentoDiagBadgeText.Text = statusOk
                    ? (Localization.IsEnglish ? "Ready" : "环境正常")
                    : (Localization.IsEnglish ? "Attention" : "需检查");
                AboutBentoDiagBadgeText.Foreground = statusOk
                    ? (System.Windows.Media.Brush)FindResource("SuccessGreen")
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB4, 0x53, 0x09));
            }
            if (AboutDiagBadgeBorder != null)
            {
                AboutDiagBadgeBorder.Background = statusOk
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEF, 0xF8, 0xF3))
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xF7, 0xED));
                AboutDiagBadgeBorder.BorderBrush = statusOk
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xCD, 0xE8, 0xDA))
                    : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xD9, 0xB5));
            }

            string osArch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();
            SetDiagValue(AboutDiagSystemArchText,
                $"{osArch} · {(Environment.Is64BitProcess ? "64-bit" : "32-bit")}");

            SetDiagValue(AboutDiagRuntimeText,
                System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);

            string runtimeDetail = engine + " · " + model;
            if (string.Equals(engine, "PaddleOCR", StringComparison.OrdinalIgnoreCase) && !paddleInstalled)
            {
                runtimeDetail += Localization.IsEnglish ? " (runtime missing)" : "（运行库缺失）";
            }
            SetDiagValue(AboutDiagInferenceText, runtimeDetail);

            SetDiagValue(AboutDiagHwAccelText,
                Localization.IsEnglish ? "CPU (ONNX Runtime CPU EP)" : "CPU（ONNX Runtime CPU 执行器）");

            string modelsDir = snapshot?.ModelsDir ?? "";
            SetDiagValue(AboutDiagModelsDirText, string.IsNullOrWhiteSpace(modelsDir) ? "—" : modelsDir);

            SetDiagValue(AboutDiagConfigPathText, ConfigManager.ConfigDirectory);
        }

        private static void SetDiagValue(TextBlock? block, string value)
        {
            if (block == null) return;
            block.Text = value;
            block.ToolTip = value;
        }

        internal void BtnOpenConfigDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string cacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache");
                if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);
                Process.Start(new ProcessStartInfo { FileName = cacheDir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgOpenFolderFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
        }

        internal void BtnCopyDiag_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Version version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
                string productVersion = "";
                try { productVersion = FileVersionInfo.GetVersionInfo(Process.GetCurrentProcess().MainModule!.FileName).ProductVersion ?? ""; } catch { }
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string cacheDir = Path.Combine(baseDir, "cache");
                string configPath = Path.Combine(cacheDir, "config.json");
                string pluginsDir = Path.Combine(baseDir, "plugins");
                string exePath = "";
                try { exePath = Process.GetCurrentProcess().MainModule?.FileName ?? ""; } catch { }
                string configStatus = File.Exists(configPath) ? $"exists ({new FileInfo(configPath).Length} B, {new FileInfo(configPath).LastWriteTime:yyyy-MM-dd HH:mm:ss})" : "missing";
                long memMB = 0; try { memMB = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024); } catch { }
                long gcMB = 0; try { gcMB = GC.GetTotalMemory(false) / (1024 * 1024); } catch { }
                string screen = "";
                try
                {
                    var src = System.Windows.Forms.Screen.PrimaryScreen;
                    screen = $"{src?.Bounds.Width}x{src?.Bounds.Height}";
                }
                catch { }
                string screens = "";
                try
                {
                    foreach (var s in System.Windows.Forms.Screen.AllScreens)
                        screens += $"{s.Bounds.Width}x{s.Bounds.Height}@{s.BitsPerPixel}bpp{(s.Primary ? "(primary)" : "")}; ";
                }
                catch { }
                var sb = new StringBuilder();
                sb.AppendLine("SnapFind Diagnostic Report");
                sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (local)");
                sb.AppendLine($"Version: v{version.Major}.{version.Minor}.{version.Build}" + (string.IsNullOrEmpty(productVersion) ? "" : $" (product {productVersion})"));
#if USE_RAPID_OCR
                sb.AppendLine("Edition: Rapid");
#else
                sb.AppendLine($"Edition: {ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine)}");
#endif
                sb.AppendLine($"ProcessId: {Process.GetCurrentProcess().Id} Uptime: {(DateTime.UtcNow - DiagLog.SessionStartUtc)}");
                sb.AppendLine($"OS: {Environment.OSVersion}");
                sb.AppendLine($"CLR: {Environment.Version}");
                sb.AppendLine($"Arch: {(Environment.Is64BitProcess ? "x64" : "x86")} Cores: {Environment.ProcessorCount}");
                sb.AppendLine($"ExePath: {exePath}");
                sb.AppendLine($"BaseDir: {baseDir}");
                sb.AppendLine($"ConfigDir: {cacheDir}");
                sb.AppendLine($"Config: {configPath} ({configStatus})");
                sb.AppendLine($"PluginsDir: {pluginsDir}");
                sb.AppendLine($"LogFile: {DiagLog.LogFilePath} ({(File.Exists(DiagLog.LogFilePath) ? $"{DiagLog.LogFileSize} B" : "missing")})");
                sb.AppendLine($"ProcessMemory: ~{memMB} MB GCHeap: {gcMB} MB");
                sb.AppendLine($"PrimaryScreen: {screen}");
                sb.AppendLine($"Screens: {screens}");
                try
                {
                    var src = PresentationSource.FromVisual(this);
                    double dpiX = 96, dpiY = 96;
                    if (src?.CompositionTarget != null) { dpiX = src.CompositionTarget.TransformToDevice.M11 * 96; dpiY = src.CompositionTarget.TransformToDevice.M22 * 96; }
                    sb.AppendLine($"DPI: {dpiX:0} x {dpiY:0} (scale {dpiX / 96:0.00})");
                }
                catch { sb.AppendLine("DPI: unavailable"); }
                try
                {
                    var cfg = ConfigManager.Current;
                    string host = "";
                    try { host = new Uri(cfg.SearchEngineUrl ?? "").Host; } catch { host = "custom"; }
                    sb.AppendLine($"ConfigSummary: Lang={cfg.Language} SearchHost={host} Hotkey={cfg.HotkeyModifiers}+{cfg.HotkeyKey} PanelHotkey={cfg.ControlPanelHotkeyModifiers}+{cfg.ControlPanelHotkeyKey} StartWin={cfg.StartWithWindows} OcrModel={cfg.OcrModel} AutoCopy={cfg.AutoCopyToClipboard} NoEditWin={cfg.DoNotOpenEditWindow} MultiRegion={cfg.MultiRegionSelection} FontSize={cfg.ResultFontSize} Translate={cfg.EnableTranslation}/{cfg.DefaultTargetLanguage} DisabledPlugins={(cfg.DisabledPlugins?.Count ?? 0)}");
                }
                catch { }
                try
                {
                    var cfg0 = ConfigManager.Current;
                    sb.AppendLine($"Hotkeys: Screenshot={cfg0.HotkeyModifiers}+{cfg0.HotkeyKey} ControlPanel={cfg0.ControlPanelHotkeyModifiers}+{cfg0.ControlPanelHotkeyKey} Translate={(PluginManager.IsTranslationPluginAvailable ? cfg0.TranslateHotkeyModifiers + "+" + cfg0.TranslateHotkeyKey : "disabled")}");
                    var hk = RuntimeStatus.HotkeyRegistration;
                    sb.AppendLine($"HotkeyRegistered: Screenshot={hk.Screenshot} ControlPanel={hk.ControlPanel} Translate={hk.Translate}");
                    sb.AppendLine(RuntimeStatus.HotkeyDiagnostics);
                    sb.AppendLine(RuntimeStatus.CaptureDiagnostics);
                }
                catch { }
                sb.AppendLine($"Update: lastFetched={(_releaseInfo == null ? "none" : _releaseInfo.TagName)} ignored={ConfigManager.Current.IgnoredVersion}");
                var installed = PluginManager.GetInstalledPlugins();
                int active = 0; foreach (var pi in installed) if (pi.IsActive) active++;
                sb.AppendLine($"Plugins: {installed.Count} loaded, {active} active");
                sb.AppendLine($"PluginDirs: {string.Join("; ", Directory.Exists(pluginsDir) ? Directory.GetDirectories(pluginsDir).Select(Path.GetFileName).ToArray() : new string[0])}");
                foreach (var pi in installed)
                    sb.AppendLine($"  - {pi.Id} v{pi.Version} active={pi.IsActive} caps=[{string.Join(",", pi.Capabilities ?? new List<string>())}] loc={pi.Location}");
                var failures = PluginManager.LoadFailures;
                sb.AppendLine($"PluginLoadFailures: {failures.Count}");
                foreach (var f in failures) sb.AppendLine($"  ! {f}");
                try
                {
                    int transformCount = PluginManager.GetTextTransforms().Count;
                    int commandCount = PluginManager.GetCommands().Count;
                    int actionCount = PluginManager.GetResultActions().Count;
                    var extFaults = PluginManager.ExtensionFaults;
                    sb.AppendLine($"PluginExtensions: transforms={transformCount} commands={commandCount} resultActions={actionCount} eventSinks={PluginManager.GetEventSinks().Count}");
                    sb.AppendLine($"PluginExtensionFaults: {extFaults.Count}");
                    foreach (var f in extFaults) sb.AppendLine($"  ! {f}");
                }
                catch { }
                try
                {
                    var snap = OcrHelper.GetDiagnosticSnapshot();
                    sb.AppendLine($"OCR: State={snap.State} Ready={snap.EngineReady} Configured={snap.ConfiguredModel} Current={snap.CurrentModel} Initializing={snap.InitializingModel} InitTask={snap.InitTaskStatus} InFlight={snap.InFlightCount} Error={(string.IsNullOrEmpty(snap.InitError) ? "none" : snap.InitError)} TimeoutMs={snap.InitTimeoutMs}");
                    sb.AppendLine($"PaddlePhase={PaddlePhase} UpdatePhase={UpdatePhase} StagedState={RuntimeStatus.StagedState}");
                    sb.AppendLine($"OCR ModelsDir: {snap.ModelsDir}");
                    sb.AppendLine($"OCR Scripts: loaded=[{string.Join(",", snap.ScriptEngines)}] winner={snap.LastWinningScript} fallbackBusy={snap.FallbackBusy} lastRefineFail={snap.LastRefineFailAt}");
                    sb.AppendLine($"OCR Stats: recognitions={snap.RecognizeCount} lastMs={snap.LastRecognizeMs} lastBlocks={snap.LastRecognizeBlocks} lastError={(string.IsNullOrEmpty(snap.LastRecognizeError) ? "none" : snap.LastRecognizeError)}");
                    foreach (var mf in snap.ModelFiles) sb.AppendLine($"  model {mf}");
                }
                catch { }
                var recent = DiagLog.RecentEntries(50);
                sb.AppendLine($"DiagLog: entries={DiagLog.RecentCount} errors={DiagLog.ErrorCount} warns={DiagLog.WarnCount}");
                sb.AppendLine("RecentLog:");
                foreach (var en in recent.TakeLast(40)) sb.AppendLine($"  {en.ToReportLine()}");
                var tail = DiagLog.ReadFileTail(20);
                if (tail.Count > 0) { sb.AppendLine("LogFileTail:"); foreach (var line in tail) sb.AppendLine($"  {line}"); }
                ClipboardService.SetText(sb.ToString());
                ModernDialog.Show(Localization.MsgDiagCopied, "SnapFind", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch { }
        }

        /// <summary>上一次渲染的插件列表指纹；一样就跳过重建。</summary>
        private string? _pluginsListSignature;

        private static string BuildPluginsListSignature(System.Collections.Generic.List<PluginInfo> plugins)
        {
            var sb = new StringBuilder();
            foreach (var p in plugins)
            {
                sb.Append(p.Id).Append('|')
                  .Append(p.IsActive ? '1' : '0').Append('|')
                  .Append(p.Name).Append('|')
                  .Append(p.Version).Append('|')
                  .Append(p.Description).Append('|')
                  .Append(p.Permissions?.Count ?? 0).Append('|')
                  .Append(p.Hotkeys?.Count ?? 0);

                // 热键手势/注册状态纳入指纹：改键后条目数不变，也必须重建卡片重绘胶囊，
                // 否则旧卡片复用、新组合键不刷新。
                if (p.Hotkeys != null)
                {
                    foreach (var h in p.Hotkeys)
                    {
                        sb.Append('|').Append(h.Id).Append('=')
                          .Append(h.Gesture ?? "").Append(':')
                          .Append(h.IsRegistered ? '1' : '0');
                    }
                }

                sb.Append('\n');
            }
            return sb.ToString();
        }

        internal void BtnOpenPluginFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string pluginsDir = GetPluginsDirectory();
                if (!Directory.Exists(pluginsDir))
                {
                    Directory.CreateDirectory(pluginsDir);
                }
                Process.Start(new ProcessStartInfo
                {
                    FileName = pluginsDir,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgOpenFolderFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
        }

        internal void BtnRefreshPlugins_Click(object sender, RoutedEventArgs e)
        {
            // 刷新 = 真的重扫 plugins 目录并热加载（放进目录的插件不必重启）
            try
            {
                int added = PluginManager.RescanPluginsDirectory();
                if (added > 0)
                {
                    HostActions.Current?.ReRegisterPluginHotkeys();
                    HostActions.Current?.UpdateTrayMenuLanguage();
                    EnsurePluginOcrEngineItems();
                }
            }
            catch
            {
                // 扫描失败不影响列表重绘
            }

            RefreshPluginsList();
        }

        private void RefreshPluginsList(bool force = false)
        {
            try
            {
                var plugins = PluginManager.GetInstalledPlugins();

                // 内容没变就别重建控件。重建会让开关重新播放一次滑块动画、
                // 滚动条先消失再出现，视觉上就是"点刷新时右边的开关自己跳了一下"。
                string signature = BuildPluginsListSignature(plugins);
                RefreshPluginHotkeysInHotkeysTab();
                if (!force
                    && string.Equals(signature, _pluginsListSignature, StringComparison.Ordinal)
                    && PluginsItemsHost.Items.Count == plugins.Count)
                {
                    return;
                }

                _pluginsListSignature = signature;
                PluginsItemsHost.Items.Clear();

                if (plugins.Count == 0)
                {
                    PluginsStatusText.Text = Localization.PluginsLoadedCount(0, 0);
                    if (BadgeNavPluginsCount != null) BadgeNavPluginsCount.Text = "0";
                    UpdatePluginsEmptyState();
                    return;
                }

                int activeCount = 0;
                foreach (var plugin in plugins)
                {
                    if (plugin.IsActive) activeCount++;
                    PluginsItemsHost.Items.Add(BuildPluginCard(plugin));
                }

                PluginsStatusText.Text = Localization.PluginsLoadedCount(plugins.Count, activeCount);
                if (BadgeNavPluginsCount != null)
                {
                    BadgeNavPluginsCount.Text = plugins.Count.ToString();
                }
                UpdatePluginsEmptyState();
            }
            catch (Exception ex)
            {
                DiagLog.Error("Plugins", "RefreshPluginsList failed", ex);
                PluginsStatusText.Text = Localization.PluginsLoadedCount(0, 0);
                UpdatePluginsEmptyState();
            }
            finally
            {
                UpdatePluginDependentUI();
            }
        }

        /// <summary>
        /// 只刷新计数与空态，不重建卡片列表。
        /// 开关切换后走这里：重建会让整个列表闪一下，也会打断滑块自己的 160 ms 位移。
        /// </summary>
        private void RefreshPluginsSummary()
        {
            try
            {
                var plugins = PluginManager.GetInstalledPlugins();
                int activeCount = 0;
                foreach (var p in plugins) if (p.IsActive) activeCount++;

                if (PluginsStatusText != null)
                {
                    PluginsStatusText.Text = Localization.PluginsLoadedCount(plugins.Count, activeCount);
                }
                if (BadgeNavPluginsCount != null)
                {
                    BadgeNavPluginsCount.Text = plugins.Count.ToString();
                }
                UpdatePluginsEmptyState();
            }
            catch (Exception ex)
            {
                DiagLog.Error("Plugins", "RefreshPluginsSummary failed", ex);
            }
            finally
            {
                UpdatePluginDependentUI();
            }
        }

        /// <summary>
        /// Toggle the empty-state banner vs. the virtualized plugin list.
        /// </summary>
        private void UpdatePluginsEmptyState()
        {
            bool empty = PluginsItemsHost.Items.Count == 0;
            PluginsEmptyStateBorder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            PluginsItemsHost.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;

            // 插件开发指南入口已整体移除（控件、点击处理、本地化字符串一并删掉），
            // 将来若要重新提供开发入口，需要同时恢复 XAML 块与这里的状态联动。

        }

        /// <summary>
        /// Snapshot the theme brushes + styles once. BuildPluginCard reads from these
        /// cached fields instead of calling FindResource per element per redraw.
        /// </summary>
        private void RefreshThemeBridge()
        {
            var res = Application.Current?.Resources;
            if (res != null)
            {
                _brushText = (res["ThemeText"] as System.Windows.Media.Brush) ?? _brushText;
                _brushSubText = (res["ThemeSubText"] as System.Windows.Media.Brush) ?? _brushSubText;
                _brushInputBg = (res["ThemeInputBg"] as System.Windows.Media.Brush) ?? _brushInputBg;
                _brushInputFg = (res["ThemeInputFg"] as System.Windows.Media.Brush) ?? _brushInputFg;
                _brushInputBorder = (res["ThemeInputBorder"] as System.Windows.Media.Brush) ?? _brushInputBorder;
                _brushHoverBg = (res["ThemeHoverBg"] as System.Windows.Media.Brush) ?? _brushHoverBg;
                _brushWindowBorder = (res["ThemeWindowBorder"] as System.Windows.Media.Brush) ?? _brushWindowBorder;
                _brushWindowBg = (res["ThemeWindowBg"] as System.Windows.Media.Brush) ?? _brushWindowBg;

                if (FindResource("ModernButton") is Style ms) _styleModernButton = ms;
                if (FindResource("PrimaryButton") is Style ps) _stylePrimaryButton = ps;
                if (FindResource("DangerButton") is Style ds) _styleDangerButton = ds;
                if (FindResource("ThemeComboBoxTemplate") is ControlTemplate ct) _tplComboBox = ct;
            }
        }

        /// <summary>取主题资源画笔；资源缺失时回退到给定浅色值（仅兜底，正常走 DynamicResource 主题键）。</summary>
        private static System.Windows.Media.Brush ResBrush(string key, byte r, byte g, byte b)
            => Application.Current?.TryFindResource(key) as System.Windows.Media.Brush
               ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));

        private static System.Windows.Shapes.Path CreatePluginActionIcon(string resourceKey, System.Windows.Media.Brush stroke)
        {
            object? res = Application.Current?.TryFindResource(resourceKey);
            return new System.Windows.Shapes.Path
            {
                Data = (res as Geometry) ?? Geometry.Empty,
                Stroke = stroke,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
        }


        internal void AboutLinkGithub_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://github.com/Loecedas/SnapFind") { UseShellExecute = true }); } catch { }
        }

        internal void AboutLinkWebsite_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://snapfind.baseye.org/") { UseShellExecute = true }); } catch { }
        }

        internal void AboutLinkIssues_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://github.com/Loecedas/SnapFind/issues") { UseShellExecute = true }); } catch { }
        }

        // ─────────────────────────────────────────────────────────────────
        // 关于页 · 更新卡
        // ─────────────────────────────────────────────────────────────────

        /// <summary>把下载源三档填进下拉框（官方 / 自动 / 加速镜像）。</summary>
        private void PopulateUpdateSourceCombo()
        {
            if (UpdateSourceCombo == null) return;

            string current = NormalizeUpdateSource(ConfigManager.Current.UpdateDownloadSource);
            UpdateSourceCombo.Items.Clear();

            void Add(string tag, string zh, string en)
            {
                var item = new ComboBoxItem
                {
                    Tag = tag,
                    Content = Localization.IsEnglish ? en : zh
                };
                UpdateSourceCombo.Items.Add(item);
                if (string.Equals(tag, current, StringComparison.OrdinalIgnoreCase))
                {
                    UpdateSourceCombo.SelectedItem = item;
                }
            }

            Add("auto", "自动检测", "Automatic");
            Add("official", "GitHub 官方", "GitHub (official)");
            Add("mirror", "加速镜像", "Accelerated mirror");

            if (UpdateSourceCombo.SelectedIndex < 0) UpdateSourceCombo.SelectedIndex = 0;
        }

        private static string NormalizeUpdateSource(string? value)
        {
            return value?.Trim().ToLowerInvariant() switch
            {
                "official" => "official",
                "mirror" => "mirror",
                _ => "auto"
            };
        }

        internal void UpdateSourceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            if (UpdateSourceCombo?.SelectedItem is not ComboBoxItem item) return;
            string tag = item.Tag?.ToString() ?? "official";
            if (string.Equals(ConfigManager.Current.UpdateDownloadSource, tag, StringComparison.OrdinalIgnoreCase)) return;
            ConfigManager.Current.UpdateDownloadSource = tag;
            ConfigManager.Save();
        }

        /// <summary>打开更新日志弹窗（独立窗口，内容自带滚动）。</summary>
        // ─────────────────────────────────────────────────────────────────
        // 诊断卡 · 路径操作
        // ─────────────────────────────────────────────────────────────────

        internal void BtnCopyModelsDir_Click(object sender, RoutedEventArgs e)
        {
            ClipboardService.SetText(AboutDiagModelsDirText?.Text ?? string.Empty);
        }

        internal void BtnCopyConfigPath_Click(object sender, RoutedEventArgs e)
        {
            ClipboardService.SetText(ConfigManager.ConfigDirectory);
        }

        internal void BtnOpenModelDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string dir = AboutDiagModelsDirText?.Text ?? "";
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                {
                    string rapid = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libs", "rapid", "rapid_models");
                    string paddle = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libs", "paddle", "inference");
                    dir = Directory.Exists(rapid) ? rapid : (Directory.Exists(paddle) ? paddle : AppDomain.CurrentDomain.BaseDirectory);
                }
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.IsEnglish ? "Could not open the model folder." : "无法打开模型目录。",
                    Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
            }
        }
    }
}

