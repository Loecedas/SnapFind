using SnapFind;
using Xunit;

/// <summary>
/// WindowMetrics 是设置窗口默认尺寸的唯一来源（SettingsWindow.ApplyAdaptiveResponsiveSize 调用）。
/// 宽 = clamp(round(工作区宽 × 0.55), 820, 1120)
/// 高 = clamp(round(工作区高 × 0.75), 600, 740)
/// 工作区取窗口所在显示器（物理像素 ÷ DPI）；下列设备矩阵的工作区高度已扣除约 48 DIP 任务栏。
/// Math.Round(double) 默认 MidpointRounding.ToEven（.5 取偶）。
/// </summary>
public class WindowMetricsTests
{
    [Fact]
    public void Constants_Match_SettingsWindow_Min_Max()
    {
        Assert.Equal(820, WindowMetrics.MinWidth);
        Assert.Equal(600, WindowMetrics.MinHeight);
        Assert.Equal(1120, WindowMetrics.MaxWidth);
        Assert.Equal(740, WindowMetrics.MaxHeight);
    }

    // ===== 原有用例（保留） =====

    [Theory]
    [InlineData(1093, 820)]
    [InlineData(1920, 1056)]
    [InlineData(2560, 1120)]
    [InlineData(800, 820)]
    public void DefaultWidth_Clamps_Correctly(double work, double expect)
        => Assert.Equal(expect, WindowMetrics.ComputeDefaultWidth(work));

    [Theory]
    [InlineData(614, 600)]
    [InlineData(1040, 740)]
    [InlineData(700, 600)]
    public void DefaultHeight_Clamps_Correctly(double work, double expect)
        => Assert.Equal(expect, WindowMetrics.ComputeDefaultHeight(work));

    // ===== 设备矩阵：13 / 14 / 15.6 / 16 / 24 / 27 英寸 × 常见缩放 =====
    // 2592/0.55 ≈ 1491、1120/0.55 ≈ 2036，所以绝大多数笔记本（<1491 DIP）都恰好打开为 820 宽。

    [Theory]
    [InlineData("27″ 2560×1440@100%", 2560, 1120)]
    [InlineData("27″ 3840×2160@150%", 2560, 1120)]
    [InlineData("27″ 3840×2160@200%", 1920, 1056)]
    [InlineData("24″ 1920×1080@100%", 1920, 1056)]
    [InlineData("24″ 1920×1200@100%", 1920, 1056)]
    [InlineData("24″ 2560×1440@125%", 2048, 1120)]
    [InlineData("24″ 1920×1080@125%", 1536, 845)]
    [InlineData("16″ 2560×1600@100%", 2560, 1120)]
    [InlineData("16″ 2560×1600@150%", 1706.67, 939)]
    [InlineData("16″ 3072×1920@200%", 1536, 845)]
    [InlineData("15.6″ 1920×1080@100%", 1920, 1056)]
    [InlineData("15.6″ 1920×1080@125%", 1536, 845)]
    [InlineData("15.6″ 1920×1080@150%", 1280, 820)]
    [InlineData("14″ 1920×1200@100%", 1920, 1056)]
    [InlineData("14″ 1920×1200@150%", 1280, 820)]
    [InlineData("14″ 2880×1800@200%", 1440, 820)]
    [InlineData("13″ 1920×1080@125%", 1536, 845)]
    [InlineData("13″ 1920×1080@150%", 1280, 820)]
    [InlineData("13″ 2160×1440@200%", 1080, 820)]
    [InlineData("13″ 2560×1600@200%", 1280, 820)]
    public void DefaultWidth_For_Device_WorkAreas(string device, double workWidth, double expect)
    {
        double actual = WindowMetrics.ComputeDefaultWidth(workWidth);
        Assert.True(expect == actual, $"{device}：工作区宽 {workWidth} DIP，期望 {expect}，实际 {actual}");
    }

