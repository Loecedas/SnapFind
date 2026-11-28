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
                var modelCombo = ocrTab.FindName("OcrModelComboBox") as ComboBox;
                var paddleOptions = ocrTab.FindName("PaddleOptionsPanel") as FrameworkElement;
                var sourceRow = ocrTab.FindName("PaddleSourceRow") as FrameworkElement;
                var installRow = ocrTab.FindName("PaddleInstallRow") as FrameworkElement;
                var installButton = ocrTab.FindName("PaddleInstallButton") as Button;

                Assert.NotNull(engineCombo);
                Assert.NotNull(modelCombo);
                Assert.NotNull(paddleOptions);
                Assert.NotNull(sourceRow);
                Assert.NotNull(installRow);
                Assert.NotNull(installButton);
                Assert.Equal(2, modelCombo!.Items.Count);
                Assert.Equal("PP-OCRv6_tiny", ((ComboBoxItem)modelCombo.Items[0]).Tag?.ToString());
                Assert.Equal("PP-OCRv6_small", ((ComboBoxItem)modelCombo.Items[1]).Tag?.ToString());

                var initializing = typeof(SettingsWindow).GetField("_isInitializing", BindingFlags.NonPublic | BindingFlags.Instance);
                initializing!.SetValue(window, true);
                engineCombo!.SelectedIndex = 0;
                initializing.SetValue(window, false);
                window.UpdateOcrModelDisplay();

                Assert.Equal(Visibility.Collapsed, paddleOptions!.Visibility);
                Assert.Equal(Visibility.Collapsed, sourceRow!.Visibility);
                Assert.Equal(Visibility.Collapsed, installRow!.Visibility);

                initializing.SetValue(window, true);
                engineCombo.SelectedIndex = 1;
                initializing.SetValue(window, false);
                window.UpdateOcrModelDisplay();

                Assert.Equal(Visibility.Visible, paddleOptions.Visibility);
                Assert.Equal(Visibility.Visible, sourceRow.Visibility);
                Assert.Equal(Visibility.Visible, installRow.Visibility);
                Assert.NotNull(installButton!.Content);
            });
        }
    }
}
