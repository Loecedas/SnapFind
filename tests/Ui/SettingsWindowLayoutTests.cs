using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace SnapFind.Tests
{
    public class SettingsWindowLayoutTests
    {
        [Fact]
        public void SettingsWindow_Preferences_UsesScrollablePageStructure()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var win = new SettingsWindow("settings");
                var preferences = win.FindName("PanelPreferences") as Grid;
                var generalTab = win.FindName("GeneralTab") as GeneralTab;
                var general = generalTab?.Content as Grid;
                var saveButton = win.FindName("SettingsSaveButton") as Button;
                var footerStatus = win.FindName("TipSaveConfigPromptText") as TextBlock;

                Assert.NotNull(preferences);
                Assert.NotNull(generalTab);
                Assert.NotNull(general);
                Assert.Null(saveButton);
                Assert.NotNull(footerStatus);
                Assert.True(general!.Children.Count > 0);
                var scroll = Assert.IsType<ScrollViewer>(general.Children[0]);
                Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
                Assert.True(preferences!.Children.Count >= 4);
                Assert.Same(generalTab, preferences.Children[0]);
            });
        }

        [Fact]
        public void SettingsWindow_PaddleOcrOptions_AreOptionalAndSelectable()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var window = new SettingsWindow("ocr");
                var ocrTab = window.FindName("OcrTab") as OcrTab;
                Assert.NotNull(ocrTab);
                var engineCombo = ocrTab!.FindName("OcrEngineComboBox") as ComboBox;
                var rapidPanel = ocrTab.FindName("PanelRapidModel") as FrameworkElement;
                var rapidCombo = ocrTab.FindName("RapidModelComboBox") as ComboBox;
                var paddleCombo = ocrTab.FindName("PaddleModelComboBox") as ComboBox;
                var paddlePanel = ocrTab.FindName("PaddleOptionsPanel") as FrameworkElement;
                var sourceRow = ocrTab.FindName("PaddleSourceRow") as FrameworkElement;
                var installButton = ocrTab.FindName("PaddleInstallButton") as Button;

                Assert.NotNull(engineCombo);
                Assert.NotNull(rapidPanel);
                Assert.NotNull(rapidCombo);
                Assert.NotNull(paddleCombo);
                Assert.NotNull(paddlePanel);
                Assert.NotNull(sourceRow);
                Assert.NotNull(installButton);

                // 两个下拉各自属于一个引擎区块，选项相同但互不影响
                foreach (var combo in new[] { rapidCombo!, paddleCombo! })
                {
                    Assert.Equal(2, combo.Items.Count);
                    Assert.Equal("PP-OCRv6_tiny", ((ComboBoxItem)combo.Items[0]).Tag?.ToString());
                    Assert.Equal("PP-OCRv6_small", ((ComboBoxItem)combo.Items[1]).Tag?.ToString());
                }

                var initializing = typeof(SettingsWindow).GetField("_isInitializing", BindingFlags.NonPublic | BindingFlags.Instance);
                initializing!.SetValue(window, true);
                engineCombo!.SelectedIndex = 0;
                initializing.SetValue(window, false);
                window.UpdateOcrModelDisplay();

                // RapidOCR：只显示 Rapid 区块，Paddle 区块（含下载源/安装位置/按钮）整块塌陷
                Assert.Equal(Visibility.Visible, rapidPanel!.Visibility);
                Assert.Equal(Visibility.Collapsed, paddlePanel!.Visibility);
                // 按钮/下拉都住在各自区块里：区块塌陷 = 整块不参与布局（不是透明）
                Assert.True(paddlePanel.IsAncestorOf(installButton!));

                initializing.SetValue(window, true);
                engineCombo.SelectedIndex = 1;
                initializing.SetValue(window, false);
                window.UpdateOcrModelDisplay();

                // PaddleOCR：反过来——Rapid 区块整块塌陷，Paddle 区块与下载源/安装位置出现
                Assert.Equal(Visibility.Collapsed, rapidPanel.Visibility);
                Assert.Equal(Visibility.Visible, paddlePanel.Visibility);
                Assert.Equal(Visibility.Visible, sourceRow.Visibility);
                Assert.True(paddlePanel.IsAncestorOf(sourceRow));
                Assert.NotNull(installButton.Content);
            });
        }
    }
}
