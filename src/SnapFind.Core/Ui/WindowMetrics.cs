using System;

namespace SnapFind
{
    /// <summary>窗口尺寸纯计算（便于单元测试，与 UI 解耦）。</summary>
    public static class WindowMetrics
    {
        public const double MinWidth = 820;
        public const double MinHeight = 600;
        public const double MaxWidth = 1120;
        public const double MaxHeight = 740;

        public static double ComputeDefaultWidth(double workAreaWidth)
            => Clamp(Math.Round(workAreaWidth * 0.55), MinWidth, MaxWidth);

        public static double ComputeDefaultHeight(double workAreaHeight)
            => Clamp(Math.Round(workAreaHeight * 0.75), MinHeight, MaxHeight);

        private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));
    }
}
