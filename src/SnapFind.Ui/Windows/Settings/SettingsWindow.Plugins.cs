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
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(fileName, tempExtract);

                    var topDirs = Directory.GetDirectories(tempExtract);
                    var topFiles = Directory.GetFiles(tempExtract);

                    if (topDirs.Length == 1 && topFiles.Length == 0)
                    {
                        string folderName = Path.GetFileName(topDirs[0]);
                        targetPluginDir = Path.Combine(pluginsDir, folderName);
                        if (Directory.Exists(targetPluginDir))
                        {
                            try { Directory.Delete(targetPluginDir, true); } catch { }
                        }
                        Directory.CreateDirectory(targetPluginDir);
                        CopyDirectoryRecursive(topDirs[0], targetPluginDir);
                        detectedPluginName = folderName;
                    }
                    else
                    {
                        string cleanName = detectedPluginName.Split(new[] { '_' })[0];
                        targetPluginDir = Path.Combine(pluginsDir, cleanName);
                        if (Directory.Exists(targetPluginDir))
                        {
                            try { Directory.Delete(targetPluginDir, true); } catch { }
                        }
                        Directory.CreateDirectory(targetPluginDir);
                        CopyDirectoryRecursive(tempExtract, targetPluginDir);
                        detectedPluginName = cleanName;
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
            ShowPluginsNotice(BuildPluginImportMessage(targetPluginDir, detectedPluginName));
        }

        private System.Windows.Threading.DispatcherTimer? _pluginsNoticeTimer;

        /// <summary>
        /// 导入结果提示：左下角浮层，淡入 → 停 4 秒 → 淡出。
        /// 曾经是列表上方的一条流内提示，出现/消失会把整张列表上下顶一下。
        /// </summary>
        private void ShowPluginsNotice(string text)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return;

                PluginsNoticeText.Text = text;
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

            ShowPluginsNotice(BuildPluginImportMessage(targetDir, folderName));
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

        private FrameworkElement BuildPluginHotkeysPanel(PluginInfo plugin, System.Windows.Media.Brush textMain, System.Windows.Media.Brush textSub)
        {
            // 插件声明 hotkeysInSettings 时，卡片不再平铺热键行：热键改键由插件自己的设置弹窗负责，
            // 这里只留一行摘要，避免用户说的「快捷键整块堆在卡片里」。
            if (plugin.HotkeysInSettings)
            {
                var summary = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                summary.Children.Add(new TextBlock
                {
                    Text = Localization.IsEnglish
                        ? $"Hotkeys: {plugin.Hotkeys.Count} · change them in Settings"
                        : $"快捷键 {plugin.Hotkeys.Count} 个 · 在「设置」里修改",
                    FontSize = 11.5,
                    Foreground = textSub,
                    VerticalAlignment = VerticalAlignment.Center
                });
                return summary;
            }

            var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            panel.Children.Add(new TextBlock
            {
                Text = Localization.PluginHotkeysLabel,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                Foreground = textMain,
                Margin = new Thickness(0, 0, 0, 6)
            });

            foreach (PluginHotkeyInfo hotkey in plugin.Hotkeys)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                };

                if (!string.IsNullOrWhiteSpace(hotkey.Description))
                {
                    left.Children.Add(new TextBlock
                    {
                        Text = hotkey.Description,
                        FontSize = 11.5,
                        Foreground = textSub,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 8, 0)
                    });
                }

                var capsule = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(8, 3, 8, 3),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(hotkey.Gesture)
                            ? Localization.NoHotkey
                            : hotkey.Gesture.Replace(",", " + "),
                        FontSize = 11
                    }
                };
                // 颜色全部走 DynamicResource，跟随宿主主题（浅色/深色/英文）切换，不再写死。
                capsule.SetResourceReference(Border.BackgroundProperty, "InputBg");
                capsule.SetResourceReference(Border.BorderBrushProperty, "BorderLight");
                ((TextBlock)capsule.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                left.Children.Add(capsule);

                if (!hotkey.IsRegistered)
                {
                    var conflict = new TextBlock
                    {
                        Text = Localization.PluginHotkeyConflict,
                        FontSize = 11,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0)
                    };
                    conflict.SetResourceReference(TextBlock.ForegroundProperty, "WarningInk");
                    left.Children.Add(conflict);
                }

                Grid.SetColumn(left, 0);
                row.Children.Add(left);

                var rebind = new System.Windows.Controls.Button
                {
                    Content = Localization.BtnRebindHotkey,
                    Style = _styleModernButton,
                    Height = 24,
                    Padding = new Thickness(10, 0, 10, 0),
                    FontSize = 11.5,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                rebind.Click += (_, _) => RebindPluginHotkey(plugin, hotkey);
                Grid.SetColumn(rebind, 1);
                row.Children.Add(rebind);

                panel.Children.Add(row);
            }

            return panel;
        }

        private FrameworkElement BuildPluginCard(PluginInfo plugin)
        {
            var textMain = ResBrush("TextMain", 0x0F, 0x17, 0x2A);
            var textSub = ResBrush("TextSecondary", 0x47, 0x55, 0x69);
            var mute = ResBrush("TextMuted", 0x64, 0x74, 0x8B);
            var line = ResBrush("BorderLight", 0xE2, 0xE8, 0xF0);
            var blue = ResBrush("BrandBlue", 0x00, 0x67, 0xC0);
            var green = ResBrush("SuccessGreen", 0x0F, 0x6B, 0x3F);

            var card = new Border
            {
                Background = ResBrush("CardBg", 0xFF, 0xFF, 0xFF),
                BorderBrush = line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(20, 16, 20, 16),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var mainStack = new StackPanel();

            // 顶部：图标 + 名称/元信息 + 状态与开关
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftPanel = new DockPanel { LastChildFill = true };

            var iconBorder = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = plugin.IsActive ? ResBrush("BrandBlueSoft", 0xED, 0xF5, 0xFC) : ResBrush("SubtleNoteBg", 0xF1, 0xF5, 0xF9),
                BorderBrush = plugin.IsActive ? ResBrush("BrandBlueBorder", 0xB9, 0xD9, 0xF3) : line,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 2, 14, 0),
                VerticalAlignment = System.Windows.VerticalAlignment.Top
            };
            DockPanel.SetDock(iconBorder, System.Windows.Controls.Dock.Left);

            object? iconResource = Application.Current?.TryFindResource(
                plugin.Id == "SnapFind.Plugin.Translation" ? "GeoLanguages" : "GeoPlug");
            iconBorder.Child = new System.Windows.Shapes.Path
            {
                Data = (iconResource as Geometry) ?? Geometry.Empty,
                Stroke = plugin.IsActive ? blue : mute,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 20,
                Height = 20,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            leftPanel.Children.Add(iconBorder);

            var infoStack = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };

            infoStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(plugin.Name) ? plugin.Id : plugin.Name,
                FontWeight = FontWeights.SemiBold,
                FontSize = 14.5,
                Foreground = textMain,
                TextTrimming = System.Windows.TextTrimming.CharacterEllipsis
            });

            string meta = "v" + plugin.Version;
            if (!string.IsNullOrWhiteSpace(plugin.Author))
            {
                meta += " · " + plugin.Author;
            }
            if (!string.IsNullOrWhiteSpace(plugin.TypeName))
            {
                meta += " · " + plugin.TypeName;
            }
            infoStack.Children.Add(new TextBlock
            {
                Text = meta,
                FontSize = 12,
                Foreground = mute,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = System.Windows.TextTrimming.CharacterEllipsis
            });

            leftPanel.Children.Add(infoStack);
            Grid.SetColumn(leftPanel, 0);
            topGrid.Children.Add(leftPanel);

            var actionsPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            var stateText = new TextBlock
            {
                Text = plugin.IsActive ? (Localization.IsEnglish ? "Enabled" : "已启用") : (Localization.IsEnglish ? "Disabled" : "已停用"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Foreground = plugin.IsActive ? green : mute,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            actionsPanel.Children.Add(stateText);

            var switchToggle = new System.Windows.Controls.CheckBox
            {
                IsChecked = plugin.IsActive,
                Style = TryFindResource("FluentSwitchStyle") as Style,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                ToolTip = Localization.TipPluginToggle(plugin.IsActive)
            };

            FrameworkElement? pluginSettingsSection = null;

            // 卡片内所有“随启用状态变化”的元素都就地更新，不重建列表：
            // 重建会让整块列表闪一下，也会打断 FluentSwitchStyle 的 160 ms 滑块位移。
            System.Windows.Controls.Button? footerSettingsBtn = null;

            void ApplyState(bool active)
            {
                iconBorder.Background = active
                    ? ResBrush("BrandBlueSoft", 0xED, 0xF5, 0xFC)
                    : ResBrush("SubtleNoteBg", 0xF1, 0xF5, 0xF9);
                iconBorder.BorderBrush = active
                    ? ResBrush("BrandBlueBorder", 0xB9, 0xD9, 0xF3)
                    : line;
                if (iconBorder.Child is System.Windows.Shapes.Path icon)
                {
                    icon.Stroke = active ? blue : mute;
                }
                stateText.Text = active
                    ? (Localization.IsEnglish ? "Enabled" : "已启用")
                    : (Localization.IsEnglish ? "Disabled" : "已停用");
                stateText.Foreground = active ? green : mute;
                switchToggle.ToolTip = Localization.TipPluginToggle(active);
                if (footerSettingsBtn != null)
                {
                    footerSettingsBtn.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
            }

            switchToggle.Click += (s, ev) =>
            {
                bool active = switchToggle.IsChecked == true;
                try
                {
                    PluginManager.SetPluginActive(plugin.Id, active);
                    EnsurePluginOcrEngineItems();
                    // 插件启停只重注册插件热键，不动 SnapFind 核心热键。
                    try { HostActions.Current?.ReRegisterPluginHotkeys(); } catch { }
                    ApplyState(active);
                    if (pluginSettingsSection != null)
                    {
                        pluginSettingsSection.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    }
                    RefreshPluginsSummary();
                }
                catch (Exception ex)
                {
                    // 激活/停用失败：回滚开关与视觉状态，避免 UI 显示已启用但实际未激活。
                    switchToggle.IsChecked = !active;
                    ApplyState(!active);
                    if (pluginSettingsSection != null)
                    {
                        pluginSettingsSection.Visibility = !active ? Visibility.Visible : Visibility.Collapsed;
                    }
                    ModernDialog.Show(Localization.PluginsToggleFailed, Localization.TitleWarning,
                        MessageBoxButton.OK, MessageBoxImage.Warning, owner: this, details: ex.Message);
                }
            };
            actionsPanel.Children.Add(switchToggle);

            Grid.SetColumn(actionsPanel, 1);
            topGrid.Children.Add(actionsPanel);
            mainStack.Children.Add(topGrid);

            // 描述与能力标签
            if (!string.IsNullOrWhiteSpace(plugin.Description))
            {
                mainStack.Children.Add(new TextBlock
                {
                    Text = plugin.Description,
                    FontSize = 12,
                    Foreground = textSub,
                    Margin = new Thickness(0, 10, 0, 0),
                    TextWrapping = System.Windows.TextWrapping.Wrap,
                    LineHeight = 18
                });
            }

            // 能力接口名（text-transform 等）属于内部术语，不展示给用户；诊断报告里仍可查到。

            // 权限是"用户信任依据"，必须保留：插件与宿主同进程完全信任运行，启用前要让用户看到它会碰什么。
            if (plugin.Permissions != null && plugin.Permissions.Count > 0)
            {
                mainStack.Children.Add(new TextBlock
                {
                    Text = Localization.PluginPermissionsLabel + string.Join(" · ", plugin.Permissions),
                    FontSize = 11.5,
                    Foreground = mute,
                    Margin = new Thickness(0, 6, 0, 0),
                    TextWrapping = System.Windows.TextWrapping.Wrap
                });
            }

            // 多热键：每个声明一行，支持重绑与冲突提示。
            // 插件声明 hotkeysInSettings 时，卡片不再出现任何热键摘要——热键全部收进插件自己的设置弹窗，
            // 卡片只保留「描述 + 权限」两行。
            if (!plugin.HotkeysInSettings && plugin.Hotkeys != null && plugin.Hotkeys.Count > 0)
            {
                mainStack.Children.Add(BuildPluginHotkeysPanel(plugin, textMain, textSub));
            }

            // 插件自定义设置区块：仅当插件没有自带设置弹窗时才内联到卡片正文，
            // 有设置弹窗的插件把入口放到下面操作栏（和「目录 / 删除」并排）。
            try
            {
                FrameworkElement? section = PluginManager.PluginHasSettingsDialog(plugin.Id)
                    ? null
                    : PluginManager.CreateSettingsSection(plugin.Id);
                if (section != null)
                {
                    // 不再套 Expander：插件设置区块本身就是一张紧凑卡片 + 一个「打开设置」按钮，
                    // 外面再套一层"点击展开"的折叠条等于让用户点两次，而且折叠条只有一个箭头时很难看。
                    // 现在直接把插件给的区块放进卡片，入口统一是按钮。
                    section.Margin = new Thickness(0, 12, 0, 0);
                    section.Visibility = plugin.IsActive ? Visibility.Visible : Visibility.Collapsed;
                    pluginSettingsSection = section;
                    mainStack.Children.Add(section);
                }
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", "settings section failed: " + ex.Message); } catch { }
            }

            // 分隔线 + 操作栏：给卡片一个视觉收口，避免按钮"漂"在空白里
            var footerRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            footerRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            footerRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var footerLine = new Border
            {
                Height = 1,
                Background = TryFindResource("BorderSubLight") as System.Windows.Media.Brush ?? line
            };
            Grid.SetRow(footerLine, 0);
            footerRow.Children.Add(footerLine);

            var buttonRow = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(buttonRow, 1);
            footerRow.Children.Add(buttonRow);

            // 「设置」进操作栏：插件自带设置弹窗时，入口和「目录 / 删除」并排，
            // 不再在卡片正文里单独漂一个按钮，也不再有那个点了没反应的「测试」。
            if (!string.IsNullOrEmpty(plugin.Id) && PluginManager.PluginHasSettingsDialog(plugin.Id))
            {
                footerSettingsBtn = new System.Windows.Controls.Button
                {
                    Visibility = plugin.IsActive ? Visibility.Visible : Visibility.Collapsed,
                    Content = Localization.IsEnglish ? "Settings" : "设置",
                    Style = _stylePrimaryButton,
                    Padding = new Thickness(12, 0, 12, 0),
                    Height = 28,
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 8, 0),
                    ToolTip = Localization.IsEnglish ? "Open the plugin's settings" : "打开插件设置"
                };
                footerSettingsBtn.Click += (s, ev) => PluginManager.ShowPluginSettingsDialog(plugin.Id);
                buttonRow.Children.Add(footerSettingsBtn);
            }

            var openFolderBtn = new System.Windows.Controls.Button
            {
                Style = _styleModernButton,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = Localization.TipPluginOpenFolder
            };
            var folderPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
            folderPanel.Children.Add(CreatePluginActionIcon("GeoFolder", textSub));
            folderPanel.Children.Add(new TextBlock
            {
                Text = Localization.IsEnglish ? "Folder" : "目录",
                FontSize = 12,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            });
            openFolderBtn.Content = folderPanel;
            openFolderBtn.Click += (s, ev) =>
            {
                try
                {
                    string target = Directory.Exists(plugin.Location) ? plugin.Location : (Path.GetDirectoryName(plugin.Location) ?? GetPluginsDirectory());
                    if (!Directory.Exists(target)) target = GetPluginsDirectory();
                    Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                }
                catch { }
            };
            buttonRow.Children.Add(openFolderBtn);

            var deleteBtn = new System.Windows.Controls.Button
            {
                Style = _styleDangerButton,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 28,
                ToolTip = Localization.TipPluginDelete
            };
            var delPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
            delPanel.Children.Add(CreatePluginActionIcon("GeoTrash", ResBrush("ThemeDanger", 0xC4, 0x2B, 0x1C)));
            delPanel.Children.Add(new TextBlock
            {
                Text = Localization.BtnDeletePlugin,
                FontSize = 12,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            });
            deleteBtn.Content = delPanel;
            deleteBtn.Click += (s, ev) =>
            {
                string displayName = string.IsNullOrWhiteSpace(plugin.Name) ? plugin.Id : plugin.Name;
                var confirm = ModernDialog.Show(
                    Localization.MsgConfirmDeletePlugin(displayName),
                    Localization.TitleDeletePlugin,
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning,
                    confirmLabel: Localization.BtnDeletePluginConfirm,
                    cancelLabel: Localization.BtnCancel);
                if (confirm == MessageBoxResult.OK)
                {
                    var (ok, msg) = PluginManager.DeletePlugin(plugin.Id);
                    RefreshPluginsList();
                    if (!ok && !string.IsNullOrEmpty(msg))
                    {
                        ModernDialog.Show(msg, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            };
            buttonRow.Children.Add(deleteBtn);

            mainStack.Children.Add(footerRow);
            card.Child = mainStack;
            return card;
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
        internal void BtnOpenReleaseNotes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string markdown = "";
                string tagName = "SnapFind";
                string? url = null;

                if (_releaseInfo != null && !string.IsNullOrWhiteSpace(_releaseInfo.Body))
                {
                    markdown = ExtractLocalizedChangelog(_releaseInfo.Body);
                    tagName = _releaseInfo.TagName;
                    url = _releaseInfo.HtmlUrl;
                }
                else
                {
                    var cached = LastReleaseCache.Load();
                    if (cached != null && !string.IsNullOrWhiteSpace(cached.Body))
                    {
                        markdown = ExtractLocalizedChangelog(cached.Body);
                        tagName = cached.TagName;
                    }
                }

                if (string.IsNullOrWhiteSpace(markdown))
                {
                    markdown = Localization.IsEnglish
                        ? "No release notes yet. Check for updates to load the latest notes."
                        : "暂无更新日志。检查更新后可获取最新版本说明。";
                }

                var win = new ReleaseNotesWindow(tagName, url, markdown, Localization.IsEnglish) { Owner = this };
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.IsEnglish ? "Could not open release notes." : "无法打开更新日志。",
                    Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
            }
        }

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
