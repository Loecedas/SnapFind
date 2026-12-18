using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace SnapFind.Tests
{
    public class DialogAndClampingTests
    {
        [Fact]
        public void ModernDialog_ButtonsCountAndDefaults_AllModes()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var dlgOk = new ModernDialog("Message", "Title", MessageBoxButton.OK, MessageBoxImage.Information);
                Assert.Single(dlgOk.ButtonsPanel.Children);

                var dlgOkCancel = new ModernDialog("Message", "Title", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                Assert.Equal(2, dlgOkCancel.ButtonsPanel.Children.Count);

                var dlgYesNo = new ModernDialog("Message", "Title", MessageBoxButton.YesNo, MessageBoxImage.Question);
                Assert.Equal(2, dlgYesNo.ButtonsPanel.Children.Count);

                var dlgYesNoCancel = new ModernDialog("Message", "Title", MessageBoxButton.YesNoCancel, MessageBoxImage.Error);
                Assert.Equal(3, dlgYesNoCancel.ButtonsPanel.Children.Count);
            });
        }

        [Fact]
        public void ModernDialog_DestructiveConfirm_UsesCancelThenDangerButton()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var dlg = new ModernDialog(
                    "将删除「表格识别」的插件程序和本地数据，且无法恢复。",
                    "删除扩展插件？",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning,
                    confirmLabel: "删除",
                    cancelLabel: "取消",
                    primaryLast: true,
                    destructiveConfirm: true);

                Assert.Equal(2, dlg.ButtonsPanel.Children.Count);
                var cancel = Assert.IsType<Button>(dlg.ButtonsPanel.Children[0]);
                var delete = Assert.IsType<Button>(dlg.ButtonsPanel.Children[1]);
                Assert.Equal("取消", cancel.Content);
                Assert.Equal("删除", delete.Content);
                Assert.Same(dlg.FindResource("DangerButton"), delete.Style);
                Assert.Equal(cancel.Height, delete.Height);
                Assert.Equal(cancel.MinWidth, delete.MinWidth);
                Assert.Equal(cancel.Padding, delete.Padding);
                Assert.Equal(cancel.FontWeight, delete.FontWeight);
            });
        }

        [Theory]
        [InlineData(0, 0, 100, 100, 1920, 1080, 360, 44)]
        [InlineData(1800, 1000, 120, 80, 1920, 1080, 400, 44)]
        [InlineData(0, 0, 1920, 1080, 1920, 1080, 380, 44)]
        [InlineData(500, 400, 300, 200, 1920, 1080, 350, 44)]
        public void FloatingActionBar_BoundaryClampingCalculation_NeverClipsBeyondScreen(
            double rectX, double rectY, double rectW, double rectH,
            double screenW, double screenH, double barW, double barH)
        {
            // 与 CaptureOverlayWindow.UpdateFloatingActionBar 保持同一算法
            var latestRect = new Rect(rectX, rectY, rectW, rectH);

            double targetLeft = latestRect.Right - barW;
            if (targetLeft < 10) targetLeft = latestRect.Left;
            if (targetLeft + barW > screenW - 10) targetLeft = screenW - barW - 10;
            if (targetLeft < 10) targetLeft = 10;

            double targetTop = latestRect.Bottom + 8;
            if (targetTop + barH > screenH - 10) targetTop = latestRect.Top - barH - 8;
            if (targetTop < 10) targetTop = 10;

            Assert.True(targetLeft >= 10, $"targetLeft ({targetLeft}) must be at least 10px from screen left.");
            Assert.True(targetLeft + barW <= screenW, $"targetLeft + barWidth ({targetLeft + barW}) must not exceed screen width ({screenW}).");
            Assert.True(targetTop >= 10, $"targetTop ({targetTop}) must be at least 10px from screen top.");
            Assert.True(targetTop + barH <= screenH, $"targetTop + barHeight ({targetTop + barH}) must not exceed screen height ({screenH}).");
        }

        [Theory]
        [InlineData("Control,Alt,T", "Control,Alt", "T")]
        [InlineData("Ctrl+Shift+D", "Ctrl,Shift", "D")]
        [InlineData("Alt,Shift+X", "Alt,Shift", "X")]
        [InlineData("F11", "", "F11")]
        [InlineData("", "", "")]
        [InlineData(null, "", "")]
        public void PluginManager_ParseDefaultHotkey_ParsesCorrectly(string? input, string expectedMods, string expectedKey)
        {
            PluginManager.ParseDefaultHotkey(input, out string modifiers, out string key);
            Assert.Equal(expectedMods, modifiers);
            Assert.Equal(expectedKey, key);
        }

        [Theory]
        [InlineData("RapidOCR", "PP-OCRv6_small", true, false, false, "RapidOCR · PP-OCRv6_tiny（small 未下载，已回落）")]
        [InlineData("RapidOCR", "PP-OCRv6_small", true, false, true, "RapidOCR · PP-OCRv6_tiny (small missing, fallback)")]
        [InlineData("RapidOCR", "PP-OCRv6_small", true, true, false, "RapidOCR · PP-OCRv6_small")]
        [InlineData("PaddleOCR", "PP-OCRv6_small", false, true, false, "PaddleOCR · PP-OCRv6_small（运行库缺失）")]
        public void FormatInferenceDetail_ReflectsFallbackAndMissingRuntime(
            string engine, string model, bool paddleInstalled, bool rapidTierAvailable, bool isEnglish, string expected)
        {
            Assert.Equal(expected, SettingsWindow.FormatInferenceDetail(engine, model, paddleInstalled, rapidTierAvailable, isEnglish));
        }
    }
}
