using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;
using SnapFind.Plugin.Testing;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 插件的"第 4 关（视觉）+ 第 5 关（行为）"机械化样板。
    ///
    /// 这里用到的每一条断言，都对应 SKILL.md / wpf-pitfalls.md 里曾经靠人眼抓到的坑：
    /// 行写成 StackPanel、开关没贴右边、切英文不刷新、配置没落盘、停用后热键还在响。
    ///
    /// 插件作者把它复制到自己的 `*.Tests` 工程里，把 SamplePlugin 换成自己的插件即可。
    /// </summary>
    public class PluginTestHostTests
    {
        // ─────────────── 被测插件：与 plugin-starter 同构的最小实现 ───────────────

        public sealed class SampleConfig
        {
            public bool Enabled { get; set; } = true;
        }

        public sealed class SamplePlugin : IPlugin, ITextTransform, IUiContribution
        {
            private IHostServices _host = null!;
            private SampleConfig _config = new();
            private readonly List<Action> _textUpdaters = new();

            public StackPanel? Section { get; private set; }

            public TextBlock? Label { get; private set; }

            public CheckBox? Toggle { get; private set; }

            public PluginManifest Manifest { get; } = new()
            {
                Id = "sample",
                Name = "示例",
                Version = "1.0.0",
                Entry = "Sample.dll",
                ApiVersion = 2,
                Permissions = new List<string> { "config" }
            };

            private bool IsEnglish => _host.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

            private string L(string zh, string en) => IsEnglish ? en : zh;

            public Task InitializeAsync(IHostServices host)
            {
                _host = host;
                _config = host.LoadPluginConfig<SampleConfig>() ?? new SampleConfig();
                host.OnLanguageChanged(_ =>
                {
                    foreach (Action update in _textUpdaters) update();
                });
                return Task.CompletedTask;
            }

            public Task ActivateAsync()
            {
                _open = _host.RegisterHotkeyEx("open", "Control,Shift+Y", () => { });
                return Task.CompletedTask;
            }

            public Task DeactivateAsync()
            {
                _open?.Dispose();
                _open = null;
                return Task.CompletedTask;
            }

            private IHotkeyHandle? _open;

            public void Dispose() { }

            // ── ITextTransform ──
            string ITextTransform.Id => "sample.upper";

            string ITextTransform.DisplayName => L("转大写", "Upper case");

            Task<string> ITextTransform.TransformAsync(string text, TextTransformContext context)
                => Task.FromResult((text ?? "").ToUpperInvariant());

            // ── IUiContribution ──
            FrameworkElement? IUiContribution.CreateOcrPanel(System.Windows.Controls.TextBox resultTextBox) => null;

            FrameworkElement? IUiContribution.CreateSettingsSection() => null;

            bool IUiContribution.HasSettingsDialog => true;

            void IUiContribution.ShowSettingsDialog() { }

            /// <summary>与宿主同类窗口一致的设置区：两列行 + 主题令牌 + 插件自带开关模板。</summary>
            public StackPanel BuildSection()
            {
                var section = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };

                var row = new Grid { Margin = new Thickness(0, 0, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var texts = new StackPanel { Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
                var label = new TextBlock { FontSize = 12 };
                label.SetResourceReference(TextBlock.ForegroundProperty, "TextMain");
                var hint = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                texts.Children.Add(label);
                texts.Children.Add(hint);
                row.Children.Add(texts);

                var toggle = new CheckBox { IsChecked = _config.Enabled, VerticalAlignment = VerticalAlignment.Center };
                toggle.Checked += (_, _) => Persist(true);
                toggle.Unchecked += (_, _) => Persist(false);
                Grid.SetColumn(toggle, 1);
                row.Children.Add(toggle);

                var meta = new TextBlock { FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
                meta.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

                void ApplyText()
                {
                    label.Text = L("示例开关", "Sample switch");
                    hint.Text = L("打开后执行示例逻辑。", "Runs the sample logic while on.");
                    meta.Text = L("修改会自动保存。", "Changes are saved automatically.");
                }

                ApplyText();
                _textUpdaters.Add(ApplyText);

                section.Children.Add(row);
                section.Children.Add(meta);

                Section = section;
                Label = label;
                Toggle = toggle;
                return section;
            }

            private void Persist(bool enabled)
            {
                _config.Enabled = enabled;
                _host.SavePluginConfig(_config);
            }
        }

        private static (SamplePlugin plugin, TestHostServices host) CreatePlugin(string language = "zh-CN")
        {
            var host = new TestHostServices(permissions: new[] { "config" }, language: language);
            var plugin = new SamplePlugin();
            plugin.InitializeAsync(host).GetAwaiter().GetResult();
            return (plugin, host);
        }

        // ───────────────────────── 第 5 关：行为 ─────────────────────────

        [Fact]
        public async Task Transform_Runs_On_Real_Input()
        {
            var (plugin, host) = CreatePlugin();
            string output = await ((ITextTransform)plugin).TransformAsync("snapfind 截图", new TextTransformContext { Source = "single" });
            Assert.Equal("SNAPFIND 截图", output);
            Assert.False(host.Disposed);
        }

        [Fact]
        public void Config_Is_Written_To_Disk()
        {
            var (plugin, host) = CreatePlugin();

            PluginTestHost.Run(() =>
            {
                plugin.BuildSection();
                // 模拟用户点开关：真实控件事件 → 真实写盘
                plugin.Toggle!.IsChecked = false;
            });

            Assert.Contains("config", host.SavedConfigs);
            string? json = host.ReadConfigFile("config");
            Assert.NotNull(json);
            Assert.Contains("\"Enabled\": false", json);

            // 新宿主读同一目录：持久化真的过去了，不是只存在内存里
            var reloaded = new TestHostServices(host.Root, permissions: new[] { "config" });
            Assert.NotNull(reloaded.LoadPluginConfig<SampleConfig>());
            Assert.False(reloaded.LoadPluginConfig<SampleConfig>()!.Enabled);
        }

        [Fact]
        public void Language_Switch_Repaints_Text()
        {
            var (plugin, host) = CreatePlugin("zh-CN");

            PluginTestHost.Run(() =>
            {
                plugin.BuildSection();
                Assert.Equal("示例开关", plugin.Label!.Text);

                host.SetLanguage("en-US");

                Assert.Equal("Sample switch", plugin.Label!.Text);           // 界面文字跟着变
                Assert.Equal("Upper case", ((ITextTransform)plugin).DisplayName); // 能力名也跟着变
            });
        }

        [Fact]
        public async Task Undeclared_Permission_Throws()
        {
            var host = new TestHostServices(permissions: new[] { "config" }); // 没有 clipboard
            Assert.NotNull(host.Commands);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Commands!.SetClipboardTextAsync("x"));
        }

        [Fact]
        public async Task Activate_Registers_And_Deactivate_Releases_Hotkeys()
        {
            var (plugin, host) = CreatePlugin();
            await plugin.ActivateAsync();
            Assert.NotEmpty(host.GetRegisteredHotkeys());

            await plugin.DeactivateAsync();
            Assert.All(host.GetRegisteredHotkeys(), b => Assert.False(b.IsRegistered));
        }

        // ───────────────────────── 第 4 关：视觉（几何 + 渲染） ─────────────────────────

        [Fact]
        public void Settings_Row_Is_Two_Columns_And_Switch_Sits_At_Right_Edge()
        {
            var (plugin, _) = CreatePlugin();

            // 铁律：WPF 控件必须在 Run 里创建（xunit 的线程不是 STA）。
            PluginTestHost.Run(() =>
            {
                StackPanel section = plugin.BuildSection();
                PluginTestHost.Layout(section, width: 420);

                FrameworkElement texts = (FrameworkElement)((Grid)section.Children[0]).Children[0];
                var toggle = plugin.Toggle!;

                TestGeometry.AssertTwoColumnRow(section, texts, toggle, paddingRight: 0);
                TestGeometry.AssertNoOverlap(section, texts, toggle);
            });
        }

        [Fact]
        public void Settings_Section_Renders_Ink_Not_A_Blank_Image()
        {
            var (plugin, _) = CreatePlugin();

            PluginTestHost.Run(() =>
            {
                StackPanel section = plugin.BuildSection();
                var bitmap = PluginTestHost.Render(section, width: 420);
                TestGeometry.AssertHasInk(bitmap);

                var ink = TestGeometry.InkBounds(bitmap);
                Assert.NotNull(ink);
                Assert.True(ink!.Value.X < 4, $"文字应从左边距开始，实际 X={ink.Value.X}");
                Assert.True(ink.Value.Y < 16, $"文字应从顶部附近开始，实际 Y={ink.Value.Y}");
                // 开关在右侧：墨迹必须延伸到右半部分，否则说明开关没排进去或不可见
                Assert.True(ink.Value.X + ink.Value.Width > 420 * 0.5,
                    $"墨迹宽度只到 {ink.Value.X + ink.Value.Width}，右侧开关没有渲染出来");
            });
        }

        // ───────────────────────── 打包产物（不是源码工程） ─────────────────────────

        [Fact]
        public void Loading_A_Directory_Without_Manifest_Fails_Loudly()
        {
            string empty = Path.Combine(Path.GetTempPath(), "snapfind-pth", "empty-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(empty);
            var ex = Assert.ThrowsAny<Exception>(() => PluginPackage.Load(empty));
            Assert.Contains("plugin.json", ex.Message);
        }

        [Fact]
        public async Task Packaged_Dist_Loads_And_Runs_If_Present()
        {
            // 用法：set SNAPFIND_PLUGIN_DIST=...\dist  然后 dotnet test
            string? dist = Environment.GetEnvironmentVariable("SNAPFIND_PLUGIN_DIST");
            if (string.IsNullOrWhiteSpace(dist) || !Directory.Exists(dist)) return;

            using var package = PluginPackage.Load(dist);
            await package.InitializeAndActivateAsync();

            Assert.False(string.IsNullOrWhiteSpace(package.Manifest.Id));
            if (package.Plugin is ITextTransform transform)
            {
                string output = await transform.TransformAsync("abc", new TextTransformContext());
                Assert.NotNull(output);
            }
            await package.DeactivateAndDisposeAsync();
        }
    }
}
