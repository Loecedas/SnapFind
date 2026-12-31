using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace SnapFind
{
    /// <summary>托盘右键菜单：原生 Win32 菜单的构建、插件命令分组与执行。</summary>
    public partial class App
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, IntPtr uIDNewItem, string lpNewItem);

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

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out bool pvParam, uint fWinIni);

        private const uint SPI_GETSELECTIONFADE = 0x1014;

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

        private bool _isContextMenuOpen;

        private void ShowNativeContextMenu()
        {
            if (_isContextMenuOpen) return;
            _isContextMenuOpen = true;

            int cmd = 0;
            List<PluginManager.PluginCommandEntry>? menuCommands = null;
            try
            {
                IntPtr hMenu = CreatePopupMenu();
                if (hMenu == IntPtr.Zero) return;

                AppendMenu(hMenu, MF_STRING, (IntPtr)1, Localization.TrayMenuScreenshot);
                if (PluginManager.IsTranslationPluginAvailable)
                {
                    AppendMenu(hMenu, MF_STRING, (IntPtr)4, Localization.TrayMenuTranslate);
                }

                // 插件命令：结构由 TrayMenuPlan 决定（单命令直挂、多命令进插件名子菜单）。
                // 命令 ID 从 1000 开始，按写入顺序映射回命令。
                menuCommands = new List<PluginManager.PluginCommandEntry>();

                foreach (TrayMenuPlan.Item item in TrayMenuPlan.Build(PluginManager.GetCommands()))
                {
                    switch (item)
                    {
                        case TrayMenuPlan.Single single:
                            AppendMenu(hMenu, MF_STRING, (IntPtr)(1000 + menuCommands.Count), single.Label);
                            menuCommands.Add(single.Entry);
                            break;

                        case TrayMenuPlan.Group group:
                            IntPtr pluginMenu = CreatePopupMenu();
                            if (pluginMenu == IntPtr.Zero) break;

                            foreach (TrayMenuPlan.Single command in group.Commands)
                            {
                                AppendMenu(pluginMenu, MF_STRING, (IntPtr)(1000 + menuCommands.Count), command.Label);
                                menuCommands.Add(command.Entry);
                            }

                            AppendMenu(hMenu, MF_POPUP | MF_STRING, pluginMenu, group.Title);
                            break;
                    }
                }

                AppendMenu(hMenu, MF_STRING, (IntPtr)5, Localization.TrayMenuCheckUpdate);
                AppendMenu(hMenu, MF_SEPARATOR, IntPtr.Zero, string.Empty);
                AppendMenu(hMenu, MF_STRING, (IntPtr)2, Localization.TrayMenuControlPanel);
                AppendMenu(hMenu, MF_STRING, (IntPtr)6, Localization.TrayMenuRestart);
                AppendMenu(hMenu, MF_STRING, (IntPtr)3, Localization.TrayMenuExit);

                // 弹窗菜单需要一个可见的 0×0 WS_POPUP owner 窗口才能通过 SetForegroundWindow 拿到前台焦点，
                // 否则点击菜单外部时不会收到失焦消息，导致菜单一直悬在屏幕上。
                var hwnd = _hotkeyHookSource?.Handle ?? IntPtr.Zero;
                if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 8); // SW_SHOWNA
                SetForegroundWindow(hwnd);

                GetCursorPos(out POINT pt);
                cmd = TrackPopupMenu(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, 0, hwnd, IntPtr.Zero);

                DestroyMenu(hMenu);
                PostMessage(hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero); // WM_NULL = 0x0000
                if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0); // SW_HIDE
            }
            finally
            {
                _isContextMenuOpen = false;
            }

            switch (cmd)
            {
                case 1:
                    StartScreenshotAfterMenuFade();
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
                case 6:
                    RestartApp();
                    break;
                default:
                    if (cmd >= 1000 && menuCommands != null)
                    {
                        RunPluginCommandFromMenu(cmd - 1000, menuCommands);
                    }
                    break;
            }

            ScheduleDebouncedIdleTrim();
        }

        private void RestartApp()
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
            {
                try { exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName; } catch { }
            }

            try
            {
                if (string.IsNullOrEmpty(exePath))
                {
                    throw new InvalidOperationException("Unable to resolve executable path.");
                }

                // 新实例先等待旧进程退出并释放单实例锁，再由旧进程正常收尾退出
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = $"--restart-wait {Environment.ProcessId}",
                    UseShellExecute = true,
                });
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Lifecycle", "Restart failed", ex); } catch { }
                ModernDialog.Show(Localization.MsgRestartFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ExitApp();
        }

        private void StartScreenshotAfterMenuFade()
        {
            // 等待 Windows 菜单选中淡出（Selection Fade）动画及 DWM 合成刷新结束，避免把菜单残影截进底图。
            bool fadeEnabled = SystemParametersInfo(SPI_GETSELECTIONFADE, 0, out bool result, 0) ? result : true;
            int delayMs = fadeEnabled ? 320 : 60;

            var timer = new System.Windows.Threading.DispatcherTimer(
                TimeSpan.FromMilliseconds(delayMs),
                System.Windows.Threading.DispatcherPriority.Normal,
                (s, _) =>
                {
                    if (s is System.Windows.Threading.DispatcherTimer dt) dt.Stop();
                    StartScreenshot();
                },
                Dispatcher);
            timer.Start();
        }

        private static void BringWindowToFront(Window win)
        {
            if (win.WindowState == WindowState.Minimized)
            {
                win.WindowState = WindowState.Normal;
            }
            if (!win.IsVisible)
            {
                win.Show();
            }

            var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }

            // 托盘左键单击若经过双击延迟定时器，会脱离系统的前台授权时间窗；
            // 在 Win10 下仅靠 Activate() 无法抢回前台，用短暂 Topmost 切换兜底置前。
            if (!win.Topmost)
            {
                win.Topmost = true;
                win.Topmost = false;
            }

            win.Activate();
            win.Focus();
        }

        private bool ShouldDispatchTrayLeftClick()
            => !string.Equals(ConfigManager.NormalizeTrayAction(ConfigManager.Current.TrayClickAction, "none"), "none", StringComparison.Ordinal);

        private bool ShouldDispatchTrayDoubleClick()
            => !string.Equals(ConfigManager.NormalizeTrayAction(ConfigManager.Current.TrayDoubleClickAction, "screenshot"), "none", StringComparison.Ordinal);

        private void HandleTrayLeftClick() => ExecuteTrayAction(ConfigManager.Current.TrayClickAction, "none");

        private void HandleTrayDoubleClick() => ExecuteTrayAction(ConfigManager.Current.TrayDoubleClickAction, "screenshot");

        private void ExecuteTrayAction(string? rawAction, string fallback)
        {
            switch (ConfigManager.NormalizeTrayAction(rawAction, fallback))
            {
                case "screenshot":
                    StartScreenshot();
                    break;
                case "controlCenter":
                    OpenSettings();
                    break;
                case "contextMenu":
                    ShowNativeContextMenu();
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
    }
}
