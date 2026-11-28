using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace SnapFind.Tests
{
    public class LocalizationRegressionTests
    {
        /// <summary>
        /// 测试宿主不会加载 App.xaml，需手动把共享图标资源字典合并进来，
        /// 否则 SettingsWindow 里的 StaticResource Geo* 解析失败。
        /// </summary>
        private static Application EnsureAppWithIcons()
        {
            var field = typeof(Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic);
            field?.SetValue(null, typeof(SnapFind.App).Assembly);
            var app = Application.Current ?? new Application();
            if (!app.Resources.Contains("GeoGrid"))
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/SnapFind.Ui;component/Theme/Icons.xaml")
                });
            }
            if (!app.Resources.Contains("TextMain"))
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/SnapFind.Ui;component/Theme/SettingsResources.xaml")
                });
            }
            App.ApplyTheme();
            return app;
        }

        private static void RunOnSta(Action action)
        {
            Exception? captured = null;
            var thread = new System.Threading.Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { captured = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (captured != null) throw captured;
        }

        private static T? FindVisualAncestor<T>(DependencyObject? node) where T : DependencyObject
        {
            while (node != null)
            {
                node = VisualTreeHelper.GetParent(node);
                if (node is T match) return match;
            }
            return null;
        }


        private static string[] GetTextBlockNames(object? root)
        {
            var names = new List<string>();
            if (root is not DependencyObject node) return names.ToArray();
            if (node is TextBlock textBlock) names.Add(textBlock.Name);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                names.AddRange(GetTextBlockNames(VisualTreeHelper.GetChild(node, i)));
            }
            return names.ToArray();
        }
        private static TextBlock? GetTextBlock(Window window, string field)
        {
            var info = typeof(SettingsWindow).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
            if (info?.GetValue(window) is TextBlock direct) return direct;

            foreach (string tabName in new[] { "GeneralTab", "HotkeysTab", "CaptureTab", "OcrTab", "PluginsTab", "AboutTab" })
            {
                if (window.FindName(tabName) is FrameworkElement tab)
                {
                    var tabInfo = tab.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
                    if (tabInfo?.GetValue(tab) is TextBlock text) return text;
                }
            }

            return null;
        }


        [Fact]
        public void SettingsWindow_ApplyLocalization_SwitchesToEnglishAndBack()
        {
            RunOnSta(() =>
            {
                EnsureAppWithIcons();

                string previousLanguage = ConfigManager.Current.Language;
                try
                {
                    var window = new SettingsWindow();
                    ConfigManager.Current.Language = "en-US";
                    window.ApplyLocalization();

                    Assert.Equal("SnapFind Settings", GetTextBlock(window, "WindowTitleText")?.Text);
                    Assert.Equal("General", GetTextBlock(window, "LabelRadioGeneral")?.Text);
                    Assert.Equal("Capture & OCR", GetTextBlock(window, "LabelRadioCapture")?.Text);
                    Assert.Equal("OCR & Language", GetTextBlock(window, "LabelRadioOcr")?.Text);
                    Assert.Equal("Extensions", GetTextBlock(window, "LabelRadioPlugins")?.Text);
                    Assert.Equal("About", GetTextBlock(window, "LabelRadioAbout")?.Text);
                    Assert.Equal("OCR engine", GetTextBlock(window, "LabelOcrEngineText")?.Text);
                    Assert.Equal("PaddleOCR model", GetTextBlock(window, "LabelOcrModelText")?.Text);
                    Assert.Equal("Download source", GetTextBlock(window, "LabelPaddleSourceText")?.Text);
                    Assert.Equal("Runtime status", GetTextBlock(window, "LabelPaddleStatusText")?.Text);
                    Assert.Equal("Install location", GetTextBlock(window, "LabelPaddlePathText")?.Text);

                    foreach (string name in new[]
                    {
                        "WindowTitleText", "LabelRadioGeneral", "LabelRadioCapture", "LabelRadioOcr", "LabelRadioPlugins",
                        "LabelRadioAbout", "CardEngineTitleText",
                        "CardEngineDescText", "CardHotkeysTitleText", "CardHotkeysDescText", "PluginsTitleText",
                        "PluginsDescText", "AboutBrandTitleText", "LabelOcrEngineText", "LabelOcrModelText",
                        "LabelPaddleSourceText", "LabelPaddleStatusText", "LabelPaddlePathText",
                        "LabelLanguageText", "LabelSearchEngineText", "LabelResultFontSizeText"
                    })
                    {
                        string? text = GetTextBlock(window, name)?.Text;
                        Assert.False(string.IsNullOrEmpty(text), $"{name} 不应为空");
                        Assert.DoesNotContain("设置", text);
                        Assert.DoesNotContain("插件", text);
                        Assert.DoesNotContain("关于", text);
                        Assert.DoesNotContain("识别", text);
                    }

                    ConfigManager.Current.Language = "zh-CN";
                    window.ApplyLocalization();

                    Assert.Equal("SnapFind 设置", GetTextBlock(window, "WindowTitleText")?.Text);
                    Assert.Equal("通用", GetTextBlock(window, "LabelRadioGeneral")?.Text);
                    Assert.Equal("截图与识别", GetTextBlock(window, "LabelRadioCapture")?.Text);
                    Assert.Equal("OCR 与语言", GetTextBlock(window, "LabelRadioOcr")?.Text);
                    Assert.Equal("扩展插件", GetTextBlock(window, "LabelRadioPlugins")?.Text);
                    Assert.Equal("关于", GetTextBlock(window, "LabelRadioAbout")?.Text);
                    Assert.Equal("OCR 引擎", GetTextBlock(window, "LabelOcrEngineText")?.Text);
                    Assert.Equal("PaddleOCR 模型", GetTextBlock(window, "LabelOcrModelText")?.Text);
                }
                finally
                {
                    ConfigManager.Current.Language = previousLanguage;
                }
            });
        }

        [Fact]
        public void SettingsWindow_HasSixSingleVersionNavigationPages()
        {
            RunOnSta(() =>
            {
                EnsureAppWithIcons();

                var window = new SettingsWindow();
                Assert.NotNull(window.FindName("PanelPreferences"));
                var generalTab = window.FindName("GeneralTab") as GeneralTab;
                var hotkeysTab = window.FindName("HotkeysTab") as HotkeysTab;
                var captureTab = window.FindName("CaptureTab") as CaptureTab;
                var ocrTab = window.FindName("OcrTab") as OcrTab;
                var pluginsTab = window.FindName("PluginsTab") as PluginsTab;
                var aboutTab = window.FindName("AboutTab") as AboutTab;
                Assert.NotNull(generalTab);
                Assert.NotNull(hotkeysTab);
                Assert.NotNull(captureTab);
                Assert.NotNull(ocrTab);
                Assert.NotNull(pluginsTab);
                Assert.NotNull(aboutTab);
                Assert.NotNull(generalTab!.FindName("PanelGeneral"));
                Assert.NotNull(hotkeysTab!.FindName("PanelHotkeys"));
                Assert.NotNull(captureTab!.FindName("PanelCapture"));
                Assert.NotNull(ocrTab!.FindName("PanelOcr"));
                Assert.NotNull(pluginsTab!.FindName("PanelPlugins"));
                Assert.NotNull(aboutTab!.FindName("PanelAbout"));
                Assert.DoesNotContain("UpdateReleaseNotesTitleText", GetTextBlockNames(aboutTab.FindName("PanelAbout")));
                Assert.NotNull(aboutTab.FindName("AboutDiagSystemArchLabel"));
                Assert.NotNull(aboutTab.FindName("AboutDiagInferenceLabel"));
                Assert.NotNull(aboutTab.FindName("AboutDiagModelsDirLabel"));
                Assert.NotNull(aboutTab.FindName("AboutDiagRuntimeLabel"));
                Assert.NotNull(aboutTab.FindName("AboutDiagHwAccelLabel"));
                Assert.NotNull(aboutTab.FindName("AboutDiagConfigPathLabel"));
                Assert.Null(window.FindName("PanelNotifications"));
            });
        }

        [Fact]
        public void SettingsWindow_CaptureAndOcrPanels_AreSeparatePages()
        {
            RunOnSta(() =>
            {
                EnsureAppWithIcons();

                var window = new SettingsWindow("capture");
                var captureTab = window.FindName("CaptureTab") as CaptureTab;
                var capPanel = captureTab?.FindName("PanelCapture") as Grid;

                Assert.NotNull(capPanel);
                Assert.Equal(Visibility.Visible, captureTab!.Visibility);
                Assert.NotNull(captureTab!.FindName("AutoCopyCheckBox"));
                Assert.NotNull(captureTab.FindName("DoNotOpenEditWindowCheckBox"));
                Assert.NotNull(captureTab.FindName("MultiRegionCheckBox"));
                Assert.NotNull(captureTab.FindName("AutoTranslateOcrCheckBox"));

                var ocr = new SettingsWindow("ocr");
                var ocrTab = ocr.FindName("OcrTab") as OcrTab;
                var ocrPanel = ocrTab?.FindName("PanelOcr") as Grid;
                Assert.NotNull(ocrPanel);
                Assert.Equal(Visibility.Visible, ocrTab!.Visibility);
                Assert.NotNull(ocrTab!.FindName("OcrEngineComboBox"));
                Assert.NotNull(ocrTab.FindName("OcrModelComboBox"));
            });
        }

        [Theory]
        [InlineData("Привет мир", true)]
        [InlineData("Hello 汉字", false)]
        [InlineData("纯中文文本", false)]
        [InlineData("", false)]
        public void ContainsCyrillic_DetectsCyrillicOnly(string text, bool expected)
        {
            var method = typeof(OcrHelper).GetMethod("ContainsCyrillic", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            bool actual = (bool)method!.Invoke(null, new object?[] { text })!;
            Assert.Equal(expected, actual);
        }
    }
}
