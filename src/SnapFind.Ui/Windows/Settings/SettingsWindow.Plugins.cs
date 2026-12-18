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

        private static string GetPluginsDirectory()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "plugins");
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
                    Filter = Localization.PluginsFilterText,
                    Multiselect = true
                };

                if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
                {
                    ImportPluginPaths(dlg.FileNames);
                }
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.PluginsImportFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
        }

        private static string? ResolveInstalledPluginFolderName(string pluginId)
        {
            if (string.IsNullOrWhiteSpace(pluginId)) return null;
            try
            {
                foreach (PluginInfo p in PluginManager.GetInstalledPlugins())
                {
                    if (string.Equals(p.Id, pluginId, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(p.Location))
                    {
                        string dirName = Path.GetFileName(p.Location.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        if (!string.IsNullOrWhiteSpace(dirName)) return dirName;
                    }
                }
            }
            catch { }
            return null;
        }

        private bool TryInstallPluginZip(string zipFilePath, string? preferredFolderName, out bool stagedUpdate, out string folderName, out string targetPluginDir)
            => TryInstallPluginZip(zipFilePath, preferredFolderName, out stagedUpdate, out folderName, out targetPluginDir, out _);

        private bool TryInstallPluginZip(string zipFilePath, string? preferredFolderName, out bool stagedUpdate, out string folderName, out string targetPluginDir, out string? errorMessage)
        {
            stagedUpdate = false;
            errorMessage = null;
            string? existingFolder = !string.IsNullOrWhiteSpace(preferredFolderName)
                ? ResolveInstalledPluginFolderName(preferredFolderName)
                : null;
            folderName = !string.IsNullOrWhiteSpace(existingFolder)
                ? existingFolder!
                : (!string.IsNullOrWhiteSpace(preferredFolderName)
                    ? preferredFolderName
                    : Path.GetFileNameWithoutExtension(zipFilePath));
            targetPluginDir = "";

            string pluginsDir = GetPluginsDirectory();
            if (!Directory.Exists(pluginsDir))
            {
                Directory.CreateDirectory(pluginsDir);
            }

            string tempExtract = Path.Combine(Path.GetTempPath(), "SnapFind_Plugin_Ext_" + Guid.NewGuid().ToString("N"));
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(zipFilePath, tempExtract);

                var topDirs = Directory.GetDirectories(tempExtract);
                var topFiles = Directory.GetFiles(tempExtract);

                string sourceRoot;
                if (topDirs.Length == 1 && topFiles.Length == 0)
                {
                    sourceRoot = topDirs[0];
                    if (string.IsNullOrWhiteSpace(preferredFolderName))
                    {
                        folderName = Path.GetFileName(topDirs[0]);
                    }
                }
                else
                {
                    sourceRoot = tempExtract;
                    if (string.IsNullOrWhiteSpace(preferredFolderName))
                    {
                        int vIdx = folderName.IndexOf("_v", StringComparison.OrdinalIgnoreCase);
                        folderName = vIdx > 0 ? folderName.Substring(0, vIdx) : folderName.Split('_')[0];
                    }
                }

                List<string> missingPermissions = PluginVerifier.FindUndeclaredPermissions(sourceRoot);
                if (missingPermissions.Count > 0)
                {
                    errorMessage = (Localization.IsEnglish
                        ? "This plugin calls host features its manifest does not declare: "
                        : "该插件调用了未在清单中声明的宿主能力：")
                        + string.Join(", ", missingPermissions);
                    return false;
                }

                targetPluginDir = Path.Combine(pluginsDir, folderName);

                if (PluginManager.IsPluginDirectoryLoaded(targetPluginDir))
                {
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

                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                DiagLog.Warn("Plugins", $"安装插件压缩包失败：{zipFilePath} — {ex.Message}");
                return false;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempExtract)) Directory.Delete(tempExtract, true);
                }
                catch { }
            }
        }

        private enum PluginImportOutcome
        {
            Loaded,
            StagedUpdate,
            Failed
        }

        private readonly record struct PluginImportResult(
            PluginImportOutcome Outcome,
            string DisplayName,
            string? ErrorMessage = null);

        private static bool IsSupportedDropPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return Directory.Exists(path) ||
                   string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>支持单选或多选导入插件（.zip 或文件夹）。</summary>
        private void ImportPluginPaths(IReadOnlyList<string> paths)
        {
            if (paths == null || paths.Count == 0) return;

            if (paths.Count == 1)
            {
                string single = paths[0];
                if (Directory.Exists(single)) ImportPluginDirectory(single, interactive: true);
                else ImportPluginPackage(single, interactive: true);
                return;
            }

            int loadedCount = 0;
            var stagedNames = new List<string>();
            var failedItems = new List<string>();

            foreach (string path in paths)
            {
                PluginImportResult result = Directory.Exists(path)
                    ? ImportPluginDirectory(path, interactive: false)
                    : ImportPluginPackage(path, interactive: false);

                switch (result.Outcome)
                {
                    case PluginImportOutcome.Loaded:
                        loadedCount++;
                        break;
                    case PluginImportOutcome.StagedUpdate:
                        stagedNames.Add(result.DisplayName);
                        break;
                    case PluginImportOutcome.Failed:
                        string label = Path.GetFileName(path);
                        if (string.IsNullOrWhiteSpace(label)) label = result.DisplayName;
                        failedItems.Add(string.IsNullOrWhiteSpace(result.ErrorMessage)
                            ? label
                            : $"{label}（{result.ErrorMessage}）");
                        break;
                }
            }

            if (failedItems.Count > 0)
            {
                string header = Localization.IsEnglish
                    ? $"{failedItems.Count} plugin(s) failed to import:"
                    : $"有 {failedItems.Count} 个插件导入失败：";
                ModernDialog.Show(
                    header + "\n\n" + string.Join("\n", failedItems),
                    Localization.TitleError,
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning,
                    owner: this);
            }

            if (stagedNames.Count > 0)
            {
                string sep = Localization.IsEnglish ? ", " : "、";
                PromptRestartForPluginUpdate(string.Join(sep, stagedNames));
            }
            else if (loadedCount > 0)
            {
                ShowPluginsNotice(Localization.IsEnglish
                    ? $"Imported {loadedCount} plugins"
                    : $"已成功导入 {loadedCount} 个扩展插件");
            }
        }

        /// <summary>导入单个插件包（.zip）。</summary>
        private PluginImportResult ImportPluginPackage(string fileName, bool interactive = true)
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
                if (!TryInstallPluginZip(fileName, null, out bool stagedUpdate, out detectedPluginName, out targetPluginDir, out string? zipError))
                {
                    return new PluginImportResult(PluginImportOutcome.Failed, detectedPluginName, zipError);
                }

                if (stagedUpdate)
                {
                    if (interactive) PromptRestartForPluginUpdate(detectedPluginName);
                    return new PluginImportResult(PluginImportOutcome.StagedUpdate, detectedPluginName);
                }
            }
            else
            {
                string msg = Localization.IsEnglish
                    ? "Select a .zip plugin package. To import a folder, drag the folder into the plugin list."
                    : "请选择 .zip 插件包；要导入文件夹，请将文件夹拖入插件列表。";
                if (interactive)
                {
                    ModernDialog.Show(msg, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return new PluginImportResult(PluginImportOutcome.Failed, detectedPluginName, msg);
            }

            return FinishImportAndHotLoad(targetPluginDir, detectedPluginName, interactive);
        }

        private PluginImportResult FinishImportAndHotLoad(string targetDir, string pluginName, bool interactive)
        {
            if (!ActivateAndHotLoad(targetDir, pluginName))
            {
                if (interactive) ShowPluginLoadFailure();
                string reason = PluginManager.LoadFailures.Count > 0
                    ? PluginManager.LoadFailures[^1]
                    : (Localization.IsEnglish ? "the plugin could not be loaded" : "插件无法加载");
                return new PluginImportResult(PluginImportOutcome.Failed, pluginName, reason);
            }

            if (interactive)
            {
                // 只有翻译插件用固定的「翻译热键」文案；其余插件一律用通用成功文案。
                // 导入结果走页内提示（自动淡出），不再弹 ModalDialog：
                // 弹窗既打断操作，又会和热键冲突通知打架（一条说「已就绪」一条说「未生效」）。
                (string noticeText, string noticeHotkey) = BuildPluginImportMessage(targetDir, pluginName);
                ShowPluginsNotice(noticeText, noticeHotkey);
            }

            return new PluginImportResult(PluginImportOutcome.Loaded, pluginName);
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
        private PluginImportResult ImportPluginDirectory(string sourceDir, bool interactive = true)
        {
            string? pluginRoot = ResolvePluginRoot(sourceDir);
            string fallbackName = Path.GetFileName(sourceDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(pluginRoot))
            {
                string msg = Localization.IsEnglish
                    ? "No plugin.json in the selected folder, so it cannot be imported as a plugin."
                    : "所选文件夹里没有 plugin.json，不能作为扩展插件导入。";
                if (interactive)
                {
                    ModernDialog.Show(msg, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return new PluginImportResult(PluginImportOutcome.Failed, fallbackName, msg);
            }

            // 复制之前先确认这是"能直接加载的插件目录"。
            // 用户很容易选中插件源码目录（只有 .cs/csproj，没有编译产物），
            // 先复制再加载会把一份没用的源码留在 plugins/ 里，还会给出难以理解的报错。
            if (!LooksLikeLoadablePlugin(pluginRoot!, out string missing))
            {
                if (interactive)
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
                }
                return new PluginImportResult(PluginImportOutcome.Failed, fallbackName, missing);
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
                    if (interactive) PromptRestartForPluginUpdate(folderName);
                    return new PluginImportResult(PluginImportOutcome.StagedUpdate, folderName);
                }
                if (Directory.Exists(targetDir))
                {
                    try { Directory.Delete(targetDir, true); } catch { }
                }
                CopyDirectoryRecursive(sourceFull, targetDir);
            }

            return FinishImportAndHotLoad(targetDir, folderName, interactive);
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
                owner: this,
                confirmLabel: restartLabel, cancelLabel: laterLabel);

            if (result == MessageBoxResult.OK)
            {
                RestartApplicationNow();
            }
            else
            {
                string tip = Localization.IsEnglish
                    ? $"\"{pluginName}\" update staged; restart SnapFind to apply."
                    : $"「{pluginName}」更新已暂存，重启 SnapFind 后生效";
                ShowPluginsNotice(tip);
            }
        }

        private static void RestartApplicationNow()
        {
            try
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = "--open-plugins",
                        UseShellExecute = true
                    });
                }
                System.Windows.Application.Current?.Shutdown();
            }
            catch { }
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
        private static void PreparePluginActivation(string pluginName)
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
        }

        private bool FinishPluginActivation(string pluginDir, LoadedPluginInstance? instance, bool refreshTray)
        {
            bool loaded = instance != null;
            if (!string.IsNullOrEmpty(pluginDir) && Directory.Exists(pluginDir))
            {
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

            if (refreshTray)
            {
                try { HostActions.Current?.ReRegisterPluginHotkeys(); } catch { }
                try { HostActions.Current?.UpdateTrayMenuLanguage(); } catch { }
            }

            RefreshPluginsList();
            return loaded;
        }

        private async System.Threading.Tasks.Task<bool> ActivateAndHotLoadAsync(string pluginDir, string pluginName)
        {
            PreparePluginActivation(pluginName);
            LoadedPluginInstance? instance = !string.IsNullOrEmpty(pluginDir) && Directory.Exists(pluginDir)
                ? await System.Threading.Tasks.Task.Run(() => PluginManager.LoadAndRegisterPlugin(pluginDir))
                : null;
            return FinishPluginActivation(pluginDir, instance, refreshTray: true);
        }

        private bool ActivateAndHotLoad(string pluginDir, string pluginName)
        {
            PreparePluginActivation(pluginName);
            LoadedPluginInstance? instance = !string.IsNullOrEmpty(pluginDir) && Directory.Exists(pluginDir)
                ? PluginManager.LoadAndRegisterPlugin(pluginDir)
                : null;
            return FinishPluginActivation(pluginDir, instance, refreshTray: false);
        }

        // 插件页拖拽：支持单/多个 zip 或插件文件夹直接拖入
        internal void PluginsDropZone_DragOver(object sender, System.Windows.DragEventArgs e)
        {
            e.Effects = System.Windows.DragDropEffects.None;
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                var paths = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                if (paths != null && paths.Length > 0 && paths.All(IsSupportedDropPath))
                {
                    e.Effects = System.Windows.DragDropEffects.Copy;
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

                ImportPluginPaths(paths);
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

            // 未请求的热键（用户禁用 / 插件未启用）不算失败，只看 Satisfied。
            HotkeyRegistrationResult hotkeys = RuntimeStatus.HotkeyRegistration;
            bool screenshotHotkey = hotkeys.ScreenshotSatisfied;
            bool panelHotkey = hotkeys.ControlPanelSatisfied;

            string engine = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);
            string? model = GetModelFromCombo(engine);
            if (string.IsNullOrWhiteSpace(model))
            {
                model = !string.IsNullOrWhiteSpace(snapshot?.CurrentModel)
                    ? snapshot.CurrentModel
                    : ConfigManager.GetModelForEngine(engine);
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
                    : (System.Windows.Media.Brush)FindResource("WarningInk");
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

            // 失败时把具体原因写出来：只给一个「需检查」用户不知道该修什么。
            if (AboutDiagStatusDetailText != null)
            {
                AboutDiagStatusDetailText.Text = statusOk
                    ? ""
                    : (Localization.IsEnglish ? "Reason: " : "原因：") + statusText;
                AboutDiagStatusDetailText.Visibility = statusOk ? Visibility.Collapsed : Visibility.Visible;
            }

            string osArch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();
            SetDiagValue(AboutDiagSystemArchText,
                $"{osArch} · {(Environment.Is64BitProcess ? "64-bit" : "32-bit")}");

            SetDiagValue(AboutDiagRuntimeText,
                System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);

            bool rapidTierAvailable = true;
            if (string.Equals(engine, "RapidOCR", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase))
            {
                try { rapidTierAvailable = OcrHelper.IsRapidTierAvailable(model); } catch { rapidTierAvailable = false; }
            }

            string runtimeDetail = FormatInferenceDetail(engine, model, paddleInstalled, rapidTierAvailable, Localization.IsEnglish);
            SetDiagValue(AboutDiagInferenceText, runtimeDetail);

            SetDiagValue(AboutDiagHwAccelText,
                Localization.IsEnglish ? "CPU (ONNX Runtime CPU EP)" : "CPU（ONNX Runtime CPU 执行器）");

            string modelsDir = snapshot?.ModelsDir ?? "";
            SetDiagValue(AboutDiagModelsDirText, string.IsNullOrWhiteSpace(modelsDir) ? "—" : modelsDir);

            SetDiagValue(AboutDiagConfigPathText, ConfigManager.ConfigDirectory);
        }

        internal static string FormatInferenceDetail(string engine, string model, bool paddleInstalled, bool rapidTierAvailable, bool isEnglish)
        {
            if (string.Equals(engine, "PaddleOCR", StringComparison.OrdinalIgnoreCase) && !paddleInstalled)
            {
                return engine + " · " + model + (isEnglish ? " (runtime missing)" : "（运行库缺失）");
            }

            if (string.Equals(engine, "RapidOCR", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase) &&
                !rapidTierAvailable)
            {
                return isEnglish
                    ? "RapidOCR · PP-OCRv6_tiny (small missing, fallback)"
                    : "RapidOCR · PP-OCRv6_tiny（small 未下载，已回落）";
            }

            return engine + " · " + model;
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
                    var src = MonitorHelper.GetPrimaryMonitor();
                    screen = src != null ? $"{src.Bounds.Width}x{src.Bounds.Height}" : "";
                }
                catch { }
                string screens = "";
                try
                {
                    foreach (var s in MonitorHelper.GetAllMonitors())
                        screens += $"{s.Bounds.Width}x{s.Bounds.Height}@{s.BitsPerPixel}bpp{(s.IsPrimary ? "(primary)" : "")}; ";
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
            string pluginsDir = GetPluginsDirectory();
            var pending = PendingPluginUpdateStore.GetAllPendingVersions(pluginsDir);
            var sb = new StringBuilder();
            foreach (var p in plugins)
            {
                string? pendingVer = null;
                if (!string.IsNullOrWhiteSpace(p.Id) && pending.TryGetValue(p.Id, out var byId))
                    pendingVer = byId;
                else if (!string.IsNullOrWhiteSpace(p.Location))
                {
                    string folder = Path.GetFileName(p.Location.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (!string.IsNullOrEmpty(folder) && pending.TryGetValue(folder, out var byFolder))
                        pendingVer = byFolder;
                }

                sb.Append(p.Id).Append('|')
                  .Append(p.IsActive ? '1' : '0').Append('|')
                  .Append(p.Name).Append('|')
                  .Append(p.Version).Append('|')
                  .Append(pendingVer ?? "").Append('|')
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
            if (BtnCheckPluginUpdate != null)
            {
                BtnCheckPluginUpdate.IsEnabled = !empty;
                BtnCheckPluginUpdate.ToolTip = empty
                    ? (Localization.IsEnglish ? "No extensions installed yet." : "当前尚未安装任何扩展插件")
                    : "https://github.com/Loecedas/SnapFind.Plugin/releases";
            }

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

        private static LucideIcon CreatePluginActionIcon(string resourceKey, System.Windows.Media.Brush stroke)
        {
            object? res = Application.Current?.TryFindResource(resourceKey);
            return new LucideIcon
            {
                Data = (res as Geometry) ?? Geometry.Empty,
                Stroke = stroke,
                StrokeThickness = 2,
                Width = 14,
                Height = 14,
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
            ConfigManager.Current.LastGoodUpdateSource = "";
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

