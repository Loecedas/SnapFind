using Xunit;

namespace SnapFind.Tests
{
    public class LocalizationTests
    {
        [Theory]
        [InlineData("en-US", true)]
        [InlineData("en-us", true)]
        [InlineData("EN-US", true)]
        [InlineData("zh-CN", false)]
        [InlineData("zh-cn", false)]
        [InlineData(null, false)]
        [InlineData("", false)]
        public void IsEnglish_CaseInsensitiveDetection(string? lang, bool expected)
        {
            bool result = string.Equals(lang, "en-US", System.StringComparison.OrdinalIgnoreCase);
            Assert.Equal(expected, result);
        }

        [Fact]
        public void EnglishLocalization_KeyItemsContainNoChinese()
        {
            // Switch to English
            string prev = ConfigManager.Current.Language;
            try
            {
                ConfigManager.Current.Language = "en-US";
                Assert.True(Localization.IsEnglish);

                Assert.Equal("Result font size", Localization.LabelResultFontSize);
                Assert.Equal("Control Center hotkey", Localization.LabelControlPanelHotkey);
                Assert.Equal("Applies to the result card only. OCR text is unchanged.", Localization.TipFontScaling);
                Assert.Equal("Open or close the settings window", Localization.BadgeTrayAction);
                Assert.Equal("Engine & display", Localization.CardEngineTitle);
                Assert.Equal("Global hotkeys", Localization.CardHotkeysTitle);

                // 英文模式下不得残留中文
                Assert.DoesNotContain("识别", Localization.LabelResultFontSize);
                Assert.DoesNotContain("快捷键", Localization.LabelControlPanelHotkey);
                Assert.DoesNotContain("卡片", Localization.TipFontScaling);
                Assert.DoesNotContain("托盘", Localization.BadgeTrayAction);
                Assert.Equal("Control Center", Localization.TrayMenuControlPanel);
                Assert.Equal("Restart", Localization.TrayMenuRestart);
            }
            finally
            {
                ConfigManager.Current.Language = prev;
            }
        }

        [Fact]
        public void ChineseLocalization_KeyItemsAreAccurate()
        {
            string prev = ConfigManager.Current.Language;
            try
            {
                ConfigManager.Current.Language = "zh-CN";
                Assert.False(Localization.IsEnglish);

                Assert.Equal("结果字号", Localization.LabelResultFontSize);
                Assert.Equal("控制中心快捷键", Localization.LabelControlPanelHotkey);
                Assert.Equal("仅作用于结果卡片，不改变 OCR 文本。", Localization.TipFontScaling);
                Assert.Equal("打开或关闭设置窗口", Localization.BadgeTrayAction);
                Assert.Equal("控制中心", Localization.TrayMenuControlPanel);
                Assert.Equal("重新启动", Localization.TrayMenuRestart);
            }
            finally
            {
                ConfigManager.Current.Language = prev;
            }
        }

        [Fact]
        public void ErrorCopy_IsShortAndFactual()
        {
            string prev = ConfigManager.Current.Language;
            try
            {
                ConfigManager.Current.Language = "zh-CN";
                // 错误文案不暴露异常文本、内部路径或绝对化隐私声明
                Assert.DoesNotContain("libs", Localization.MsgOcrInitFailed("boom"));
                Assert.DoesNotContain("boom", Localization.MsgOcrInitFailed("boom"));
                Assert.DoesNotContain("绝对隐私", Localization.AboutTagPrivacy);
                Assert.DoesNotContain("100%", Localization.AboutTagOffline);
                Assert.DoesNotContain("零网络", Localization.AboutTagPrivacy);
                Assert.Contains("GitHub", Localization.UpdateStatusReady);
            }
            finally
            {
                ConfigManager.Current.Language = prev;
            }
        }
    }
}
