using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 设置值存储：普通值走 settings.json，密钥走 DPAPI 加密的 secrets.bin；
    /// 任何损坏/类型不匹配都必须回退默认值而不是抛给 UI。
    /// </summary>
    public class PluginSettingsStoreTests
    {
        [Fact]
        public void PlainValues_RoundTrip_ThroughSettingsJson()
        {
            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);

            Assert.True(store.SetValue("theme", JsonSerializer.SerializeToElement("dark")));
            Assert.True(store.SetValue("count", JsonSerializer.SerializeToElement(3)));

            // 新实例模拟宿主重启：值必须还在。
            var reloaded = new PluginSettingsStore(temp.Path);
            Assert.Equal("dark", reloaded.GetValue<string>("theme"));
            Assert.Equal(3, reloaded.GetValue<int>("count"));

            Assert.Equal(Path.Combine(temp.Path, "settings.json"), store.SettingsPath);
            Assert.True(File.Exists(store.SettingsPath));
            Assert.Contains("\"theme\"", File.ReadAllText(store.SettingsPath));

            // 普通值不产生密钥文件。
            Assert.False(File.Exists(store.SecretsPath));
        }

        [Fact]
        public void SetValue_KeepsOtherKeys_AndRemoveValueDeletesOnlyOne()
        {
            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);

            store.SetValue("a", JsonSerializer.SerializeToElement(1));
            store.SetValue("b", JsonSerializer.SerializeToElement(2));
            store.SetValue("a", JsonSerializer.SerializeToElement(10));

            Assert.Equal(10, store.GetValue<int>("a"));
            Assert.Equal(2, store.GetValue<int>("b"));

            Assert.True(store.RemoveValue("a"));
            Assert.Equal(0, store.GetValue<int>("a"));
            Assert.Equal(2, store.GetValue<int>("b"));
        }

        [Fact]
        public void KeysAreCaseInsensitive()
        {
            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);

            store.SetValue("ApiKeyName", JsonSerializer.SerializeToElement("x"));

            Assert.Equal("x", store.GetValue<string>("apikeyname"));
            Assert.True(store.LoadAll().ContainsKey("APIKEYNAME"));
        }

        [Fact]
        public void MissingFile_ReturnsDefaults()
        {
            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);

            Assert.Empty(store.LoadAll());
            Assert.Equal("fallback", store.GetValue("theme", "fallback"));
            Assert.False(store.GetValue("enabled", false));
            Assert.Null(store.GetValue<string>("theme"));
        }

        [Fact]
        public void CorruptJson_FallsBackToDefaults_AndNextWriteRecovers()
        {
            using var temp = new TempRoot();
            Directory.CreateDirectory(temp.Path);
            File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ this is not json");

            var store = new PluginSettingsStore(temp.Path);

            Assert.Empty(store.LoadAll());
            Assert.Equal("fallback", store.GetValue("theme", "fallback"));

            // 损坏文件不能让后续写入失败：直接覆盖成合法 JSON。
            Assert.True(store.SetValue("theme", JsonSerializer.SerializeToElement("light")));
            Assert.Equal("light", store.GetValue<string>("theme"));
        }

        [Fact]
        public void TypeMismatch_FallsBackToTypeDefault()
        {
            using var temp = new TempRoot();
            Directory.CreateDirectory(temp.Path);
            File.WriteAllText(
                Path.Combine(temp.Path, "settings.json"),
                """{"count":"abc","flag":1,"list":"not-an-array"}""");

            var store = new PluginSettingsStore(temp.Path);

            Assert.Equal(7, store.GetValue<int>("count", 7));
            Assert.True(store.GetValue<bool>("flag", true));
            Assert.Empty(store.GetValue<string[]>("list", Array.Empty<string>())!);
        }

        [Fact]
        public void LoadAll_SkipsInvalidEntries_ButKeepsTheRest()
        {
            using var temp = new TempRoot();
            Directory.CreateDirectory(temp.Path);
            File.WriteAllText(
                Path.Combine(temp.Path, "settings.json"),
                """{"ok":"yes","":"blank-key"}""");

            var store = new PluginSettingsStore(temp.Path);
            var all = store.LoadAll();

            Assert.True(all.ContainsKey("ok"));
            Assert.False(all.ContainsKey(""));
            Assert.Equal("yes", all["ok"].GetString());
        }

        [Fact]
        public void SaveAll_ReplacesEverything()
        {
            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);
            store.SetValue("old", JsonSerializer.SerializeToElement(true));

            Assert.True(store.SaveAll(new System.Collections.Generic.Dictionary<string, JsonElement>
            {
                ["new"] = JsonSerializer.SerializeToElement("value")
            }));

            Assert.False(store.GetValue("old", false));
            Assert.Equal("value", store.GetValue<string>("new"));
        }

        [Fact]
        public void Secret_IsEncrypted_AndNeverAppearsInSettingsJson()
        {
            const string secret = "sk-live-秘密-123456";

            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);

            store.SetValue("theme", JsonSerializer.SerializeToElement("dark"));
            Assert.True(store.SetSecret("apiKey", secret));

            Assert.True(store.HasSecret("apiKey"));
            Assert.Equal(secret, store.GetSecret("apiKey"));

            Assert.Equal(Path.Combine(temp.Path, "secrets.bin"), store.SecretsPath);
            Assert.True(File.Exists(store.SecretsPath));

            // settings.json 里没有明文（也没有任何密钥条目）。
            string settingsText = File.ReadAllText(store.SettingsPath);
            Assert.DoesNotContain(secret, settingsText);
            Assert.DoesNotContain("apiKey", settingsText);

            // secrets.bin 是 DPAPI 密文的 base64，连原始明文字节都不该出现。
            string secretsText = Encoding.UTF8.GetString(File.ReadAllBytes(store.SecretsPath));
            Assert.DoesNotContain(secret, secretsText);
            Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)), secretsText);

            // 重启后仍能解密（DPAPI CurrentUser）。
            var reloaded = new PluginSettingsStore(temp.Path);
            Assert.Equal(secret, reloaded.GetSecret("apiKey"));
        }

        [Fact]
        public void Secret_ClearAndOverwrite_Work()
        {
            using var temp = new TempRoot();
            var store = new PluginSettingsStore(temp.Path);

            Assert.True(store.SetSecret("token", "first"));
            Assert.True(store.SetSecret("token", "second"));
            Assert.Equal("second", store.GetSecret("token"));

            Assert.True(store.ClearSecret("token"));
            Assert.False(store.HasSecret("token"));
            Assert.Null(store.GetSecret("token"));

            // 清除一个不存在的密钥也算成功。
            Assert.True(store.ClearSecret("token"));

            // 空值等价于清除。
            store.SetSecret("token", "again");
            Assert.True(store.SetSecret("token", ""));
            Assert.Null(store.GetSecret("token"));
        }

        [Fact]
        public void Secret_CorruptFile_ReturnsNullWithoutThrowing()
        {
            using var temp = new TempRoot();
            Directory.CreateDirectory(temp.Path);
            File.WriteAllText(Path.Combine(temp.Path, "secrets.bin"), "definitely-not-json");

            var store = new PluginSettingsStore(temp.Path);

            Assert.False(store.HasSecret("apiKey"));
            Assert.Null(store.GetSecret("apiKey"));

            // 损坏后仍可写入新密钥。
            Assert.True(store.SetSecret("apiKey", "fresh"));
            Assert.Equal("fresh", store.GetSecret("apiKey"));
        }

        [Fact]
        public void DefaultRoot_MatchesHostServicesLayout()
        {
            string root = PluginSettingsStore.GetDefaultRoot("SnapFind.Plugin.Demo");

            Assert.EndsWith(Path.Combine("plugin-data", "SnapFind.Plugin.Demo"), root);
            Assert.DoesNotContain("..", root);
        }

        private sealed class TempRoot : IDisposable
        {
            public TempRoot()
            {
                Path = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    "SnapFind.Tests",
                    "settings-" + Guid.NewGuid().ToString("N"));
            }

            public string Path { get; }

            public void Dispose()
            {
                try
                {
                    if (Directory.Exists(Path)) Directory.Delete(Path, true);
                }
                catch { }
            }
        }
    }
}
