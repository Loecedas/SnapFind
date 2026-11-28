using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 宿主卡片热键行相关回归：多条热键按清单顺序渲染、各自独立持久化、
    /// 改键后指纹变化触发重建、保存热键只走无副作用的重绑路径。
    /// </summary>
    public class PluginHotkeyCardTests
    {
        private const string TranslationId = "SnapFind.Plugin.Translation";

        private static PluginManifest TwoHotkeyManifest() => new()
        {
            Id = TranslationId,
            Hotkeys =
            {
                new PluginHotkeyDeclaration
                {
                    Id = "open-translator",
                    Default = "Control,Alt,Shift,T",
                    Description = "打开翻译窗口",
                    DescriptionEn = "Open translator"
                },
                new PluginHotkeyDeclaration
                {
                    Id = "translate-selection",
                    Default = "Control,Alt,Shift,Y",
                    Description = "划词翻译",
                    DescriptionEn = "Translate selection"
                }
            }
        };

        private sealed class FakePlugin : IPlugin
        {
            public FakePlugin(PluginManifest manifest) { Manifest = manifest; }
            public PluginManifest Manifest { get; }
            public Task InitializeAsync(IHostServices host) => Task.CompletedTask;
            public Task ActivateAsync() => Task.CompletedTask;
            public Task DeactivateAsync() => Task.CompletedTask;
            public void Dispose() { }

            /// <summary>插件是否接受宿主改写；false 时宿主不得持久化新手势。</summary>
            public bool AcceptRebind { get; set; } = true;

            /// <summary>记录宿主下发的每次重绑（id + 手势），用于断言链路按 id 触达。</summary>
            public List<(string Id, string Gesture)> RebindCalls { get; } = new();

            public bool TryRebindHotkey(string id, string gesture)
            {
                RebindCalls.Add((id, gesture));
                return AcceptRebind;
            }
        }

        private static LoadedPluginInstance MakeInstance(PluginManifest manifest)
            => new LoadedPluginInstance(manifest, new FakePlugin(manifest), null!, "");

        private static List<PluginHotkeyInfo> InvokeBuildHotkeys(PluginManifest manifest, LoadedPluginInstance instance)
        {
            var method = typeof(PluginManager).GetMethod("BuildPluginHotkeys",
                BindingFlags.NonPublic | BindingFlags.Static)!;
            return (List<PluginHotkeyInfo>)method.Invoke(null, new object[] { manifest, instance })!;
        }

        [Fact]
        public void Card_RendersAllDeclaredHotkeys_InManifestOrder_WithLocaleDescription()
        {
            string oldModifiers = ConfigManager.Current.TranslateHotkeyModifiers;
            string oldKey = ConfigManager.Current.TranslateHotkeyKey;
            var oldMap = new Dictionary<string, string>(
                ConfigManager.Current.PluginHotkeyGestures, StringComparer.OrdinalIgnoreCase);
            try
            {
                // 隔离本机已有配置：主热键走 legacy 字段，第二条回退清单默认值。
                ConfigManager.Current.TranslateHotkeyModifiers = "Control,Alt,Shift";
                ConfigManager.Current.TranslateHotkeyKey = "T";
                ConfigManager.Current.PluginHotkeyGestures.Clear();

                var manifest = TwoHotkeyManifest();

                List<PluginHotkeyInfo> rows = InvokeBuildHotkeys(manifest, MakeInstance(manifest));

                Assert.Equal(2, rows.Count);
                Assert.Equal("open-translator", rows[0].Id);
                Assert.Equal("translate-selection", rows[1].Id);
                Assert.Equal("Control,Alt,Shift,T", rows[0].Gesture);
                // 第二条无持久值时回退清单默认值，不被 legacy 主热键字段污染。
                Assert.Equal("Control,Alt,Shift,Y", rows[1].Gesture);
                Assert.Equal("打开翻译窗口", rows[0].Description);
                Assert.Equal("划词翻译", rows[1].Description);
            }
            finally
            {
                ConfigManager.Current.TranslateHotkeyModifiers = oldModifiers;
                ConfigManager.Current.TranslateHotkeyKey = oldKey;
                ConfigManager.Current.PluginHotkeyGestures.Clear();
                foreach (KeyValuePair<string, string> kv in oldMap)
                {
                    ConfigManager.Current.PluginHotkeyGestures[kv.Key] = kv.Value;
                }
            }
        }

        [Fact]
        public void PersistedHotkeys_StoredPerId_ChangingOneDoesNotResetOther()
        {
            var oldMap = new Dictionary<string, string>(
                ConfigManager.Current.PluginHotkeyGestures, StringComparer.OrdinalIgnoreCase);
            string oldModifiers = ConfigManager.Current.TranslateHotkeyModifiers;
            string oldKey = ConfigManager.Current.TranslateHotkeyKey;
            Dictionary<string, LoadedPluginInstance>? loaded = null;

            try
            {
                ConfigManager.Current.PluginHotkeyGestures.Clear();

                var manifest = TwoHotkeyManifest();
                var instance = MakeInstance(manifest);
                var field = typeof(PluginManager).GetField("_loadedPlugins",
                    BindingFlags.NonPublic | BindingFlags.Static)!;
                loaded = (Dictionary<string, LoadedPluginInstance>)field.GetValue(null)!;
                loaded[TranslationId] = instance;

                var r1 = PluginManager.TrySetPluginHotkey(TranslationId, "open-translator", "Control,Alt,Shift,T");
                var r2 = PluginManager.TrySetPluginHotkey(TranslationId, "translate-selection", "Control,Alt,Shift,Y");
                Assert.True(r1.Ok, r1.Error);
                Assert.True(r2.Ok, r2.Error);

                var map = ConfigManager.Current.PluginHotkeyGestures;
                Assert.Equal("Control,Alt,Shift,T", map[TranslationId + "|open-translator"]);
                Assert.Equal("Control,Alt,Shift,Y", map[TranslationId + "|translate-selection"]);
                // 主热键同步 legacy 字段；第二条不写 legacy。
                Assert.Equal("T", ConfigManager.Current.TranslateHotkeyKey);

                // 改第一条，第二条必须保持不变。
                var r3 = PluginManager.TrySetPluginHotkey(TranslationId, "open-translator", "Control,Alt,Shift,N");
                Assert.True(r3.Ok, r3.Error);
                Assert.Equal("Control,Alt,Shift,Y", map[TranslationId + "|translate-selection"]);
            }
            finally
            {
                if (loaded != null) loaded.Remove(TranslationId);
                ConfigManager.Current.PluginHotkeyGestures.Clear();
                foreach (KeyValuePair<string, string> kv in oldMap)
                {
                    ConfigManager.Current.PluginHotkeyGestures[kv.Key] = kv.Value;
                }
                ConfigManager.Current.TranslateHotkeyModifiers = oldModifiers;
                ConfigManager.Current.TranslateHotkeyKey = oldKey;
            }
        }

        [Fact]
        public void BuildHotkeys_ReadsPersistedGesture_ForSecondaryHotkey()
        {
            var oldMap = new Dictionary<string, string>(
                ConfigManager.Current.PluginHotkeyGestures, StringComparer.OrdinalIgnoreCase);
            try
            {
                ConfigManager.Current.PluginHotkeyGestures.Clear();
                ConfigManager.Current.PluginHotkeyGestures[TranslationId + "|translate-selection"] = "Control,Alt,Shift,Y";

                var manifest = TwoHotkeyManifest();
                List<PluginHotkeyInfo> rows = InvokeBuildHotkeys(manifest, MakeInstance(manifest));

                Assert.Equal(2, rows.Count);
                Assert.Equal("Control,Alt,Shift,Y", rows[1].Gesture);
            }
            finally
            {
                ConfigManager.Current.PluginHotkeyGestures.Clear();
                foreach (KeyValuePair<string, string> kv in oldMap)
                {
                    ConfigManager.Current.PluginHotkeyGestures[kv.Key] = kv.Value;
                }
            }
        }

        [Fact]
        public void ListSignature_ChangesWhenHotkeyGestureChanges()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var method = typeof(SettingsWindow).GetMethod("BuildPluginsListSignature",
                    BindingFlags.NonPublic | BindingFlags.Static)!;
                Assert.NotNull(method);

                var before = new List<PluginInfo>
                {
                    new() { Id = "p", Hotkeys = new List<PluginHotkeyInfo> { new() { Id = "a", Gesture = "Control,Alt,Shift,T" } } }
                };
                var after = new List<PluginInfo>
                {
                    new() { Id = "p", Hotkeys = new List<PluginHotkeyInfo> { new() { Id = "a", Gesture = "Control,Alt,Shift,Y" } } }
                };

                string s1 = (string)method.Invoke(null, new object[] { before })!;
                string s2 = (string)method.Invoke(null, new object[] { after })!;

                Assert.NotEqual(s1, s2);
            });
        }

        [Fact]
        public void HostActions_DeclaresHotkeyOnlyReRegister()
        {
            MethodInfo? method = typeof(IHostActions).GetMethod("ReRegisterHotkeysOnly");
            Assert.NotNull(method);
        }

        [Fact]
        public void RebindDialog_UsesHotkeyOnlyReRegister_NoActivationPath()
        {
            string file = Path.Combine(TestPaths.RepositoryRoot, "src", "SnapFind.Ui",
                "Windows", "Settings", "SettingsWindow.PluginsHotkey.cs");
            string source = File.ReadAllText(file);

            Assert.Contains("ReRegisterHotkeysOnly", source);
            // 保存热键不得再走会重跑插件激活流程的完整重注册路径。
            Assert.DoesNotContain("ReRegisterPluginHotkeys", source);
        }
    }
}
