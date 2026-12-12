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

        private void ShowNativeContextMenu()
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
            var menuCommands = new List<PluginManager.PluginCommandEntry>();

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
            AppendMenu(hMenu, MF_STRING, (IntPtr)3, Localization.TrayMenuExit);

            // 弹窗菜单需要一个可见的 0×0 WS_POPUP owner 窗口才能通过 SetForegroundWindow 拿到前台焦点，
            // 否则点击菜单外部时不会收到失焦消息，导致菜单一直悬在屏幕上。
            var hwnd = _hotkeyHookSource?.Handle ?? IntPtr.Zero;
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 8); // SW_SHOWNA
            SetForegroundWindow(hwnd);

            GetCursorPos(out POINT pt);
            int cmd = TrackPopupMenu(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, 0, hwnd, IntPtr.Zero);

            DestroyMenu(hMenu);
            PostMessage(hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero); // WM_NULL = 0x0000
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0); // SW_HIDE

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
                        RunPluginCommandFromMenu(cmd - 1000, menuCommands);
                    }
                    break;
            }

            ScheduleDebouncedIdleTrim();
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
