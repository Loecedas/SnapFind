using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 主题令牌助手：有资源时贴宿主主题，资源缺失时必须静默回退（绝不能抛异常，
    /// 否则插件面板直接打不开）。
    /// </summary>
    public class PluginThemeTests
    {
        [Fact]
        public void ApplyMethods_DoNotThrow_WhenThemeResourcesAreMissing()
        {
            UiTestHost.RunOnSta(() =>
            {
                var app = UiTestHost.EnsureAppWithIcons();
                ResourceDictionary backup = app.Resources;

                // 模拟“宿主主题字典没加载/键名变了”的极端情况。
                app.Resources = new ResourceDictionary();
                try
                {
                    var window = new Window();
                    var card = new Border();
                    var input = new TextBox();
                    var primary = new Button();
                    var secondary = new Button();
                    var toggle = new CheckBox();
                    var label = new TextBlock();
                    var hint = new TextBlock();
                    var keycap = new Border();

                    PluginTheme.ApplyWindowChrome(window);
                    PluginTheme.ApplyCard(card);
                    PluginTheme.ApplyInput(input);
                    PluginTheme.ApplyPrimaryButton(primary);
                    PluginTheme.ApplySecondaryButton(secondary);
                    PluginTheme.ApplySwitch(toggle);
                    PluginTheme.ApplyLabel(label);
                    PluginTheme.ApplyHint(hint);
                    PluginTheme.ApplyKeycap(keycap);

                    // 不存在的键返回 null，而不是抛异常。
                    Assert.Null(PluginTheme.TryResource("SnapFind.NoSuchThemeKey"));
                    Assert.Null(PluginTheme.TryResource(null!));

                    // 静态回退：样式保持默认，不留下半套外观。
                    Assert.Null(primary.Style);
                    Assert.Null(secondary.Style);
                    Assert.Null(toggle.Style);
                    Assert.Equal(new Thickness(1), card.BorderThickness);
                    Assert.Equal(new CornerRadius(8), card.CornerRadius);
                    Assert.Equal(TextWrapping.Wrap, hint.TextWrapping);
                    Assert.Equal(new Thickness(1), keycap.BorderThickness);
                    Assert.Equal(new Thickness(6, 1, 6, 1), keycap.Padding);
                }
                finally
                {
                    app.Resources = backup;
                }
            });
        }

        [Fact]
        public void ApplyMethods_NullArguments_AreIgnored()
        {
            UiTestHost.RunOnSta(() =>
            {
                PluginTheme.ApplyWindowChrome(null!);
                PluginTheme.ApplyCard(null!);
                PluginTheme.ApplyInput(null!);
                PluginTheme.ApplyPrimaryButton(null!);
                PluginTheme.ApplySecondaryButton(null!);
                PluginTheme.ApplySwitch(null!);
                PluginTheme.ApplyLabel(null!);
                PluginTheme.ApplyHint(null!);
                PluginTheme.ApplyKeycap(null!);
            });
        }

        [Fact]
        public void ApplyMethods_UseHostResources_WhenPresent()
        {
            UiTestHost.RunOnSta(() =>
            {
                var app = UiTestHost.EnsureAppWithIcons();

                var window = new Window();
                var card = new Border();
                var input = new TextBox();
                var label = new TextBlock();
                var hint = new TextBlock();
                var primary = new Button();
                var toggle = new CheckBox();
                var keycap = new Border();

                PluginTheme.ApplyWindowChrome(window);
                PluginTheme.ApplyCard(card);
                PluginTheme.ApplyInput(input);
                PluginTheme.ApplyLabel(label);
                PluginTheme.ApplyHint(hint);
                PluginTheme.ApplyPrimaryButton(primary);
                PluginTheme.ApplySwitch(toggle);
                PluginTheme.ApplyKeycap(keycap);

                AssertSameBrush(app, "ThemeWindowBg", window.Background);
                AssertSameBrush(app, "CardBg", card.Background);
                AssertSameBrush(app, "BorderLight", card.BorderBrush);
                AssertSameBrush(app, "ThemeInputBg", input.Background);
                AssertSameBrush(app, "TextMain", label.Foreground);
                AssertSameBrush(app, "TextSecondary", hint.Foreground);

                AssertStyleMatches(app, "PrimaryButton", primary.Style);
                AssertStyleMatches(app, "FluentSwitchStyle", toggle.Style);
                AssertStyleMatches(app, "KeycapBorder", keycap.Style);
            });
        }

        private static void AssertStyleMatches(Application app, string key, Style? actual)
        {
            // 资源字典是否加载取决于测试宿主环境；加载了就要求引用同一个 Style，
            // 没加载则允许保持默认样式（这正是插件的静默回退）。
            object? expected = app.TryFindResource(key);
            if (expected == null) return;

            Assert.Same(expected, actual);
        }

        private static void AssertSameBrush(Application app, string key, Brush? actual)
        {
            object? expected = app.TryFindResource(key);
            Assert.NotNull(expected);
            Assert.Same(expected, actual);
        }
    }
}
