using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SnapFind
{
    public sealed class Win32TrayIcon : IDisposable
    {
        private const int WM_APP = 0x8000;
        private const int WM_TRAY_CALLBACK = WM_APP + 101;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_CONTEXTMENU = 0x007B;

        private const uint NIM_ADD = 0x00000000;
        private const uint NIM_MODIFY = 0x00000001;
        private const uint NIM_DELETE = 0x00000002;
        private const uint NIM_SETVERSION = 0x00000004;

        private const uint NIF_MESSAGE = 0x00000001;
        private const uint NIF_ICON = 0x00000002;
        private const uint NIF_TIP = 0x00000004;
        private const uint NIF_INFO = 0x00000010;
        private const uint NIF_SHOWTIP = 0x00000080;

        private const uint NIIF_INFO = 0x00000001;
        private const uint NOTIFYICON_VERSION_4 = 4;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATAW
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public uint uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessageW(string lpString);

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        private readonly HwndSource _hwndSource;
        private readonly uint _taskbarCreatedMsg;
        private readonly uint _iconId;
        private readonly TrayLeftClickGate _leftGate = new();
        private DispatcherTimer? _leftClickTimer;
        private IntPtr _hIcon;
        private string _toolTip = string.Empty;
        private bool _added;
        private bool _disposed;

        public event Action? LeftClick;
        public event Action? RightClick;
        public event Action? DoubleClick;

        /// <summary>
        /// 是否需要响应左键单击。返回 false 时跳过 WM_LBUTTONUP 的防抖等待，双击可零延迟触发。
        /// </summary>
        public Func<bool>? ShouldDispatchLeftClick { get; set; }

        /// <summary>
        /// 是否需要响应左键双击。返回 false 时单击可零延迟立即触发，无需等待双击窗口。
        /// </summary>
        public Func<bool>? ShouldDispatchDoubleClick { get; set; }

        public Win32TrayIcon(HwndSource hwndSource, uint iconId = 1)
        {
            _hwndSource = hwndSource ?? throw new ArgumentNullException(nameof(hwndSource));
            _iconId = iconId;
            _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");
            _hwndSource.AddHook(WndProc);
        }

        public bool IsAdded => _added;

        public void Show(IntPtr hIcon, string toolTip)
        {
            if (_disposed) return;
            _hIcon = hIcon;
            _toolTip = Truncate(toolTip, 127);
            AddOrUpdateIcon();
        }

        public void UpdateToolTip(string toolTip)
        {
            if (_disposed) return;
            _toolTip = Truncate(toolTip, 127);
            if (!_added) return;

            var nid = CreateData(BuildTipFlags());
            nid.szTip = _toolTip;
            Shell_NotifyIconW(NIM_MODIFY, ref nid);
        }

        public void ShowBalloonTip(string title, string message, int timeoutMs = 4000)
        {
            if (_disposed || !_added) return;
            var nid = CreateData(NIF_INFO);
            nid.szInfoTitle = Truncate(title, 63);
            nid.szInfo = Truncate(message, 255);
            nid.uTimeoutOrVersion = (uint)Math.Clamp(timeoutMs, 1000, 30000);
            nid.dwInfoFlags = NIIF_INFO;
            Shell_NotifyIconW(NIM_MODIFY, ref nid);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CancelPendingLeftClick();

            try { _hwndSource.RemoveHook(WndProc); } catch { }

            if (_added)
            {
                var nid = CreateData(0);
                Shell_NotifyIconW(NIM_DELETE, ref nid);
                _added = false;
            }
        }

        private void AddOrUpdateIcon()
        {
            uint flags = BuildIconFlags(_hIcon != IntPtr.Zero);

            var nid = CreateData(flags);
            nid.uCallbackMessage = WM_TRAY_CALLBACK;
            nid.hIcon = _hIcon;
            nid.szTip = _toolTip;

            uint cmd = _added ? NIM_MODIFY : NIM_ADD;
            if (Shell_NotifyIconW(cmd, ref nid))
            {
                if (!_added)
                {
                    _added = true;
                    nid.uTimeoutOrVersion = NOTIFYICON_VERSION_4;
                    Shell_NotifyIconW(NIM_SETVERSION, ref nid);
                }
            }
            else if (_added && Shell_NotifyIconW(NIM_ADD, ref nid))
            {
                nid.uTimeoutOrVersion = NOTIFYICON_VERSION_4;
                Shell_NotifyIconW(NIM_SETVERSION, ref nid);
            }
        }

        private NOTIFYICONDATAW CreateData(uint flags)
        {
            return new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _hwndSource.Handle,
                uID = _iconId,
                uFlags = flags,
                szTip = string.Empty,
                szInfo = string.Empty,
                szInfoTitle = string.Empty
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_disposed) return IntPtr.Zero;

            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                _added = false;
                AddOrUpdateIcon();
                return IntPtr.Zero;
            }

            if (msg == WM_TRAY_CALLBACK)
            {
                int mouseMsg = unchecked((int)(lParam.ToInt64() & 0xFFFF));
                if (IsContextMenuMessage(mouseMsg))
                {
                    handled = true;
                    RightClick?.Invoke();
                }
                else if (mouseMsg == WM_LBUTTONDOWN)
                {
                    _leftGate.OnLeftButtonDown();
                }
                else if (mouseMsg == WM_LBUTTONUP)
                {
                    bool dispatchLeft = LeftClick != null && (ShouldDispatchLeftClick?.Invoke() ?? true);
                    bool dispatchDouble = DoubleClick != null && (ShouldDispatchDoubleClick?.Invoke() ?? true);
                    var action = _leftGate.OnLeftButtonUp(dispatchLeft, dispatchDouble);
                    if (action == TrayLeftClickGate.UpAction.DispatchImmediately)
                    {
                        handled = true;
                        LeftClick?.Invoke();
                    }
                    else if (action == TrayLeftClickGate.UpAction.DeferForDoubleClick)
                    {
                        handled = true;
                        ScheduleLeftClick();
                    }
                }
                else if (mouseMsg == WM_LBUTTONDBLCLK)
                {
                    handled = true;
                    CancelPendingLeftClick();
                    _leftGate.OnLeftDoubleClick();
                    if (DoubleClick != null && (ShouldDispatchDoubleClick?.Invoke() ?? true))
                    {
                        DoubleClick.Invoke();
                    }
                }
            }

            return IntPtr.Zero;
        }

        /// <summary>
        /// NOTIFYICON_VERSION_4 下右键点击会先后发送 WM_RBUTTONUP 和 WM_CONTEXTMENU，
        /// 仅响应 WM_CONTEXTMENU（鼠标右键与键盘上下文菜单键均会触发）以避免菜单关闭后二次弹出。
        /// </summary>
        internal static bool IsContextMenuMessage(int mouseMsg) => mouseMsg == WM_CONTEXTMENU;

        /// <summary>
        /// NOTIFYICON_VERSION_4 下系统默认抑制标准 szTip 悬停提示，必须同时携带 NIF_SHOWTIP 才会显示。
        /// </summary>
        internal static uint BuildTipFlags() => NIF_TIP | NIF_SHOWTIP;

        internal static uint BuildIconFlags(bool hasIcon)
        {
            uint flags = NIF_MESSAGE | BuildTipFlags();
            if (hasIcon) flags |= NIF_ICON;
            return flags;
        }

        private void ScheduleLeftClick()
        {
            CancelPendingLeftClick();
            int delayMs = Math.Clamp((int)GetDoubleClickTime(), 150, 260);
            _leftClickTimer = new DispatcherTimer(DispatcherPriority.Normal, _hwndSource.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(delayMs)
            };
            _leftClickTimer.Tick += (_, _) =>
            {
                CancelPendingLeftClick();
                if (!_disposed) LeftClick?.Invoke();
            };
            _leftClickTimer.Start();
        }

        private void CancelPendingLeftClick()
        {
            if (_leftClickTimer == null) return;
            _leftClickTimer.Stop();
            _leftClickTimer = null;
        }

        private static string Truncate(string? value, int maxLen)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Length <= maxLen ? value : value.Substring(0, maxLen);
        }
    }

    /// <summary>
    /// 托盘左键单击/双击仲裁器：
    /// 1) 抑制双击结束后紧随的第二次 WM_LBUTTONUP，防止双击完成后又误触单击；
    /// 2) 仅当双击也配置了有效动作时才延迟等待双击，否则单击零延迟立即触发。
    /// </summary>
    internal sealed class TrayLeftClickGate
    {
        public enum UpAction
        {
            Ignore,
            DispatchImmediately,
            DeferForDoubleClick
        }

        private bool _suppressNextLeftButtonUp;

        public void OnLeftButtonDown()
        {
            _suppressNextLeftButtonUp = false;
        }

        public void OnLeftDoubleClick()
        {
            _suppressNextLeftButtonUp = true;
        }

        public UpAction OnLeftButtonUp(bool hasLeftClickAction, bool hasDoubleClickAction)
        {
            if (_suppressNextLeftButtonUp)
            {
                _suppressNextLeftButtonUp = false;
                return UpAction.Ignore;
            }

            if (!hasLeftClickAction) return UpAction.Ignore;
            return hasDoubleClickAction ? UpAction.DeferForDoubleClick : UpAction.DispatchImmediately;
        }
    }
}
