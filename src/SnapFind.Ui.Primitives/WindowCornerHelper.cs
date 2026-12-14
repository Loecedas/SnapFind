using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace SnapFind
{
    /// <summary>
    /// 统一处理 Win11 DWM 原生圆角与 Win10 直角外框回退，避免 Win10 上出现“圆角套直角矩形”。
    /// </summary>
    public static class WindowCornerHelper
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        /// <summary>当前系统是否支持 Windows 11 原生 DWM 窗口圆角（Build 22000+）。</summary>
        public static bool SupportsRoundedCorners
            => SupportsRoundedCornersForVersion(Environment.OSVersion.Version);

        public static bool SupportsRoundedCornersForVersion(Version version)
            => version.Major > 10 || (version.Major == 10 && version.Build >= 22000);

        /// <summary>返回窗口外框圆角：Win11 使用指定圆角，Win10 回退为直角（0）。</summary>
        public static CornerRadius GetShellCornerRadius(double win11Radius = 8)
            => GetShellCornerRadius(Environment.OSVersion.Version, win11Radius);

        public static CornerRadius GetShellCornerRadius(Version version, double win11Radius = 8)
            => SupportsRoundedCornersForVersion(version) ? new CornerRadius(win11Radius) : new CornerRadius(0);

        /// <summary>在 Win11 上启用 DWM 原生圆角，并可选同步沉浸式深色标题栏。</summary>
        public static void ApplySystemCornerAndDarkMode(IntPtr hwnd, bool applyDarkMode = false)
        {
            if (hwnd == IntPtr.Zero) return;

            try
            {
                if (SupportsRoundedCorners)
                {
                    int preference = DWMWCP_ROUND;
                    _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
                }

                if (applyDarkMode)
                {
                    int dark = ThemeService.IsWindowsDarkMode() ? 1 : 0;
                    _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                }
            }
            catch { }
        }
    }
}
