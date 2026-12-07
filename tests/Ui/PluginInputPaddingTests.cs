using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 插件设置页输入框：控件 Padding 只能经 <c>PART_ContentHost</c> 生效一次，
    /// 空框时的占位符 hint 也要和框内文字首像素对齐。
    /// 模板里的 Border 再绑一次 Padding 就是双份内边距（视觉内缩 23px 而不是 13px）。
    /// </summary>
    public class PluginInputPaddingTests
    {
        /// <summary>TextBoxView 在 ContentHost 里还有 2px 固定内缩，不在 Padding 里。</summary>
        private const double TextBoxViewInset = 2;

        [Theory]
        [InlineData("PluginTextBoxStyle")]
        [InlineData("PluginPasswordBoxStyle")]
        public void Padding_Is_Applied_Once(string styleKey)
        {
            UiTestHost.RunOnSta(() =>
            {
                var app = UiTestHost.EnsureAppWithIcons();
                Control box = styleKey == "PluginPasswordBoxStyle"
                    ? new PasswordBox { Password = "abc" }
                    : new TextBox { Text = "abc" };

                var style = Assert.IsType<Style>(app.TryFindResource(styleKey));
                box.Style = style;
                box.Width = 300;

                box.Measure(new Size(300, double.PositiveInfinity));
                box.Arrange(new Rect(0, 0, 300, box.DesiredSize.Height));
                box.ApplyTemplate();

                var border = Assert.IsType<Border>(box.Template.FindName("border", box));
                var host = Assert.IsType<ScrollViewer>(box.Template.FindName("PART_ContentHost", box));

                // 控件上的 10px 由 WPF 自己写到 ContentHost；Border 必须保持 0。
                Assert.Equal(10, host.Padding.Left, 3);
                Assert.Equal(0, border.Padding.Left, 3);
            });
        }

        [Fact]
        public void Placeholder_Hint_Aligns_With_TextBox_Text()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                string root = Path.Combine(Path.GetTempPath(), "snapfind-tests", Guid.NewGuid().ToString("N"));
                try
                {
                    var store = new PluginSettingsStore(root, "demo");
                    var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                    {
                        new()
                        {
                            Key = "path",
                            Type = PluginSettingTypes.String,
                            Placeholder = "C:\\Users\\me\\Desktop"
                        }
                    });

                    var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                    renderer.Build();

                    var textBox = Assert.IsType<TextBox>(renderer.ControlFor("path"));
                    var host = Assert.IsType<Grid>(textBox.Parent);
                    var hint = Assert.Single(host.Children.OfType<TextBlock>());

                    // 框内文字首像素 = 边框 + Padding + TextBoxView 内缩；hint 必须落在同一列。
                    double expected = textBox.BorderThickness.Left + textBox.Padding.Left + TextBoxViewInset;
                    Assert.Equal(expected, hint.Margin.Left, 3);
                    Assert.Equal(expected, hint.Margin.Right, 3);
                }
                finally
                {
                    if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
                }
            });
        }
    }
}
