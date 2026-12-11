using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SnapFind
{
    public readonly record struct PixelRect(int X, int Y, int Width, int Height)
    {
        public int Left => X;
        public int Top => Y;
        public int Right => X + Width;
        public int Bottom => Y + Height;
    }

    public sealed class MonitorInfo
    {
        public IntPtr Handle { get; init; }
        public string DeviceName { get; init; } = string.Empty;
        public PixelRect Bounds { get; init; }
        public PixelRect WorkingArea { get; init; }
        public bool IsPrimary { get; init; }
        public uint BitsPerPixel { get; init; }
    }

    public static class MonitorHelper
    {
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const uint MONITORINFOF_PRIMARY = 1;
        private const int CCHDEVICENAME = 32;
        private const int ENUM_CURRENT_SETTINGS = -1;
        private const int SM_CXSMICON = 49;
        private const int SM_CYSMICON = 50;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEXW
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCHDEVICENAME)]
            public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODEW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
            public uint dmICMMethod;
            public uint dmICMIntent;
            public uint dmMediaType;
            public uint dmDitherType;
            public uint dmReserved1;
            public uint dmReserved2;
            public uint dmPanningWidth;
            public uint dmPanningHeight;
        }

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFOEXW lpmi);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        public static IReadOnlyList<MonitorInfo> GetAllMonitors()
        {
            var monitors = new List<MonitorInfo>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr _, ref RECT _, IntPtr _) =>
            {
                if (TryBuildMonitorInfo(hMonitor, out MonitorInfo? info) && info != null)
                {
                    monitors.Add(info);
                }
                return true;
            }, IntPtr.Zero);
            return monitors;
        }

        public static MonitorInfo? GetPrimaryMonitor()
        {
            foreach (MonitorInfo monitor in GetAllMonitors())
            {
                if (monitor.IsPrimary) return monitor;
            }
            return FromPoint(0, 0);
        }

        public static MonitorInfo? FromPoint(int x, int y)
        {
            IntPtr hMonitor = MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST);
            return hMonitor != IntPtr.Zero && TryBuildMonitorInfo(hMonitor, out MonitorInfo? info) ? info : null;
        }

        public static MonitorInfo? FromWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            return hMonitor != IntPtr.Zero && TryBuildMonitorInfo(hMonitor, out MonitorInfo? info) ? info : null;
        }

        public static (int X, int Y) GetCursorPosition()
        {
            return GetCursorPos(out POINT pt) ? (pt.X, pt.Y) : (0, 0);
        }

        public static (int Width, int Height) GetSmallIconSize()
        {
            int w = GetSystemMetrics(SM_CXSMICON);
            int h = GetSystemMetrics(SM_CYSMICON);
            return (w > 0 ? w : 16, h > 0 ? h : 16);
        }

        private static bool TryBuildMonitorInfo(IntPtr hMonitor, out MonitorInfo? info)
        {
            var mi = new MONITORINFOEXW { cbSize = Marshal.SizeOf<MONITORINFOEXW>() };
            if (!GetMonitorInfoW(hMonitor, ref mi))
            {
                info = null;
                return false;
            }

            uint bpp = 32;
            if (!string.IsNullOrEmpty(mi.szDevice))
            {
                var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
                if (EnumDisplaySettingsW(mi.szDevice, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmBitsPerPel > 0)
                {
                    bpp = dm.dmBitsPerPel;
                }
            }

            info = new MonitorInfo
            {
                Handle = hMonitor,
                DeviceName = mi.szDevice ?? string.Empty,
                Bounds = new PixelRect(
                    mi.rcMonitor.Left,
                    mi.rcMonitor.Top,
                    mi.rcMonitor.Right - mi.rcMonitor.Left,
                    mi.rcMonitor.Bottom - mi.rcMonitor.Top),
                WorkingArea = new PixelRect(
                    mi.rcWork.Left,
                    mi.rcWork.Top,
                    mi.rcWork.Right - mi.rcWork.Left,
                    mi.rcWork.Bottom - mi.rcWork.Top),
                IsPrimary = (mi.dwFlags & MONITORINFOF_PRIMARY) != 0,
                BitsPerPixel = bpp
            };
            return true;
        }
    }
}
