using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace SnapFind
{
    public sealed class Win32TrayIcon : IDisposable
    {
        private const int WM_APP = 0x8000;
        private const int WM_TRAY_CALLBACK = WM_APP + 101;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_CONTEXTMENU = 0x007B;

        private const uint NIM_ADD = 0x00000000;
        private const uint NIM_MODIFY = 0x00000001;
        private const uint NIM_DELETE = 0x00000002;
        private const uint NIM_SETVERSION = 0x00000004;

        private const uint NIF_MESSAGE = 0x00000001;
        private const uint NIF_ICON = 0x00000002;
        private const uint NIF_TIP = 0x00000004;
        private const uint NIF_INFO = 0x00000010;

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

        private readonly HwndSource _hwndSource;
        private readonly uint _taskbarCreatedMsg;
        private readonly uint _iconId;
        private IntPtr _hIcon;
        private string _toolTip = string.Empty;
        private bool _added;
        private bool _disposed;

        public event Action? RightClick;
        public event Action? DoubleClick;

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

            var nid = CreateData(NIF_TIP);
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
            uint flags = NIF_MESSAGE | NIF_TIP;
            if (_hIcon != IntPtr.Zero) flags |= NIF_ICON;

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
                if (mouseMsg == WM_RBUTTONUP || mouseMsg == WM_CONTEXTMENU)
                {
                    handled = true;
                    RightClick?.Invoke();
                }
                else if (mouseMsg == WM_LBUTTONDBLCLK)
                {
                    handled = true;
                    DoubleClick?.Invoke();
                }
            }

            return IntPtr.Zero;
        }

        private static string Truncate(string? value, int maxLen)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Length <= maxLen ? value : value.Substring(0, maxLen);
        }
    }
}