    [Theory]
    [InlineData("27″ 2560×1440@100%", 1392, 740)]
    [InlineData("27″ 3840×2160@150%", 1392, 740)]
    [InlineData("27″ 3840×2160@200%", 1032, 740)]
    [InlineData("24″ 1920×1080@100%", 1032, 740)]
    [InlineData("24″ 1920×1200@100%", 1152, 740)]
    [InlineData("24″ 2560×1440@125%", 1104, 740)]
    [InlineData("24″ 1920×1080@125%", 816, 612)]
    [InlineData("16″ 2560×1600@100%", 1552, 740)]
    [InlineData("16″ 2560×1600@150%", 1018.67, 740)]
    [InlineData("16″ 3072×1920@200%", 912, 684)]
    [InlineData("15.6″ 1920×1080@100%", 1032, 740)]
    [InlineData("15.6″ 1920×1080@125%", 816, 612)]
    [InlineData("15.6″ 1920×1080@150%", 672, 600)]
    [InlineData("14″ 1920×1200@100%", 1152, 740)]
    [InlineData("14″ 1920×1200@150%", 752, 600)]
    [InlineData("14″ 2880×1800@200%", 852, 639)]
    [InlineData("13″ 1920×1080@125%", 816, 612)]
    [InlineData("13″ 1920×1080@150%", 672, 600)]
    [InlineData("13″ 2160×1440@200%", 672, 600)]
    [InlineData("13″ 2560×1600@200%", 752, 600)]
    public void DefaultHeight_For_Device_WorkAreas(string device, double workHeight, double expect)
    {
        double actual = WindowMetrics.ComputeDefaultHeight(workHeight);
        Assert.True(expect == actual, $"{device}：工作区高 {workHeight} DIP，期望 {expect}，实际 {actual}");
    }

    // ===== 钳制区间边界：960 由 workWidth≈1491 起生效，1120 由 ≈2036 起生效 =====

    [Theory]
    [InlineData(0, 820)]
    [InlineData(800, 820)]
    [InlineData(1280, 820)]
    [InlineData(1745, 960)]
    [InlineData(1746, 960)]
    [InlineData(1747, 961)]
    [InlineData(1760, 968)]
    [InlineData(1800, 990)]
    [InlineData(1900, 1045)]
    [InlineData(2000, 1100)]
    [InlineData(2036, 1120)]
    [InlineData(2037, 1120)]
    [InlineData(2040, 1120)]
    [InlineData(3440, 1120)]
    public void DefaultWidth_Clamp_Band(double work, double expect)
        => Assert.Equal(expect, WindowMetrics.ComputeDefaultWidth(work));

    [Theory]
    [InlineData(0, 600)]
    [InlineData(400, 600)]
    [InlineData(600, 600)]
    [InlineData(752, 600)]
    [InlineData(799, 600)]
    [InlineData(800, 600)]
    [InlineData(801, 601)]
    [InlineData(806, 604)]
    [InlineData(900, 675)]
    [InlineData(984, 738)]
    [InlineData(987, 740)]
    [InlineData(1000, 740)]
    [InlineData(2160, 740)]
    public void DefaultHeight_Clamp_Band(double work, double expect)
        => Assert.Equal(expect, WindowMetrics.ComputeDefaultHeight(work));

    // ===== 不变量：始终落在 [min,max]、单调不减、且不超出足够大的工作区 =====

    [Fact]
    public void DefaultWidth_Always_Within_Limits()
    {
        for (double w = 0; w <= 5120; w += 7)
        {
            double v = WindowMetrics.ComputeDefaultWidth(w);
            Assert.InRange(v, WindowMetrics.MinWidth, WindowMetrics.MaxWidth);
        }
    }

    [Fact]
    public void DefaultHeight_Always_Within_Limits()
    {
        for (double h = 0; h <= 2880; h += 7)
        {
            double v = WindowMetrics.ComputeDefaultHeight(h);
            Assert.InRange(v, WindowMetrics.MinHeight, WindowMetrics.MaxHeight);
        }
    }

    [Fact]
    public void DefaultWidth_Is_Monotonic_NonDecreasing()
    {
        double prev = WindowMetrics.ComputeDefaultWidth(0);
        for (double w = 7; w <= 5120; w += 7)
        {
            double cur = WindowMetrics.ComputeDefaultWidth(w);
            Assert.True(cur >= prev, $"宽度在 {w} 处回退：{prev} → {cur}");
            prev = cur;
        }
    }

    [Fact]
    public void DefaultHeight_Is_Monotonic_NonDecreasing()
    {
        double prev = WindowMetrics.ComputeDefaultHeight(0);
        for (double h = 7; h <= 2880; h += 7)
        {
            double cur = WindowMetrics.ComputeDefaultHeight(h);
            Assert.True(cur >= prev, $"高度在 {h} 处回退：{prev} → {cur}");
            prev = cur;
        }
    }

    [Fact]
    public void DefaultSize_Fits_WorkArea_When_WorkArea_At_Least_Minimum()
    {
        // SettingsWindow 打开时还会 Math.Min(目标尺寸, 工作区)，这里校验目标本身不会比工作区更大。
        for (double w = 820; w <= 5120; w += 13)
        {
            Assert.True(WindowMetrics.ComputeDefaultWidth(w) <= w);
        }
        for (double h = 600; h <= 2880; h += 13)
        {
            Assert.True(WindowMetrics.ComputeDefaultHeight(h) <= h);
        }
    }
}
