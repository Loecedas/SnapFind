using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// schema → 控件渲染：类型映射、默认值回退、enum 选项、visibleWhen 显隐、
    /// 改动落盘与校验失败不写入。
    /// </summary>
    public class PluginSettingsRendererTests
    {
        [Fact]
        public void Build_RendersEachType_WithSchemaDefaults()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "enabled",
                        Type = PluginSettingTypes.Bool,
                        Default = JsonSerializer.SerializeToElement(true)
                    },
                    new()
                    {
                        Key = "name",
                        Type = PluginSettingTypes.String,
                        Default = JsonSerializer.SerializeToElement("Snap")
                    },
                    new()
                    {
                        Key = "count",
                        Type = PluginSettingTypes.Number,
                        Min = 1,
                        Max = 10,
                        Default = JsonSerializer.SerializeToElement(5)
                    },
                    new()
                    {
                        Key = "mode",
                        Type = PluginSettingTypes.Enum,
                        Values = new List<string> { "fast", "precise" },
                        ValueLabels = new List<string> { "快速", "精确" },
                        Default = JsonSerializer.SerializeToElement("precise")
                    },
                    new()
                    {
                        Key = "apiKey",
                        Type = PluginSettingTypes.Secret
                    },
                    new()
                    {
                        Key = "captureKey",
                        Type = PluginSettingTypes.Hotkey,
                        DefaultGesture = "Control,Shift+B"
                    },
                    new()
                    {
                        Key = "notes",
                        Type = PluginSettingTypes.Text,
                        Multiline = true
                    }
                });

                var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                FrameworkElement root = renderer.Build();
                Assert.NotNull(root);

                var enabled = Assert.IsType<CheckBox>(renderer.ControlFor("enabled"));
                Assert.True(enabled.IsChecked);

                var name = Assert.IsType<TextBox>(renderer.ControlFor("name"));
                Assert.Equal("Snap", name.Text);
                Assert.Equal("Snap", renderer.TextValueFor("name"));
                Assert.NotNull(name.Style);

                // 任务 5 的宿主样式必须真实存在（颜色/边框由主题令牌驱动）。
                Assert.IsType<Style>(System.Windows.Application.Current!.TryFindResource("PluginTextBoxStyle"));
                Assert.IsType<Style>(System.Windows.Application.Current!.TryFindResource("PluginPasswordBoxStyle"));

                Assert.IsType<TextBox>(renderer.ControlFor("count"));
                Assert.Equal(5d, renderer.NumberValueFor("count"));

                var mode = Assert.IsType<ComboBox>(renderer.ControlFor("mode"));
                Assert.Equal(2, mode.Items.Count);
                Assert.Equal(1, mode.SelectedIndex);
                Assert.Equal(1, renderer.SelectedIndexFor("mode"));

                Assert.IsType<PasswordBox>(renderer.ControlFor("apiKey"));
                Assert.Equal("Control,Shift+B", renderer.TextValueFor("captureKey"));

                var notes = Assert.IsType<TextBox>(renderer.ControlFor("notes"));
                Assert.True(notes.AcceptsReturn);
                Assert.True(notes.MinHeight >= 72);
            });
        }

        [Fact]
        public void VisibleWhen_TogglesVisibility_WithoutRebuildingControls()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "showAdvanced",
                        Type = PluginSettingTypes.Bool,
                        Default = JsonSerializer.SerializeToElement(true)
                    },
                    new()
                    {
                        Key = "advanced",
                        Type = PluginSettingTypes.String,
                        VisibleWhen = "showAdvanced == true"
                    }
                });

                var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                renderer.Build();

                var toggle = Assert.IsType<CheckBox>(renderer.ControlFor("showAdvanced"));
                FrameworkElement advancedControl = renderer.ControlFor("advanced")!;
                Assert.Equal(Visibility.Visible, renderer.VisibilityFor("advanced"));

                toggle.IsChecked = false;
                Assert.Equal(Visibility.Collapsed, renderer.VisibilityFor("advanced"));

                toggle.IsChecked = true;
                Assert.Equal(Visibility.Visible, renderer.VisibilityFor("advanced"));

                // 显隐只改 Visibility，控件实例必须还是同一个（输入状态/焦点不丢）。
                Assert.Same(advancedControl, renderer.ControlFor("advanced"));
            });
        }

        [Fact]
        public void StoredValues_OverrideSchemaDefaults()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                store.SetValue("count", JsonSerializer.SerializeToElement(3));
                store.SetValue("mode", JsonSerializer.SerializeToElement("fast"));

                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "count",
                        Type = PluginSettingTypes.Number,
                        Default = JsonSerializer.SerializeToElement(9)
                    },
                    new()
                    {
                        Key = "mode",
                        Type = PluginSettingTypes.Enum,
                        Values = new List<string> { "fast", "precise" },
                        Default = JsonSerializer.SerializeToElement("precise")
                    }
                });

                var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                renderer.Build();

                Assert.Equal(3d, renderer.NumberValueFor("count"));
                Assert.Equal(0, renderer.SelectedIndexFor("mode"));
            });
        }

        [Fact]
        public void Changes_ArePersisted_ButInvalidValuesAreNotWritten()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "name",
                        Type = PluginSettingTypes.String,
                        Pattern = "^[a-z]+$",
                        ErrorMessage = "只能是小写字母"
                    },
                    new()
                    {
                        Key = "count",
                        Type = PluginSettingTypes.Number,
                        Min = 1,
                        Max = 10
                    },
                    new()
                    {
                        Key = "apiKey",
                        Type = PluginSettingTypes.Secret
                    }
                });

                var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                renderer.Build();

                var name = Assert.IsType<TextBox>(renderer.ControlFor("name"));
                name.Text = "abc";
                Assert.True(renderer.Flush());
                Assert.Equal("abc", store.GetValue<string>("name"));
                Assert.Equal(0, renderer.ErrorCount);

                // 校验失败：错误就地显示，且绝不覆盖已存值。
                name.Text = "ABC";
                Assert.Equal(1, renderer.ErrorCount);
                renderer.Flush();
                Assert.Equal("abc", store.GetValue<string>("name"));

                // 数字超范围同样不写入。
                var count = Assert.IsType<TextBox>(renderer.ControlFor("count"));
                count.Text = "99";
                Assert.Equal(2, renderer.ErrorCount);
                renderer.Flush();
                Assert.Null(store.GetValue<string>("count"));

                // 改回合法值后恢复保存。
                name.Text = "abcd";
                count.Text = "7";
                Assert.Equal(0, renderer.ErrorCount);
                Assert.True(renderer.Flush());
                Assert.Equal("abcd", store.GetValue<string>("name"));
                Assert.Equal(7, store.GetValue<int>("count"));

                // secret 走 DPAPI 容器，不写 settings.json。
                var secret = Assert.IsType<PasswordBox>(renderer.ControlFor("apiKey"));
                secret.Password = "s3cret";
                Assert.True(renderer.Flush());
                Assert.True(store.HasSecret("apiKey"));
                Assert.Equal("s3cret", store.GetSecret("apiKey"));
                Assert.DoesNotContain("s3cret", File.ReadAllText(store.SettingsPath));
            });
        }

        [Fact]
        public void ActionRow_RequiresRunner_AndPassesActionId()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "testButton",
                        Type = PluginSettingTypes.Action,
                        ActionId = "ping",
                        Label = "测试连接"
                    }
                });

                // 无 runner：不渲染。
                var hidden = new PluginSettingsRenderer(schema, store, isEnglish: false);
                hidden.Build();
                Assert.Null(hidden.ControlFor("testButton"));

                // 有 runner：渲染 30px 次要按钮，点击回传 ActionId。
                string? seen = null;
                var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false, actionId =>
                {
                    seen = actionId;
                    return true;
                });
                renderer.Build();

                var button = Assert.IsType<Button>(renderer.ControlFor("testButton"));
                Assert.Equal(30, button.Height);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("ping", seen);
            });
        }

        [Fact]
        public void HotkeySetting_InvokesRebinder_AndBlocksPersistenceOnFailure()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                store.SetValue("open", JsonSerializer.SerializeToElement("Control,Shift,A"));

                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "open",
                        Type = PluginSettingTypes.Hotkey,
                        Label = "快捷键"
                    }
                });

                bool allow = false;
                var renderer = new PluginSettingsRenderer(
                    schema,
                    store,
                    isEnglish: false,
                    actionRunner: null,
                    hotkeyRebinder: (_, _) => allow ? (true, null) : (false, "热键被占用"));
                renderer.Build();

                using var hwndSource = new System.Windows.Interop.HwndSource(
                    new System.Windows.Interop.HwndSourceParameters("test"));

                var border = Assert.IsType<Border>(renderer.ControlFor("open"));
                border.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                {
                    RoutedEvent = UIElement.MouseLeftButtonDownEvent
                });
                border.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                    System.Windows.Input.Keyboard.PrimaryDevice,
                    hwndSource,
                    0,
                    System.Windows.Input.Key.Back)
                {
                    RoutedEvent = UIElement.PreviewKeyDownEvent
                });

                Assert.False(renderer.Flush());
                Assert.True(renderer.HasErrors);
                Assert.Equal("Control,Shift,A", store.GetValue<string>("open"));

                allow = true;
                // 重新标脏并刷新，允许通过后应清错并写盘
                border.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                {
                    RoutedEvent = UIElement.MouseLeftButtonDownEvent
                });
                border.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                    System.Windows.Input.Keyboard.PrimaryDevice,
                    hwndSource,
                    0,
                    System.Windows.Input.Key.Back)
                {
                    RoutedEvent = UIElement.PreviewKeyDownEvent
                });
                Assert.True(renderer.Flush());
                Assert.False(renderer.HasErrors);
                Assert.Equal("", store.GetValue<string>("open"));
            });
        }

        [Fact]
        public void Renderer_Enum_UsesEnglishValueLabelsAndFallsBack()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new()
                    {
                        Key = "mode",
                        Type = PluginSettingTypes.Enum,
                        Values = new List<string> { "fast", "precise", "custom" },
                        ValueLabels = new List<string> { "快速", "精确" },
                        ValueLabelsEn = new List<string> { "Fast", "" },
                        Default = JsonSerializer.SerializeToElement("precise")
                    }
                });

                var enRenderer = new PluginSettingsRenderer(schema, store, isEnglish: true);
                enRenderer.Build();
                var enCombo = Assert.IsType<ComboBox>(enRenderer.ControlFor("mode"));
                Assert.Equal(3, enCombo.Items.Count);
                Assert.Equal("Fast", enCombo.Items[0]);
                Assert.Equal("精确", enCombo.Items[1]);
                Assert.Equal("custom", enCombo.Items[2]);
                Assert.Equal(1, enCombo.SelectedIndex);

                var zhRenderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                zhRenderer.Build();
                var zhCombo = Assert.IsType<ComboBox>(zhRenderer.ControlFor("mode"));
                Assert.Equal(3, zhCombo.Items.Count);
                Assert.Equal("快速", zhCombo.Items[0]);
                Assert.Equal("精确", zhCombo.Items[1]);
                Assert.Equal("custom", zhCombo.Items[2]);
                Assert.Equal(1, zhCombo.SelectedIndex);
            });
        }

        [Fact]
        public void ResolvePluginIconGeometry_SupportsGeoKeySvgPathAndFallback()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var fallback = SettingsWindow.ResolvePluginIconGeometry(null);
                var geoPlug = System.Windows.Application.Current!.TryFindResource("GeoPlug");
                Assert.Same(geoPlug, fallback);

                var geoLang = SettingsWindow.ResolvePluginIconGeometry("GeoLanguages");
                Assert.Same(System.Windows.Application.Current!.TryFindResource("GeoLanguages"), geoLang);

                var custom = SettingsWindow.ResolvePluginIconGeometry("M3 3 L21 3 L21 21 L3 21 Z");
                Assert.NotSame(geoPlug, custom);
                Assert.False(custom.IsEmpty());
                Assert.True(custom.IsFrozen);

                // 非法资源键或坏 SVG 路径应安全回退默认 GeoPlug
                Assert.Same(geoPlug, SettingsWindow.ResolvePluginIconGeometry("GeoNotExistIcon"));
                Assert.Same(geoPlug, SettingsWindow.ResolvePluginIconGeometry("invalid-svg-path-!!!"));
            });
        }

        [Fact]
        public void SensitivePlainField_ShowsGuidance_SecretFieldDoesNotWarn()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                using var temp = new TempRoot();
                var store = new PluginSettingsStore(temp.Path, "demo");
                var schema = new PluginSettingsSchema("demo", new List<PluginSettingDescriptor>
                {
                    new() { Key = "apiKey", Label = "API Key", Type = PluginSettingTypes.String },
                    new() { Key = "token", Label = "Token", Type = PluginSettingTypes.Secret },
                    new() { Key = "name", Label = "Name", Type = PluginSettingTypes.String }
                });

                Assert.True(PluginSettingsRenderer.LooksSensitivePlain(schema.Find("apiKey")!));
                Assert.False(PluginSettingsRenderer.LooksSensitivePlain(schema.Find("token")!));
                Assert.False(PluginSettingsRenderer.LooksSensitivePlain(schema.Find("name")!));

                var renderer = new PluginSettingsRenderer(schema, store, isEnglish: false);
                FrameworkElement root = renderer.Build();
                var texts = new List<string>();
                CollectTexts(root, texts);

                Assert.Contains(texts, t => t.Contains("DPAPI", StringComparison.Ordinal));
                Assert.Contains(texts, t => t.Contains("疑似密钥字段", StringComparison.Ordinal));
            });
        }

        private static void CollectTexts(DependencyObject node, List<string> texts)
        {
            if (node is TextBlock tb && !string.IsNullOrEmpty(tb.Text)) texts.Add(tb.Text);
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
                CollectTexts(System.Windows.Media.VisualTreeHelper.GetChild(node, i), texts);
        }

        [Fact]
        public void PluginManifest_Icon_DeserializesAndDefaultsToNull()
        {
            var withIcon = JsonSerializer.Deserialize<PluginManifest>(
                """{"id":"a","icon":"M0 0 L10 10"}""",
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            Assert.Equal("M0 0 L10 10", withIcon.Icon);

            var withoutIcon = JsonSerializer.Deserialize<PluginManifest>(
                """{"id":"b"}""",
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            Assert.Null(withoutIcon.Icon);
        }

        private sealed class TempRoot : IDisposable
        {
            public TempRoot()
            {
                Path = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(), "SnapFindTests", "plugin-settings-renderer", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public void Dispose()
            {
                try { Directory.Delete(Path, recursive: true); } catch { }
            }
        }
    }
}
