using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;



namespace SnapFind

{

    public partial class App : Application, IHostActions

    {

        [DllImport("user32.dll", CharSet = CharSet.Auto)]

        private static extern bool DestroyIcon(IntPtr handle);



        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]

        private static extern bool SetDllDirectory(string lpPathName);



        [DllImport("dwmapi.dll")]

        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);



        [DllImport("user32.dll", SetLastError = true)]

        private static extern IntPtr CreatePopupMenu();



        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]

        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, uint uIDNewItem, string lpNewItem);



        [DllImport("user32.dll", SetLastError = true)]

        private static extern bool DestroyMenu(IntPtr hMenu);



        [DllImport("user32.dll", SetLastError = true)]

        private static extern int TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);



        [DllImport("user32.dll")]

        private static extern bool GetCursorPos(out POINT lpPoint);



        [DllImport("user32.dll")]

        private static extern bool SetForegroundWindow(IntPtr hWnd);



        [DllImport("user32.dll")]

        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);



        [StructLayout(LayoutKind.Sequential)]

        private struct POINT

        {

            public int X;

            public int Y;

        }



        private const uint MF_STRING = 0x00000000;

        private const uint MF_POPUP = 0x00000010;

        private const uint MF_SEPARATOR = 0x00000800;

        private const uint TPM_RETURNCMD = 0x0100;

        private const uint TPM_RIGHTBUTTON = 0x0002;



        private static Mutex? _mutex;
        private static bool _ownsMutex;
        private static int _mutexOwnerThreadId;

        private NotifyIcon? _notifyIcon;

        private Window? _dummyHookWindow;

        private HotkeyHelper? _hotkeyHelper;

        // 最近一次热键注册的显式结果（每个热键独立成败，供诊断使用）。
        private HotkeyRegistrationResult _hotkeyRegistration = HotkeyRegistrationResult.None;

        // 翻译快捷键属于插件热键（9100+ 段），不是 SnapFind 核心热键；
        // 改核心键不会动它。
        private int _translationHotkeySlot;

        private bool TranslationHotkeyRegistered =>
            _translationHotkeySlot != 0 && PluginHotkeyRegistry.IsRegistered(_translationHotkeySlot);

        /// <summary>热键注册结果的一行诊断文本。</summary>
        public static string HotkeyRegistrationDiagnostics
        {
            get
            {
                try { return "Hotkeys: " + HotkeyRegistration.Describe(); }
                catch { return "Hotkeys=n/a"; }
            }
        }

        /// <summary>最近一次热键注册的完整结果（“本次是否请求翻译热键”的唯一权威来源）。</summary>
        public static HotkeyRegistrationResult HotkeyRegistration =>
            (Application.Current as App)?._hotkeyRegistration ?? HotkeyRegistrationResult.None;

        public static (bool Screenshot, bool ControlPanel, bool Translate) HotkeyStatus
        {
            get
            {
                var app = Application.Current as App;
                var helper = app?._hotkeyHelper;
                if (helper == null) return (false, false, false);
                return (helper.ScreenshotHotkeyRegistered, helper.ControlPanelHotkeyRegistered, app!.TranslationHotkeyRegistered);
            }
        }

        private IntPtr _trayIconHandle = IntPtr.Zero;

        /// <summary>当前截图会话状态（诊断与测试可读；没有 App 实例时为 Idle）。</summary>
        public static CaptureSessionState CaptureState =>
            (Application.Current as App)?._captureSession.State ?? CaptureSessionState.Idle;

        /// <summary>单行诊断文本，供关于页“复制详情”使用。</summary>
        public static string CaptureSessionDiagnostics
        {
            get
            {
                try { return (Application.Current as App)?._captureSession.Describe() ?? "CaptureSession=n/a"; }
                catch { return "CaptureSession=n/a"; }
            }
        }

        // 显式状态机：旧 _isCapturing 把「覆盖层打开」和「正在拆除」压成同一个 true，
        // 任何漏置位都会让全局热键永久失效。现在重复/非法迁移会被拒绝并记入诊断。
        private readonly StateMachine<CaptureSessionState> _captureSession = CaptureSessionRules.Create();

        // 插件调用 CaptureAsync / CaptureTableAsync 时的等待句柄（同一时刻只允许一个）。
        private TaskCompletionSource<CaptureResult>? _pluginCaptureTcs;
        private TaskCompletionSource<TableCaptureResult>? _pluginTableCaptureTcs;

        private readonly List<CaptureOverlayWindow> _screenshotWindows = new List<CaptureOverlayWindow>();

        private readonly List<SelectedRegionItem> _multiSessionRegions = new List<SelectedRegionItem>();

        private StagedSnippetsWindow? _multiSessionBarWindow;

        private readonly Stack<RegionActionHistoryItem> _multiSessionUndoStack = new Stack<RegionActionHistoryItem>();



        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);



        [DllImport("user32.dll", SetLastError = true)]

        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);



        // 命令行体检模式需要把结果写回调用方的控制台
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint dwProcessId);

        private const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFF;

        /// <summary>插件体检 CLI：`SnapFind.exe --verify-plugin "&lt;目录&gt;"`，只读检查，结果为退出码 0/1。</summary>
        private static bool TryRunPluginVerify(string[] args)
        {
            if (args.Length < 1 || !string.Equals(args[0], "--verify-plugin", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            try { AttachConsole(ATTACH_PARENT_PROCESS); } catch { }

            string target = args.Length > 1 ? args[1] : Environment.CurrentDirectory;
            string hostVersion = (typeof(App).Assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)?
                .InformationalVersion?.Split('+')[0] ?? "0.0.0";

            int exitCode;
            try
            {
                // AttachConsole 之后重新绑定标准输出，通常的 Console.Out 句柄在 GUI 子系统里可能是空的
                using var writer = new System.IO.StreamWriter(Console.OpenStandardOutput(), Console.OutputEncoding) { AutoFlush = true };
                exitCode = PluginVerifier.Verify(target, writer, hostVersion);
            }
            catch
            {
                exitCode = PluginVerifier.Verify(target, Console.Out, hostVersion);
            }

            Environment.Exit(exitCode);
            return true;
        }



        /// <summary>
        /// OCR 子进程模式：`SnapFind.exe --ocr-worker`，不启托盘、不抢单实例锁，
        /// 从 stdin 逐行读识别请求。用独立进程承接推理峰值，主进程保持 WPF 基线。
        /// </summary>
        private static bool TryRunOcrWorker(string[] args)
        {
            if (args.Length < 1 || !string.Equals(args[0], "--ocr-worker", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // 不要 AttachConsole：worker 靠父进程重定向的 stdin/stdout 通信，
            // 重新 attach 会把这两个句柄指到控制台，导致管道断掉。
            int exitCode = 2;
            try { exitCode = SnapFind.OcrWorker.OcrWorkerRuntime.RunHost(); }
            catch { }

            Environment.Exit(exitCode);
            return true;
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            // 体检模式最先处理：不启动托盘、不抢单实例锁
            if (TryRunPluginVerify(e.Args)) return;

            // OCR 子进程模式同样必须在单实例锁之前退出去
            if (TryRunOcrWorker(e.Args)) return;

            DispatcherUnhandledException += (s, args) =>
            {
                try { DiagLog.Error("Unhandled", args.Exception.Message, args.Exception); DiagLog.Flush(); } catch { }
                args.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                try { var ex = args.ExceptionObject as Exception; DiagLog.Error("Unhandled", ex?.Message ?? "AppDomain", ex); DiagLog.Flush(); } catch { }
            };
            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                try { DiagLog.Error("Unhandled", args.Exception?.Message ?? "Task", args.Exception); DiagLog.Flush(); } catch { }
                args.SetObserved();
            };
            try { DiagLog.MarkStarted(); } catch { }
            _captureSession.Changed += change =>
            {
                try
                {
                    if (change.Accepted) DiagLog.Info("Capture", change.Describe());
                    else DiagLog.Warn("Capture", "Rejected " + change.Describe());
                }
                catch { }
            };
            // Apply System Theme immediately so that all dialogs (including single-instance notice) match system theme

            ApplyTheme();

            // 实时跟随系统主题/强调色变化（Windows 设置里改动即时生效）
            try
            {
                Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) =>
                {
                    if (e.Category == Microsoft.Win32.UserPreferenceCategory.General || e.Category == Microsoft.Win32.UserPreferenceCategory.Color)
                    {
                        try { Dispatcher.BeginInvoke(new Action(() => { try { ThemeService.ApplyTheme(); } catch { } })); } catch { }
                    }
                };
            }
            catch { }

            // 统一动效层：平滑滚动、按压反馈、页面切换等全局行为

            Motion.InstallGlobalBehaviors();



            // 初始化系统高 DPI 上下文为 Per-Monitor V2，避免多屏幕混合缩放时出现乘积级畸变

            try

            {

                SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

            }

            catch { }



            // 优先拦截更新部署模式，以防启动 WPF 和 Mutex 实例冲突

            if (e.Args.Length > 0 && e.Args[0] == "--update-mode")

            {

                RunUpdateDeploymentFlow(e.Args);

                return;

            }



#if USE_RAPID_OCR

            // Set DLL search directory to libs/rapid for RapidOCR native dependencies (onnxruntime, skia)

            try

            {

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                string libsDir = System.IO.Path.Combine(baseDir, "libs", "rapid");

                if (System.IO.Directory.Exists(libsDir))

                {

                    SetDllDirectory(libsDir);

                }

            }

            catch { }

#else

            // Set DLL search directory immediately to resolve native DLL dependencies for PaddleOCR

            try

            {

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                string libsDir = System.IO.Path.Combine(baseDir, "libs", "paddle");

                if (!System.IO.Directory.Exists(libsDir))

                {

                    string c = System.IO.Path.Combine(baseDir, "..", "..", "..", "libs", "paddle");

                    if (System.IO.Directory.Exists(c)) libsDir = System.IO.Path.GetFullPath(c);

                }

                SetDllDirectory(libsDir);

            }

            catch { }

#endif



            // 异步自动清理上一次更新遗留的临时更新器、PowerShell 脚本和临时解压目录

            Task.Run(() =>

            {

                try

                {

                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                    string cacheDir = System.IO.Path.Combine(baseDir, "cache");

                    string updaterExe = System.IO.Path.Combine(cacheDir, "temp_updater.exe");



                    // 等待最多 5 秒，直到 temp_updater.exe 进程完全退出并释放文件锁

                    for (int i = 0; i < 10; i++)

                    {

                        if (!System.IO.File.Exists(updaterExe)) break;

                        try

                        {

                            System.IO.File.Delete(updaterExe);

                            break;

                        }

                        catch

                        {

                            System.Threading.Thread.Sleep(500);

                        }

                    }



                    string scriptPath = System.IO.Path.Combine(cacheDir, "update.ps1");

                    if (System.IO.File.Exists(scriptPath))

                    {

                        try { System.IO.File.Delete(scriptPath); } catch { }

                    }

                    string logPath = System.IO.Path.Combine(cacheDir, "update.log");

                    if (System.IO.File.Exists(logPath))

                    {

                        try { System.IO.File.Delete(logPath); } catch { }

                    }

                    string tempDir = System.IO.Path.Combine(cacheDir, "temp_update");

                    if (System.IO.Directory.Exists(tempDir))

                    {

                        try { System.IO.Directory.Delete(tempDir, true); } catch { }

                    }



                    // 清理更新完成后遗留在 cache 目录下的安装包与便携包

                    if (System.IO.Directory.Exists(cacheDir))

                    {

                        string[] patterns = new[] { "SnapFindSetup_*.exe", "SnapFindPortable_*.7z.exe", "SnapFindPortable_*.zip", "SnapFindUpdate_*.exe" };

                        foreach (string pattern in patterns)

                        {

                            try

                            {

                                foreach (string file in System.IO.Directory.GetFiles(cacheDir, pattern))

                                {

                                    try { System.IO.File.Delete(file); } catch { }

                                }

                            }

                            catch { }

                        }

                    }

                }

                catch { }

            });



            // 1. Single Instance check

            _mutex = new Mutex(true, "SnapFind-SingleInstance-Mutex-Key", out bool isNewInstance);
            _ownsMutex = isNewInstance;
            _mutexOwnerThreadId = Environment.CurrentManagedThreadId;

            if (!isNewInstance)

            {

                ModernDialog.Show(Localization.MsgAlreadyRunning, Localization.TitleInfo, MessageBoxButton.OK, MessageBoxImage.Information);

                Shutdown();

                return;

            }



            // Load Configuration

            ConfigManager.Load();

            // 旧「Paddle 版 / Rapid 版」升级迁移：配置里还写着 PaddleOCR 但新位置没有运行库时回落 RapidOCR，
            // 否则升级后第一次识别会直接弹「PaddleOCR 运行库尚未安装」。必须在任何 OCR 初始化之前执行。

            LegacyOcrMigration.RunOnce();



            // Apply System Theme

            ApplyTheme();



            // Self-heal autostart path if enabled

            if (ConfigManager.Current.StartWithWindows)

            {

                HealAutoStartRegistry();

            }



            // Trim process working set on startup asynchronously after WPF loop starts

            Dispatcher.BeginInvoke(new Action(() =>
            {

                OcrHelper.OptimizeMemory();

            }), System.Windows.Threading.DispatcherPriority.Background);



            // 2. Initialize a dummy hidden window to receive hotkey window messages

            _dummyHookWindow = new Window

            {

                Width = 0,

                Height = 0,

                WindowStyle = WindowStyle.None,

                ShowInTaskbar = false,

                Visibility = Visibility.Hidden

            };

            // Force creation of handle in background silently without showing or flashing it

            var helper = new WindowInteropHelper(_dummyHookWindow);

            helper.EnsureHandle();

            MainWindow = null;



            // 3. Initialize Tray Icon

            InitializeTrayIcon();

            // 旧 Paddle 版升级后询问一次：当前已临时用 RapidOCR，要不要重新下载 PaddleOCR 运行库。
            // 等界面空闲再弹，避免阻塞启动；用户选“先用 RapidOCR”后不再提示。
            if (LegacyOcrMigration.NeedsPaddleRestoreDecision)
            {
                Dispatcher.BeginInvoke(new Action(ShowLegacyPaddleEngineNotice), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }

            Task.Run(() => LegacyOcrMigration.PurgeLegacyRuntime());

            // 基础设施/插件通过这个出口发通知，无需反向引用 App

            AppNotifications.Sink = ShowTrayNotification;

            HostCommandRouting.Current = new AppHostCommands(this);
            HostCommandRouting.Tables = (IHostTableCommands)HostCommandRouting.Current;

            HostActions.Current = this;

            // 统一设置弹窗由 UI 实现、Plugins 调用（避免 Plugins → Ui 的循环引用）。
            PluginSettingsDialogRouting.Show = pluginId => PluginSettingsDialogHost.Show(pluginId);

            RuntimeStatus.HotkeyRegistrationProvider = () => _hotkeyRegistration;

            RuntimeStatus.HotkeyDiagnosticsProvider = () => HotkeyRegistrationDiagnostics;

            RuntimeStatus.CaptureDiagnosticsProvider = () => CaptureSessionDiagnostics;

            RuntimeStatus.StagedStateProvider = () => _multiSessionRegions.Count == 0 ? StagedSnippetsState.Empty : StagedSnippetsState.Staged;



            // 4. Register Global Hotkey

            _hotkeyHelper = new HotkeyHelper();

            RegisterHotkey();



            // 5. Initialize dynamic plugin architecture.

            //    托盘与热键宿主已就绪：插件可以立即注册热键、发通知，而不是“假成功”。

            PluginHotkeyRegistry.Attach(_hotkeyHelper);

            PluginManager.InitializeAll();

            RuntimeStatus.TranslationHotkeyProvider = () => TranslationHotkeyRegistered;

            RegisterTranslationHotkey();

            RaisePluginEvent(PluginEventKind.AppStarted, source: "startup");



            // 6. OCR 预热：默认不做。托盘常驻期间若在启动阶段就拉起 onnxruntime + 模型，
            //    常驻内存会平白多出几十 MB；改为第一次识别时按需加载（OcrHelper 会自动重建引擎）。
            if (ConfigManager.Current.PreloadOcrOnStartup)

            {

                OcrHelper.Warmup();

            }

            ScheduleIdleMemoryTrim();

            ScheduleStartupUpdateCheck();

            // OCR 子进程预热：后台拉起并加载模型，首次截图不用等冷启动；
            // 主进程内存仍维持 WPF 基线。
            if (ConfigManager.Current.OcrWorkerEnabled)
            {
                SnapFind.OcrWorker.OcrWorkerRuntime.Warmup();
            }

            // 插件与托盘初始化全部完成后再整理一次工作集，保证静默启动常驻内存落到最低。
            Dispatcher.BeginInvoke(new Action(() =>
            {
                OcrHelper.OptimizeMemory();
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        }



        private void InitializeTrayIcon()

        {

            try

            {

                _notifyIcon = new NotifyIcon();

                _notifyIcon.Text = Localization.TrayToolTip;




                Icon icon = CreateDynamicTrayIcon();

                _notifyIcon.Icon = icon;

                _notifyIcon.Visible = true;

                DiagLog.Info("Tray", $"icon={(icon == null ? "null" : icon.Width + "x" + icon.Height)} visible={_notifyIcon.Visible} textLen={(Localization.TrayToolTip ?? "").Length}");

            }

            catch (Exception ex)

            {

                DiagLog.Error("Tray", "InitializeTrayIcon failed", ex);

            }



            if (_notifyIcon != null)

            {

                // Handle Right Click for native context menu

                _notifyIcon.MouseUp += (s, e) =>

                {

                    if (e.Button == MouseButtons.Right)

                    {

                        ShowNativeContextMenu();

                    }

                };

                // Double click to trigger screenshot

                _notifyIcon.DoubleClick += (s, e) => StartScreenshot();

            }

        }



        public void UpdateTrayMenuLanguage()

        {

            if (_notifyIcon != null)

            {

                _notifyIcon.Text = Localization.TrayToolTip;

            }

        }

        /// <summary>
        /// 旧「Paddle 版」升级后的一次性提示：告知当前已临时用 RapidOCR，并提供一键重新下载 PaddleOCR 运行库。
        /// 用对话框而不是托盘气泡：引擎/识别结果的变化必须让用户真看到，气泡很容易被忽略，且关掉后没有回退路径。
        /// </summary>
        private void ShowLegacyPaddleEngineNotice()
        {
            try
            {
                if (!LegacyOcrMigration.NeedsPaddleRestoreDecision) return;

                MessageBoxResult result = ModernDialog.Show(
                    Localization.LegacyPaddleNoticeMessage,
                    Localization.LegacyPaddleNoticeTitle,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information,
                    confirmLabel: Localization.BtnDownloadPaddleRuntime,
                    cancelLabel: Localization.BtnUseRapidNow,
                    primaryLast: true);

                if (result == MessageBoxResult.Yes)
                {
                    // 打开设置页的 OCR 页，设置页加载后会自动开始下载；下载成功后恢复 PaddleOCR 偏好。
                    LegacyOcrMigration.RequestPaddleRestore();
                    OpenSettings("ocr");
                }
                else
                {
                    LegacyOcrMigration.DeclinePaddleRestore();
                }
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "legacy paddle notice failed", ex); } catch { }
            }
        }

        /// <summary>宿主提供给插件的非阻塞通知（托盘气泡）。</summary>

        public static void ShowTrayNotification(string title, string message)

        {

            try

            {

                App? app = Current as App;

                app?._notifyIcon?.ShowBalloonTip(4000, string.IsNullOrWhiteSpace(title) ? "SnapFind" : title, message ?? "", ToolTipIcon.Info);

            }

            catch { }

        }



        private void ShowNativeContextMenu()

        {

            IntPtr hMenu = CreatePopupMenu();

            if (hMenu == IntPtr.Zero) return;



            // Add standard items without emojis, completely plain text

            AppendMenu(hMenu, MF_STRING, 1, Localization.TrayMenuScreenshot);

            if (PluginManager.IsTranslationPluginAvailable)

            {

                AppendMenu(hMenu, MF_STRING, 4, Localization.TrayMenuTranslate);

            }



            // 插件自定义命令：子菜单，命令 ID 从 1000 开始（与核心菜单 1–4 隔离）。

            var pluginCommands = PluginManager.GetCommands();

            if (pluginCommands.Count > 0)

            {

                IntPtr pluginMenu = CreatePopupMenu();

                if (pluginMenu != IntPtr.Zero)

                {

                    for (int i = 0; i < pluginCommands.Count; i++)

                    {

                        try

                        {

                            string label = pluginCommands[i].PluginName + " - " + pluginCommands[i].Command.DisplayName;

                            AppendMenu(pluginMenu, MF_STRING, (uint)(1000 + i), label);

                        }

                        catch (Exception ex)

                        {

                            try { DiagLog.Warn("Plugin", "command label failed: " + ex.Message); } catch { }

                        }

                    }

                    AppendMenu(hMenu, MF_POPUP | MF_STRING, (uint)pluginMenu, Localization.TrayMenuExtensions);

                }

            }



            AppendMenu(hMenu, MF_STRING, 5, Localization.TrayMenuCheckUpdate);

            AppendMenu(hMenu, MF_SEPARATOR, 0, string.Empty);

            AppendMenu(hMenu, MF_STRING, 2, Localization.TrayMenuControlPanel);

            AppendMenu(hMenu, MF_STRING, 3, Localization.TrayMenuExit);



            // We need a window handle to own the popup menu and receive commands.

            // We use our _dummyHookWindow handle.

            var hwnd = new System.Windows.Interop.WindowInteropHelper(_dummyHookWindow).Handle;



            // Make sure the dummy window is active so the menu closes when clicking outside

            SetForegroundWindow(hwnd);



            GetCursorPos(out POINT pt);



            // Show the native context menu

            int cmd = TrackPopupMenu(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, 0, hwnd, IntPtr.Zero);



            DestroyMenu(hMenu);



            PostMessage(hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero); // WM_NULL = 0x0000



            // Handle native menu click commands

            switch (cmd)

            {

                case 1:

                    StartScreenshot();

                    break;

                case 2:

                    OpenSettings();

                    break;

                case 3:

                    ExitApp();

                    break;

                case 4:

                    PluginManager.ShowTranslationWindow();

                    break;

                case 5:

                    _ = CheckForUpdatesAsync(openSettingsWhenFound: true);

                    break;

                default:

                    if (cmd >= 1000)

                    {

                        RunPluginCommandFromMenu(cmd - 1000, pluginCommands);

                    }

                    break;

            }

        }



        private void RunPluginCommandFromMenu(int index, IReadOnlyList<PluginManager.PluginCommandEntry> commands)

        {

            if (index < 0 || index >= commands.Count) return;



            PluginManager.PluginCommandEntry entry = commands[index];

            _ = Dispatcher.BeginInvoke(new Action(async () =>

            {

                (bool ok, string error) = await PluginManager.ExecuteCommandAsync(entry.PluginId, entry.CommandId);

                if (!ok)

                {

                    ModernDialog.Show(Localization.MsgPluginCommandFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: error);

                }

            }));

        }



        private Icon CreateDynamicTrayIcon()

        {

            try

            {

                var sri = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));

                if (sri != null)

                {

                    using (System.IO.Stream stream = sri.Stream)

                    {

                        return new Icon(stream);

                    }

                }

            }

            catch { }



            try

            {

                string? exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;

                if (!string.IsNullOrEmpty(exePath) && System.IO.File.Exists(exePath))

                {

                    Icon? icon = Icon.ExtractAssociatedIcon(exePath!);

                    if (icon != null)

                    {

                        return icon;

                    }

                }

            }

            catch { }



            using var bmp = new Bitmap(32, 32);

            using (var g = Graphics.FromImage(bmp))

            {

                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                g.Clear(Color.Transparent);



                // Draw circular background (accent blue)

                using var brush = new SolidBrush(Color.FromArgb(0, 120, 215));

                g.FillEllipse(brush, 2, 2, 28, 28);



                // Draw magnifying glass

                using var pen = new Pen(Color.White, 3);

                g.DrawEllipse(pen, 8, 8, 12, 12);

                g.DrawLine(pen, 17, 17, 24, 24);

            }

            _trayIconHandle = bmp.GetHicon();

            return Icon.FromHandle(_trayIconHandle);

        }



        /// <summary>
        /// 托盘常驻时的定时整理：只在没有推理进行时跑（RequestMemoryTrim 内部会等待并节流），
        /// 把长时间不用的页还给系统，避免任务管理器里的内存数字只升不降。
        /// </summary>
        private void ScheduleIdleMemoryTrim()
        {
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(3)
            };
            timer.Tick += (_, _) =>
            {
                try { OcrHelper.RequestMemoryTrim(0); } catch { }
            };
            timer.Start();
        }

        private void ScheduleStartupUpdateCheck()
        {
            if (!ConfigManager.Current.CheckUpdateOnStartup) return;

            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            timer.Tick += async (_, _) =>
            {
                timer.Stop();
                try
                {
                    await CheckForUpdatesAsync(openSettingsWhenFound: false);
                }
                catch (Exception ex)
                {
                    try { DiagLog.Warn("Update", "startup update check failed: " + ex.Message); } catch { }
                }
                finally
                {
                    OcrHelper.OptimizeMemory();
                }
            };
            timer.Start();
        }

        private async Task CheckForUpdatesAsync(bool openSettingsWhenFound)
        {
            GitHubRelease? release;
            try
            {
                release = await ReleaseCatalog.FetchAsync(
                    ReleaseCatalog.IsInstalledEdition(), CancellationToken.None);
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Update", "update check failed: " + ex.Message); } catch { }
                release = null;
            }

            if (release == null)
            {
                if (openSettingsWhenFound)
                {
                    ShowTrayNotification(Localization.TrayMenuCheckUpdate, Localization.UpdateCheckFailedNotice);
                }
                return;
            }

            _ = LastReleaseCache.SaveAsync(release);

            bool newer = IsNewerThanCurrent(release.TagName);
            bool ignored = !string.IsNullOrWhiteSpace(ConfigManager.Current.IgnoredVersion)
                && string.Equals(
                    ConfigManager.Current.IgnoredVersion.TrimStart('v', 'V'),
                    release.TagName.TrimStart('v', 'V'),
                    StringComparison.OrdinalIgnoreCase);

            if (openSettingsWhenFound)
            {
                ShowUpdateInSettings(release);
                return;
            }

            if (newer && !ignored && !string.IsNullOrWhiteSpace(release.Sha256SumsUrl))
            {
                ShowTrayNotification(Localization.TrayMenuCheckUpdate, Localization.UpdateAvailableNotice(release.TagName));
            }
        }

        private static bool IsNewerThanCurrent(string tagName)
        {
            Version current = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            string clean = (tagName ?? "").TrimStart('v', 'V');
            return Version.TryParse(clean, out Version? latest) && latest > current;
        }

        private void ShowUpdateInSettings(GitHubRelease release)
        {
            foreach (Window win in Current.Windows)
            {
                if (win is SettingsWindow active)
                {
                    active.SetReleaseInfo(release);
                    active.SelectTab("about");
                    active.Activate();
                    return;
                }
            }

            var settingsWin = new SettingsWindow("updates", release);
            settingsWin.ClipboardService = AppServices.Clipboard;
            settingsWin.Show();
            settingsWin.Activate();
        }

        private void RegisterHotkey()

        {

            if (_dummyHookWindow == null || _hotkeyHelper == null) return;



            string mods = ConfigManager.Current.HotkeyModifiers;

            string key = ConfigManager.Current.HotkeyKey;



            string cpMods = ConfigManager.Current.ControlPanelHotkeyModifiers;

            string cpKey = ConfigManager.Current.ControlPanelHotkeyKey;



            HotkeyRegistrationResult result = _hotkeyHelper.Register(_dummyHookWindow,

                mods, key, StartScreenshot,

                cpMods, cpKey, ToggleSettings);

            _hotkeyRegistration = result;

            if (!result.CoreRegistered)

            {

                ModernDialog.Show(Localization.MsgHotkeyRegisterFailed(mods, key, cpMods, cpKey), Localization.TitleHotkeyConflict, MessageBoxButton.OK, MessageBoxImage.Warning);

            }

        }

        /// <summary>只重注册插件热键（翻译插件等），不碰 SnapFind 核心热键。</summary>
        public void ReRegisterPluginHotkeys()
        {
            RegisterTranslationHotkey();
        }

        /// <summary>
        /// 仅重绑热键槽位：按持久化配置重新挂 Win32 全局热键，
        /// 不调用插件 Activate/Initialize，不触发插件弹窗等 UI 副作用。
        /// 保存插件热键后只走这条路径（见 <see cref="ReRegisterPluginHotkeys"/> 的完整重注册路径）。
        /// </summary>
        public void ReRegisterHotkeysOnly()
        {
            // 纯槽位重绑：RegisterTranslationHotkey 内部只按持久化配置挂 Win32 热键，
            // 不调用插件 Activate/Initialize，也不创建/打开任何插件窗口。
            RegisterTranslationHotkey();
        }

        /// <summary>翻译插件的快捷键属于插件热键，独立于核心键管理。</summary>
        private void RegisterTranslationHotkey()
        {
            if (_translationHotkeySlot != 0)
            {
                PluginHotkeyRegistry.Unregister(_translationHotkeySlot);
                _translationHotkeySlot = 0;
            }

            if (!PluginManager.IsTranslationPluginAvailable) return;
            if (PluginManager.HasRegisteredHostHotkey("SnapFind.Plugin.Translation", "open-translator")) return;

            string modifiers = ConfigManager.Current.TranslateHotkeyModifiers ?? "";
            string key = ConfigManager.Current.TranslateHotkeyKey ?? "";
            if (string.IsNullOrWhiteSpace(key)) return;

            string spec = string.IsNullOrWhiteSpace(modifiers) ? key : modifiers + "," + key;
            if (PluginHotkeyRegistry.TryRegister(spec, () => PluginManager.ShowTranslationWindow(), out int slot, out string error))
            {
                _translationHotkeySlot = slot;
            }
            else
            {
                try { DiagLog.Warn("Hotkey", "translation plugin hotkey not registered: " + error); } catch { }
            }
        }



        public void ReRegisterHotkey()

        {

            _hotkeyHelper?.Unregister();

            RegisterHotkey();

        }



        private string GetScreenshotHotkeyDisplay()

        {

            string key = ConfigManager.Current.HotkeyKey ?? "";

            if (string.IsNullOrWhiteSpace(key)) return Localization.NoHotkey;

            string mods = (ConfigManager.Current.HotkeyModifiers ?? "").Replace(",", "+");

            return string.IsNullOrEmpty(mods) ? key : $"{mods}+{key}";

        }



        private void ClearMultiSession()

        {

            foreach (var item in _multiSessionRegions)

            {

                item.Bitmap?.Dispose();

            }

            _multiSessionRegions.Clear();

            foreach (var history in _multiSessionUndoStack)

            {

                if (history.ActionType == RegionActionType.Delete)

                {

                    history.Item?.Bitmap?.Dispose();

                }

            }

            _multiSessionUndoStack.Clear();

        }



        private async void ProcessMultiRegionsAndOpenEditWindow(List<SelectedRegionItem> regions)
        {
            if (regions == null || regions.Count == 0) return;

            var tableTcs = _pluginTableCaptureTcs;
            _pluginTableCaptureTcs = null;
            if (tableTcs != null)
            {
                await CompleteTableCaptureForRegionsAsync(regions, tableTcs);
                return;
            }

            var textList = new List<string>();
            Rect boundingUnion = regions[0].AbsoluteRect;

            foreach (var region in regions)
            {
                boundingUnion.Union(region.AbsoluteRect);
                string text = await OcrHelper.RecognizeTextAsync(region.Bitmap);
                region.Bitmap.Dispose();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    textList.Add(text.Trim());
                }
            }

            string mergedText = string.Join("\n", textList);
            mergedText = await PluginManager.ApplyTextTransformsAsync(mergedText, "multi");

            RaisePluginEvent(PluginEventKind.OcrCompleted, mergedText, "multi");

            var pluginTcs = _pluginCaptureTcs;

            _pluginCaptureTcs = null;

            if (pluginTcs != null)

            {

                pluginTcs.TrySetResult(new CaptureResult { Text = mergedText });

                return;

            }



            if (ConfigManager.Current.AutoCopyToClipboard && ConfigManager.Current.DoNotOpenEditWindow)

            {

                if (SetClipboardTextSafely(mergedText))

                {

                    RaisePluginEvent(PluginEventKind.TextCopied, mergedText, "multi");

                }

                return;

            }



            // Spawn edit window

            var editWin = new ResultWindow(mergedText, boundingUnion);

            editWin.Show();

            editWin.Activate();

            RaisePluginEvent(PluginEventKind.ResultWindowOpened, mergedText, "multi");

        }



        private bool SetClipboardTextSafely(string text)

        {

            return ClipboardHelper.SetText(text);

        }



        /// <summary>广播插件事件；fire-and-forget，单个插件超时/异常不会影响主流程。</summary>

        private static void RaisePluginEvent(PluginEventKind kind, string? text = null, string? source = null, int? count = null)

        {

            try

            {

                _ = PluginManager.RaiseEventAsync(new PluginEvent

                {

                    Kind = kind,

                    Text = text,

                    Source = source,

                    Count = count

                });

            }

            catch { }

        }



        private void StartScreenshot()

        {

            OcrHelper.Warmup();



            if (!CaptureSessionRules.CanStart(_captureSession.State)) return;

            if (!_captureSession.TryTransition(CaptureSessionState.Capturing, "start")) return;

            RaisePluginEvent(PluginEventKind.CaptureStarted, source: "hotkey");



            // Immediately hide and close floating session bar if active to avoid capturing lingering DWM frames

            if (_multiSessionBarWindow != null)

            {

                _multiSessionBarWindow.Hide();

                _multiSessionBarWindow.Close();

                _multiSessionBarWindow = null;

            }



            _screenshotWindows.Clear();



            try

            {

                var screens = Screen.AllScreens;

                foreach (var screen in screens)

                {

                    var screenWin = new CaptureOverlayWindow(screen, _multiSessionRegions.Count);

                    _screenshotWindows.Add(screenWin);



                    screenWin.OnScreenshotCompleted += async (bitmap, rect) =>

                    {

                        // Immediately close all screens to restore normal desktop view

                        CloseAllScreenshotWindows();

                        ClearMultiSession();

                        RaisePluginEvent(PluginEventKind.CaptureCompleted, count: 1);



                        // Run OCR in background（同时拿到块坐标：表格插件需要）
                        var tableTcs = _pluginTableCaptureTcs;
                        _pluginTableCaptureTcs = null;
                        if (tableTcs != null)
                        {
                            try
                            {
                                TableRegionResult regionResult = await RecognizeTableRegionAsync(bitmap);
                                RaisePluginEvent(PluginEventKind.OcrCompleted, regionResult.Text, "single");
                                tableTcs.TrySetResult(BuildSingleTableCaptureResult(regionResult));
                            }
                            catch (Exception ex)
                            {
                                tableTcs.TrySetException(ex);
                            }
                            finally
                            {
                                bitmap.Dispose();
                            }
                            return;
                        }

                        OcrRecognition recognition = await OcrHelper
                            .RecognizeWithBlocksAsync(bitmap, forceBuiltIn: false);

                        string text = recognition.Text;

                        // 插件文本变换：单插件异常/超时会被隔离，不阻断结果交付。
                        text = await PluginManager.ApplyTextTransformsAsync(text, "single");

                        RaisePluginEvent(PluginEventKind.OcrCompleted, text, "single");

                        var pluginTcs = _pluginCaptureTcs;

                        _pluginCaptureTcs = null;

                        if (pluginTcs != null)

                        {

                            byte[]? png = null;

                            using (var stream = new MemoryStream())

                            {

                                bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);

                                png = stream.ToArray();

                            }

                            pluginTcs.TrySetResult(new CaptureResult { Text = text, PngImage = png });

                            bitmap.Dispose();

                            return;

                        }

                        bitmap.Dispose(); // Memory-only, release immediately



                        if (ConfigManager.Current.AutoCopyToClipboard && ConfigManager.Current.DoNotOpenEditWindow)

                        {

                            if (SetClipboardTextSafely(text))

                            {

                                RaisePluginEvent(PluginEventKind.TextCopied, text, "single");

                            }

                            OcrHelper.OptimizeMemory();

                            return;

                        }



                        // Spawn edit window

                        var editWin = new ResultWindow(text, rect);

                        editWin.Show();

                        editWin.Activate();

                        RaisePluginEvent(PluginEventKind.ResultWindowOpened, text, "single");

                    };



                    screenWin.OnMultiScreenshotCompleted += (regions) =>

                    {

                        // Immediately close all screens to restore normal desktop view

                        CloseAllScreenshotWindows();

                        _multiSessionBarWindow?.Close();

                        _multiSessionBarWindow = null;



                        var allRegions = new List<SelectedRegionItem>(_multiSessionRegions);

                        if (regions != null && regions.Count > 0)

                        {

                            allRegions.AddRange(regions);

                        }



                        _multiSessionRegions.Clear();

                        foreach (var history in _multiSessionUndoStack)

                        {

                            if (history.ActionType == RegionActionType.Delete)

                            {

                                history.Item?.Bitmap?.Dispose();

                            }

                        }

                        _multiSessionUndoStack.Clear();

                        RaisePluginEvent(PluginEventKind.CaptureCompleted, count: allRegions.Count);



                        ProcessMultiRegionsAndOpenEditWindow(allRegions);

                    };



                    screenWin.OnSwitchWindowRequested += (regions, openDrawer) =>

                    {

                        CompletePluginCaptureAsCanceled();

                        // Close screenshot overlay to let user interact with other windows

                        CloseAllScreenshotWindows();



                        if (regions != null && regions.Count > 0)

                        {

                            _multiSessionRegions.AddRange(regions);

                        }



                        if (_multiSessionRegions.Count > 0)

                        {

                            ShowMultiSessionBarWindow(openDrawer);

                        }

                        else

                        {

                            ClearMultiSession();

                        }

                    };



                    screenWin.OnCancelRequested += () =>

                    {

                        CompletePluginCaptureAsCanceled();

                        CloseAllScreenshotWindows();

                        if (_multiSessionRegions.Count > 0)

                        {

                            ShowMultiSessionBarWindow(openDrawer: false);

                        }

                        else

                        {

                            ClearMultiSession();

                            OcrHelper.OptimizeMemory();

                        }

                    };



                    screenWin.Closed += (s, e) =>

                    {

                        // Clean up tracking when windows close

                        // If any screenshot window is closed without completing capture,

                        // ensure all other screens are also closed to avoid lingering overlays.

                        if (_captureSession.Is(CaptureSessionState.Capturing))

                        {

                            CompletePluginCaptureAsCanceled();

                            CloseAllScreenshotWindows();

                            if (_multiSessionRegions.Count > 0)

                            {

                                ShowMultiSessionBarWindow(openDrawer: false);

                            }

                            else

                            {

                                ClearMultiSession();

                            }

                        }

                    };

                }



                // Show every monitor overlay first, then activate only the monitor under the cursor.
                // Activating every overlay in sequence causes focus races when Settings is in front.
                foreach (var win in _screenshotWindows)
                {
                    win.Show();
                }

                var cursorScreen = Screen.FromPoint(System.Windows.Forms.Cursor.Position);
                var activeWindow = _screenshotWindows.FirstOrDefault(win => win.MatchesScreen(cursorScreen))
                    ?? _screenshotWindows.FirstOrDefault();
                activeWindow?.ActivateForCapture();

            }

            catch (Exception ex)

            {

                _pluginCaptureTcs?.TrySetException(ex);

                _pluginCaptureTcs = null;

                _pluginTableCaptureTcs?.TrySetException(ex);

                _pluginTableCaptureTcs = null;

                CloseAllScreenshotWindows();

                ClearMultiSession();

                ModernDialog.Show(Localization.MsgScreenshotFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);

            }

        }



        private void ShowMultiSessionBarWindow(bool openDrawer = false)

        {

            _multiSessionBarWindow?.Close();

            _multiSessionBarWindow = new StagedSnippetsWindow(_multiSessionRegions, GetScreenshotHotkeyDisplay(), _multiSessionUndoStack.Count > 0, openDrawer);



            _multiSessionBarWindow.OnContinueRequested += () =>

            {

                _multiSessionBarWindow?.Close();

                _multiSessionBarWindow = null;

                StartScreenshot();

            };



            _multiSessionBarWindow.OnReorderRequested += (fromIndex, toIndex) =>

            {

                if (fromIndex >= 0 && fromIndex < _multiSessionRegions.Count && toIndex >= 0 && toIndex < _multiSessionRegions.Count && fromIndex != toIndex)

                {

                    var item = _multiSessionRegions[fromIndex];

                    _multiSessionRegions.RemoveAt(fromIndex);

                    _multiSessionRegions.Insert(toIndex, item);



                    _multiSessionUndoStack.Push(new RegionActionHistoryItem

                    {

                        ActionType = RegionActionType.Reorder,

                        FromIndex = fromIndex,

                        ToIndex = toIndex

                    });



                    _multiSessionBarWindow.RefreshStagedList(_multiSessionRegions, _multiSessionUndoStack.Count > 0);

                }

            };



            _multiSessionBarWindow.OnDeleteRegionRequested += (index) =>

            {

                if (index >= 0 && index < _multiSessionRegions.Count)

                {

                    var item = _multiSessionRegions[index];

                    _multiSessionRegions.RemoveAt(index);



                    _multiSessionUndoStack.Push(new RegionActionHistoryItem

                    {

                        ActionType = RegionActionType.Delete,

                        Item = item,

                        TargetIndex = index

                    });



                    if (_multiSessionRegions.Count == 0)

                    {

                        _multiSessionBarWindow?.Close();

                        _multiSessionBarWindow = null;

                        ClearMultiSession();

                    }

                    else

                    {

                        _multiSessionBarWindow.RefreshStagedList(_multiSessionRegions, _multiSessionUndoStack.Count > 0);

                    }

                }

            };



            _multiSessionBarWindow.OnUndoRequested += () =>

            {

                if (_multiSessionUndoStack.Count > 0)

                {

                    var history = _multiSessionUndoStack.Pop();

                    if (history.ActionType == RegionActionType.Delete && history.Item != null)

                    {

                        int insertIdx = Math.Min(history.TargetIndex, _multiSessionRegions.Count);

                        _multiSessionRegions.Insert(insertIdx, history.Item);

                    }

                    else if (history.ActionType == RegionActionType.Reorder)

                    {

                        if (history.ToIndex >= 0 && history.ToIndex < _multiSessionRegions.Count)

                        {

                            var item = _multiSessionRegions[history.ToIndex];

                            _multiSessionRegions.RemoveAt(history.ToIndex);

                            int restoreIdx = Math.Min(history.FromIndex, _multiSessionRegions.Count);

                            _multiSessionRegions.Insert(restoreIdx, item);

                        }

                    }



                    _multiSessionBarWindow?.RefreshStagedList(_multiSessionRegions, _multiSessionUndoStack.Count > 0);

                }

            };



            _multiSessionBarWindow.OnCompleteRequested += () =>

            {

                _multiSessionBarWindow?.Close();

                _multiSessionBarWindow = null;



                var all = new List<SelectedRegionItem>(_multiSessionRegions);

                _multiSessionRegions.Clear();

                foreach (var history in _multiSessionUndoStack)

                {

                    if (history.ActionType == RegionActionType.Delete)

                    {

                        history.Item?.Bitmap?.Dispose();

                    }

                }

                _multiSessionUndoStack.Clear();



                ProcessMultiRegionsAndOpenEditWindow(all);

            };



            _multiSessionBarWindow.OnCopyRequested += async () =>

            {

                if (_multiSessionRegions.Count == 0) return false;

                try

                {

                    var snapshot = _multiSessionRegions.ToList();

                    var textList = new List<string>();

                    foreach (var region in snapshot)

                    {

                        string text = await OcrHelper.RecognizeTextAsync(region.Bitmap);

                        if (!string.IsNullOrWhiteSpace(text))

                        {

                            textList.Add(text.Trim());

                        }

                    }

                    string mergedText = string.Join("\n", textList);

                    if (string.IsNullOrEmpty(mergedText)) return false;

                    mergedText = await PluginManager.ApplyTextTransformsAsync(mergedText, "clipboard");

                    if (string.IsNullOrWhiteSpace(mergedText)) return false;

                    // 剪贴板写入有明确的成败，把它回传给暂存条，不再无条件显示“已复制”。

                    bool copied = ClipboardHelper.SetText(mergedText);

                    if (copied)

                    {

                        RaisePluginEvent(PluginEventKind.TextCopied, mergedText, "clipboard");

                    }

                    return copied;

                }

                catch (Exception ex)

                {

                    try { DiagLog.Error("Capture", "multi-session copy failed", ex); } catch { }

                    return false;

                }

                finally

                {

                    OcrHelper.OptimizeMemory();

                }

            };

            _multiSessionBarWindow.OnExportRequested += async (key) =>

            {

                var parts = key.Split('|');

                if (parts.Length != 2) return false;



                var texts = new List<string>();

                foreach (var region in _multiSessionRegions.ToList())

                {

                    string text = await OcrHelper.RecognizeTextAsync(region.Bitmap);

                    if (!string.IsNullOrWhiteSpace(text)) texts.Add(text.Trim());

                }



                var result = await PluginManager.ExecuteExportAsync(parts[0], parts[1], texts, _multiSessionBarWindow);

                return result.Ok;

            };



            _multiSessionBarWindow.OnClearRequested += () =>

            {

                _multiSessionBarWindow?.Close();

                _multiSessionBarWindow = null;

                ClearMultiSession();

            };



            _multiSessionBarWindow.OnCancelRequested += () =>

            {

                _multiSessionBarWindow?.Close();

                _multiSessionBarWindow = null;

                ClearMultiSession();

            };



            _multiSessionBarWindow.Show();

        }

        private void CloseAllScreenshotWindows()

        {

            var windowsToClose = _screenshotWindows.ToList();

            _screenshotWindows.Clear();

            // 先置 Closing 再 Close()：Closed 回调看到的是 Closing，不会重复触发收尾分支。
            if (_captureSession.Is(CaptureSessionState.Capturing))

            {

                _captureSession.TryTransition(CaptureSessionState.Closing, "close-all");

            }



            try

            {

                foreach (var win in windowsToClose)

                {

                    try

                    {

                        win.ReleaseVisualResources();

                        win.Close();

                    }

                    catch { }

                }

            }

            finally

            {

                OcrHelper.OptimizeMemory();

                if (!_captureSession.Is(CaptureSessionState.Idle))

                {

                    _captureSession.TryTransition(CaptureSessionState.Idle, "close-all-done");

                }

            }

        }



        internal void OpenSettings(string tab = "settings")

        {

            foreach (Window win in Current.Windows)

            {

                if (win is SettingsWindow activeWin)

                {

                    activeWin.SelectTab(tab);

                    activeWin.Activate();

                    return;

                }

            }



            var settingsWin = new SettingsWindow(tab);

            settingsWin.ClipboardService = AppServices.Clipboard;

            settingsWin.Show();

        }

        private void CompletePluginCaptureAsCanceled()
        {
            var tcs = _pluginCaptureTcs;
            _pluginCaptureTcs = null;
            tcs?.TrySetResult(new CaptureResult { Canceled = true });

            var tableTcs = _pluginTableCaptureTcs;
            _pluginTableCaptureTcs = null;
            tableTcs?.TrySetResult(new TableCaptureResult { Canceled = true });
        }

        /// <summary>插件截图同一时刻只允许一个（普通截图与表格截图共用这个闸门）。</summary>
        private bool IsPluginCaptureBusy => _pluginCaptureTcs != null || _pluginTableCaptureTcs != null;

        private static byte[] EncodeBitmapAsPng(System.Drawing.Bitmap bitmap)
        {
            using var stream = new MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return stream.ToArray();
        }

        private static async Task<TableRegionResult> RecognizeTableRegionAsync(System.Drawing.Bitmap bitmap)
        {
            OcrRecognition recognition = await OcrHelper.RecognizeWithBlocksAsync(bitmap, forceBuiltIn: true);
            return new TableRegionResult
            {
                Text = recognition.Text,
                PngImage = EncodeBitmapAsPng(bitmap),
                Blocks = ToContractBlocks(recognition.Blocks),
                BlocksAvailable = recognition.BlocksAvailable
            };
        }

        private static TableCaptureResult BuildSingleTableCaptureResult(TableRegionResult region) => new()
        {
            Text = region.Text,
            PngImage = region.PngImage,
            Blocks = region.Blocks,
            BlocksAvailable = region.BlocksAvailable
        };

        private async Task CompleteTableCaptureForRegionsAsync(
            List<SelectedRegionItem> regions,
            TaskCompletionSource<TableCaptureResult> tableTcs)
        {
            var regionResults = new List<TableRegionResult>(regions.Count);
            try
            {
                foreach (var region in regions)
                {
                    try
                    {
                        regionResults.Add(await RecognizeTableRegionAsync(region.Bitmap));
                    }
                    finally
                    {
                        region.Bitmap.Dispose();
                    }
                }

                if (regionResults.Count == 1)
                {
                    TableRegionResult single = regionResults[0];
                    RaisePluginEvent(PluginEventKind.OcrCompleted, single.Text, "single");
                    tableTcs.TrySetResult(BuildSingleTableCaptureResult(single));
                    return;
                }

                TableCaptureResult result = BuildMultiTableCaptureResult(regionResults);
                RaisePluginEvent(PluginEventKind.OcrCompleted, result.Text, "multi");
                tableTcs.TrySetResult(result);
            }
            catch (Exception ex)
            {
                tableTcs.TrySetException(ex);
            }
        }

        internal static TableCaptureResult BuildMultiTableCaptureResult(IReadOnlyList<TableRegionResult> regions)
        {
            if (regions == null || regions.Count == 0)
            {
                return new TableCaptureResult();
            }

            string mergedText = string.Join("\n", regions
                .Select(r => r.Text.Trim())
                .Where(t => !string.IsNullOrWhiteSpace(t)));

            return new TableCaptureResult
            {
                Text = mergedText,
                BlocksAvailable = regions.Any(r => r.BlocksAvailable),
                Regions = regions
            };
        }
        internal static IReadOnlyList<OcrTextBlock> ToContractBlocks(IReadOnlyList<OcrRecognizedBlock> blocks)
        {
            if (blocks == null || blocks.Count == 0) return Array.Empty<OcrTextBlock>();

            var result = new List<OcrTextBlock>(blocks.Count);
            foreach (OcrRecognizedBlock item in blocks)
            {
                OcrBlockInfo block = item.Block;
                result.Add(new OcrTextBlock
                {
                    Text = block.Text,
                    X = block.X,
                    Y = block.Y,
                    Width = block.Width,
                    Height = block.Height,
                    Confidence = item.Score
                });
            }
            return result;
        }

        /// <summary>供插件调用：唤起宿主截图，返回识别文本与 PNG。</summary>
        public Task<CaptureResult> CaptureForPluginAsync(CancellationToken cancellationToken = default)
        {
            return Dispatcher.InvokeAsync(() =>
            {
                if (IsPluginCaptureBusy)
                {
                    return Task.FromException<CaptureResult>(new InvalidOperationException("A plugin capture is already in progress."));
                }
                if (!CaptureSessionRules.CanStart(_captureSession.State))
                {
                    return Task.FromException<CaptureResult>(new InvalidOperationException("A capture is already in progress."));
                }

                var tcs = new TaskCompletionSource<CaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pluginCaptureTcs = tcs;

                if (cancellationToken.CanBeCanceled)
                {
                    cancellationToken.Register(() =>
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!ReferenceEquals(_pluginCaptureTcs, tcs)) return;
                            _pluginCaptureTcs = null;
                            CloseAllScreenshotWindows();
                            tcs.TrySetCanceled(cancellationToken);
                        }));
                    });
                }

                StartScreenshot();
                return tcs.Task;
            }).Task.Unwrap();
        }

        /// <summary>
        /// 供表格插件调用：唤起宿主截图，强制走内置 OCR，返回原始 PNG 与文本块坐标。
        /// 不应用 ITextTransform，保证 Text 与 Blocks 来自同一次识别。
        /// </summary>
        public Task<TableCaptureResult> CaptureForPluginTableAsync(CancellationToken cancellationToken = default)
        {
            return Dispatcher.InvokeAsync(() =>
            {
                if (IsPluginCaptureBusy)
                {
                    return Task.FromException<TableCaptureResult>(new InvalidOperationException("A plugin capture is already in progress."));
                }
                if (!CaptureSessionRules.CanStart(_captureSession.State))
                {
                    return Task.FromException<TableCaptureResult>(new InvalidOperationException("A capture is already in progress."));
                }

                var tcs = new TaskCompletionSource<TableCaptureResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pluginTableCaptureTcs = tcs;

                if (cancellationToken.CanBeCanceled)
                {
                    cancellationToken.Register(() =>
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!ReferenceEquals(_pluginTableCaptureTcs, tcs)) return;
                            _pluginTableCaptureTcs = null;
                            CloseAllScreenshotWindows();
                            tcs.TrySetCanceled(cancellationToken);
                        }));
                    });
                }

                StartScreenshot();
                return tcs.Task;
            }).Task.Unwrap();
        }

        /// <summary>供插件调用：读取暂存抽屉中各片段的识别文本。</summary>
        public async Task<IReadOnlyList<string>> GetStagedTextsAsync()
        {
            var snapshot = _multiSessionRegions.Select(r => r.Bitmap).ToList();
            var texts = new List<string>();
            foreach (var bitmap in snapshot)
            {
                string text = await OcrHelper.RecognizeTextAsync(bitmap);
                if (!string.IsNullOrWhiteSpace(text)) texts.Add(text.Trim());
            }
            return texts;
        }



        private void ToggleSettings()

        {

            foreach (Window win in Current.Windows)

            {

                if (win is SettingsWindow activeWin)

                {

                    if (!activeWin.IsVisible)
                    {
                        activeWin.Show();
                        activeWin.Activate();
                    }
                    else if (activeWin.WindowState == WindowState.Minimized)
                    {
                        activeWin.WindowState = WindowState.Normal;
                        activeWin.Activate();
                    }
                    else
                    {
                        activeWin.Close();
                    }

                    return;

                }

            }



            var settingsWin = new SettingsWindow("settings");

            settingsWin.ClipboardService = AppServices.Clipboard;

            settingsWin.Show();

            settingsWin.Activate();

        }



        public void OpenAbout()

        {

            foreach (Window win in Current.Windows)

            {

                if (win is SettingsWindow activeWin)

                {

                    activeWin.SelectTab("about");

                    activeWin.Activate();

                    return;

                }

            }



            var settingsWin = new SettingsWindow("about");

            settingsWin.ClipboardService = AppServices.Clipboard;

            settingsWin.Show();

        }



        public void OpenNotifications(GitHubRelease? releaseInfo = null)

        {

            foreach (Window win in Current.Windows)

            {

                if (win is SettingsWindow activeWin)

                {

                    if (releaseInfo != null)

                    {

                        activeWin.SetReleaseInfo(releaseInfo);

                    }

                    activeWin.SelectTab("notifications");

                    activeWin.Activate();

                    return;

                }

            }



            var settingsWin = new SettingsWindow("notifications", releaseInfo);

            settingsWin.ClipboardService = AppServices.Clipboard;

            settingsWin.Show();

        }



        private void ExitApp()

        {

            Shutdown();

        }



        protected override void OnExit(ExitEventArgs e)
        {
            try { DiagLog.Info("Lifecycle", "Exit"); DiagLog.Flush(); } catch { }
            // Dispose OCR Engine
            OcrHelper.Dispose();



            // Unregister hotkey

            _hotkeyHelper?.Dispose();



            // Dispose Tray Icon

            if (_notifyIcon != null)

            {

                _notifyIcon.Visible = false;

                _notifyIcon.Dispose();

            }



            // Free Icon handle

            if (_trayIconHandle != IntPtr.Zero)

            {

                DestroyIcon(_trayIconHandle);

                _trayIconHandle = IntPtr.Zero;

            }



            // Close dummy window

            _dummyHookWindow?.Close();



            // Release Mutex
            try { SnapFind.OcrWorker.OcrWorkerRuntime.Shutdown(); } catch { }

            ReleaseSingleInstanceMutex();



            base.OnExit(e);

        }



        /// <summary>
        /// 释放单实例 Mutex。Mutex 有线程归属：非持有线程调用 ReleaseMutex 会抛
        /// ApplicationException（启动第二个实例时会走到这条路径），所以只在本进程
        /// 真正持有、且是创建它的线程时才释放；其余情况直接跳过，进程退出后由系统回收。
        /// </summary>
        private static void ReleaseSingleInstanceMutex()
        {
            if (_mutex == null) return;

            try
            {
                if (_ownsMutex && Environment.CurrentManagedThreadId == _mutexOwnerThreadId)
                {
                    _mutex.ReleaseMutex();
                }
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Lifecycle", "release single-instance mutex failed: " + ex.Message); } catch { }
            }
            finally
            {
                _ownsMutex = false;
                try { _mutex.Dispose(); } catch { }
                _mutex = null;
            }
        }

        public static bool IsWindowsDarkMode() => ThemeService.IsWindowsDarkMode();

        public static void ApplyTheme(bool? isDarkOverride = null) => ThemeService.ApplyTheme(isDarkOverride);

        private static void HealAutoStartRegistry()

        {

            try

            {

                string? exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;

                if (string.IsNullOrEmpty(exePath)) return;



                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);

                if (key != null)

                {

                    // Auto-heal path in registry in case the app was moved or renamed

                    key.SetValue("SnapFind", $"\"{exePath}\"");

                }

            }

            catch { }

        }



        private void RunUpdateDeploymentFlow(string[] args)

        {

            int pid = 0;

            string packagePath = "";

            string destDir = "";



            for (int i = 1; i < args.Length; i++)

            {

                if (args[i] == "--pid" && i + 1 < args.Length) pid = int.Parse(args[++i]);

                else if ((args[i] == "--package" || args[i] == "--zip") && i + 1 < args.Length) packagePath = args[++i];

                else if (args[i] == "--dest" && i + 1 < args.Length) destDir = args[++i];

            }



            try

            {

                if (pid > 0)

                {

                    try

                    {

                        var process = System.Diagnostics.Process.GetProcessById(pid);

                        process.WaitForExit(10000);

                    }

                    catch { }

                }



                string tempExtractDir = Path.Combine(destDir, "cache", "temp_update");

                if (Directory.Exists(tempExtractDir))

                {

                    Directory.Delete(tempExtractDir, true);

                }

                Directory.CreateDirectory(tempExtractDir);



                if (packagePath.EndsWith(".7z.exe", StringComparison.OrdinalIgnoreCase))

                {

                    var psi = new System.Diagnostics.ProcessStartInfo(packagePath)

                    {

                        Arguments = $"-o\"{tempExtractDir}\" -y",

                        CreateNoWindow = true,

                        UseShellExecute = false

                    };

                    var extractProcess = System.Diagnostics.Process.Start(psi);

                    if (extractProcess == null)
                        throw new InvalidOperationException("Failed to start the extractor process.");

                    if (!extractProcess.WaitForExit(60000))
                    {
                        try { extractProcess.Kill(entireProcessTree: true); } catch { }
                        throw new TimeoutException("Extraction timed out after 60 seconds.");
                    }

                    if (extractProcess.ExitCode != 0)
                        throw new InvalidOperationException($"Extractor exited with code {extractProcess.ExitCode}.");

                }

                else if (packagePath.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))

                {

                    string local7z = Path.Combine(destDir, "tools", "7-Zip", "7z.exe");

                    string exe7z = File.Exists(local7z) ? local7z : "7z";

                    var psi = new System.Diagnostics.ProcessStartInfo(exe7z)

                    {

                        Arguments = $"x \"{packagePath}\" -o\"{tempExtractDir}\" -y",

                        CreateNoWindow = true,

                        UseShellExecute = false

                    };

                    var extractProcess = System.Diagnostics.Process.Start(psi);

                    if (extractProcess == null)
                        throw new InvalidOperationException("Failed to start the extractor process.");

                    if (!extractProcess.WaitForExit(60000))
                    {
                        try { extractProcess.Kill(entireProcessTree: true); } catch { }
                        throw new TimeoutException("Extraction timed out after 60 seconds.");
                    }

                    if (extractProcess.ExitCode != 0)
                        throw new InvalidOperationException($"Extractor exited with code {extractProcess.ExitCode}.");

                }

                else

                {

                    // 兼容历史 zip 包

                    // 安全：逐条校验 zip 条目路径，防止 zip-slip 写出临时目录。
                    using (var archive = System.IO.Compression.ZipFile.OpenRead(packagePath))
                    {
                        string destRoot = System.IO.Path.GetFullPath(tempExtractDir);
                        string destRootPrefix = destRoot.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
                        foreach (var entry in archive.Entries)
                        {
                            string entryFull = System.IO.Path.GetFullPath(System.IO.Path.Combine(destRoot, entry.FullName));
                            if (!entryFull.StartsWith(destRootPrefix, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Blocked a zip entry that escapes the extraction directory: " + entry.FullName);
                        }
                    }
                    ZipFile.ExtractToDirectory(packagePath, tempExtractDir);

                }



                // 寻找源目录（优先穿透查找包含 SnapFind.exe 的深层或平铺根目录）

                string sourceDir = tempExtractDir;

                if (!File.Exists(Path.Combine(sourceDir, "SnapFind.exe")))

                {

                    var matchedExe = Directory.GetFiles(tempExtractDir, "SnapFind.exe", SearchOption.AllDirectories)

                        .FirstOrDefault();

                    if (!string.IsNullOrEmpty(matchedExe))

                    {

                        sourceDir = Path.GetDirectoryName(matchedExe) ?? tempExtractDir;

                    }

                }



                // 递归覆盖拷贝

                CopyDirectoryRecursive(sourceDir, destDir);



                try { Directory.Delete(tempExtractDir, true); } catch { }

                try { File.Delete(packagePath); } catch { }



                // 重启新版本

                string mainExe = Path.Combine(destDir, "SnapFind.exe");

                System.Diagnostics.Process.Start(new ProcessStartInfo(mainExe) { UseShellExecute = true });

            }

            catch (Exception ex)

            {

                ModernDialog.Show(

                        Localization.MsgUpdateApplyFailed,

                        Localization.TitleError,

                        MessageBoxButton.OK,

                        MessageBoxImage.Error,

                        details: ex.Message);

                try

                {

                    string mainExe = Path.Combine(destDir, "SnapFind.exe");

                    System.Diagnostics.Process.Start(new ProcessStartInfo(mainExe) { UseShellExecute = true });

                }

                catch { }

            }

            finally

            {

                Shutdown();

            }

        }



        private void CopyDirectoryRecursive(string source, string target)

        {

            Directory.CreateDirectory(target);

            foreach (string dirPath in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))

            {

                string relDir = Path.GetRelativePath(source, dirPath);

                Directory.CreateDirectory(Path.Combine(target, relDir));

            }



            foreach (string newPath in Directory.GetFiles(source, "*.*", SearchOption.AllDirectories))

            {

                string relFile = Path.GetRelativePath(source, newPath);

                string destFile = Path.Combine(target, relFile);

                string? destDir = Path.GetDirectoryName(destFile);

                if (!string.IsNullOrEmpty(destDir))

                {

                    Directory.CreateDirectory(destDir);

                }

                bool copied = false;

                string lastError = "";

                for (int i = 0; i < 10; i++)

                {

                    try

                    {

                        File.Copy(newPath, destFile, true);

                        copied = true;

                        break;

                    }

                    catch (Exception ex)

                    {

                        lastError = ex.Message;

                        System.Threading.Thread.Sleep(500);

                    }

                }

                if (!copied)

                {

                    throw new IOException($"无法写入文件，可能被占用：{destFile}。详细错误：{lastError}");

                }

            }

        }

    }




}
