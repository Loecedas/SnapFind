using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SnapFind
{
    /// <summary>
    /// 插件设置值的统一存储（宿主渲染 schema 设置页时读写的就是这里）。
    ///
    /// 普通值：复用 <see cref="PluginDataStore"/>，写到插件数据目录下的
    /// <c>settings.json</c>，结构是扁平的 <c>{ "键": 值 }</c>。
    ///
    /// 密钥值：<b>绝不</b>写进 settings.json。用 Windows DPAPI
    /// （<see cref="ProtectedData"/>，<see cref="DataProtectionScope.CurrentUser"/>）加密后，
    /// 以 base64 字符串形式单独存进同目录的 <c>secrets.bin</c>，结构同样是
    /// <c>{ "键": "base64(DPAPI 密文)" }</c>（值本身是 UTF-8 明文再加密）。
    ///
    /// root 来源：与 <see cref="HostServices"/> 构造 <see cref="PluginDataStore"/> 时完全一致，
    /// 即 <c>%LOCALAPPDATA%\SnapFind\plugin-data\{pluginId}</c>；取不到 LocalApplicationData 时
    /// 回退到 <c>{应用目录}\cache\plugin-data\{pluginId}</c>。见 <see cref="GetDefaultRoot"/>。
    ///
    /// 所有读取都容错：文件不存在、JSON 损坏、值类型不匹配、DPAPI 解密失败，
    /// 一律回退默认值 / null，绝不把异常抛给 UI。
    /// </summary>
    public sealed class PluginSettingsStore
    {
        /// <summary>普通设置的文件名（落盘为 settings.json）。</summary>
        public const string SettingsName = "settings";

        /// <summary>密钥容器的文件名。</summary>
        public const string SecretsFileName = "secrets.bin";

        /// <summary>
        /// DPAPI 附加熵：把密文绑定到 SnapFind 插件密钥用途，避免不同用途的密文被混用。
        /// 注意熵不是密钥，安全模型仍是 DPAPI 的「当前用户」作用域。
        /// </summary>
        private static readonly byte[] SecretEntropy = Encoding.UTF8.GetBytes("SnapFind.Plugin.Secrets.v1");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly PluginDataStore _store;
        private readonly object _gate = new();

        /// <summary>注入插件数据目录（即 PluginDataStore 的 root），便于测试。</summary>
        public PluginSettingsStore(string root)
            : this(new PluginDataStore(root), null)
        {
        }

        /// <summary>注入插件数据目录并记录插件 id（id 仅用于诊断）。</summary>
        public PluginSettingsStore(string root, string? pluginId)
            : this(new PluginDataStore(root), pluginId)
        {
        }

        /// <summary>注入已有的 <see cref="PluginDataStore"/>（宿主里就是 HostServices 持有的那个）。</summary>
        public PluginSettingsStore(PluginDataStore? store, string? pluginId = null)
        {
            _store = store ?? new PluginDataStore("");
            PluginId = string.IsNullOrWhiteSpace(pluginId)
                ? SafeFolderName(_store.Root)
                : PluginPathSafety.ToSafeDirectoryName(pluginId);
        }

        /// <summary>
        /// 按插件 id 使用默认数据目录创建（<see cref="GetDefaultRoot"/>，与宿主内部一致）。
        /// UI 侧拿不到 HostServices 时用这个，不要直接传插件 id 当 root。
        /// </summary>
        public static PluginSettingsStore ForPlugin(string pluginId)
        {
            return new PluginSettingsStore(new PluginDataStore(GetDefaultRoot(pluginId)), pluginId);
        }

        /// <summary>插件 id（仅用于诊断；真实路径由构造时注入的 root 决定）。</summary>
        public string PluginId { get; }

        /// <summary>插件数据目录（与 <see cref="PluginDataStore.Root"/> 相同）。</summary>
        public string Root => _store.Root;

        /// <summary>settings.json 的完整路径。</summary>
        public string SettingsPath => _store.GetPath(SettingsName);

        /// <summary>secrets.bin 的完整路径。</summary>
        public string SecretsPath => Path.Combine(_store.Root, SecretsFileName);

        /// <summary>
        /// 默认插件数据目录：<c>%LOCALAPPDATA%\SnapFind\plugin-data\{safeId}</c>，
        /// 取不到 LocalApplicationData 时回退 <c>{应用目录}\cache\plugin-data\{safeId}</c>。
        /// 与 HostServices 构造 PluginDataStore 的规则一致。
        /// </summary>
        public static string GetDefaultRoot(string pluginId)
        {
            // 与 HostServices 共用同一套 id 规范化，保证两边算出同一个目录。
            string safeId = PluginPathSafety.ToSafeDirectoryName(pluginId);

            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(local))
                {
                    return Path.Combine(local, "SnapFind", "plugin-data", safeId);
                }
            }
            catch { }

            return Path.Combine(AppContext.BaseDirectory, "cache", "plugin-data", safeId);
        }

        // ==================== 普通设置 ====================

        /// <summary>读取全部普通设置；文件不存在/损坏时返回空字典（永不抛异常）。</summary>
        public IReadOnlyDictionary<string, JsonElement> LoadAll(string pluginId) => LoadAll();

        /// <summary>读取全部普通设置；文件不存在/损坏时返回空字典（永不抛异常）。</summary>
        public IReadOnlyDictionary<string, JsonElement> LoadAll()
        {
            lock (_gate)
            {
                return ReadSettings();
            }
        }

        /// <summary>写一个普通设置并把整个 settings.json 原子落盘。返回是否成功。</summary>
        public bool SetValue(string pluginId, string key, JsonElement value) => SetValue(key, value);

        /// <summary>写一个普通设置并把整个 settings.json 原子落盘。返回是否成功。</summary>
        public bool SetValue(string key, JsonElement value)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;

            lock (_gate)
            {
                Dictionary<string, JsonElement> settings = ReadSettings();
                settings[key.Trim()] = value.ValueKind == JsonValueKind.Undefined
                    ? JsonSerializer.SerializeToElement<object?>(null)
                    : value;
                return _store.Save(settings, SettingsName);
            }
        }

        /// <summary>整体覆盖 settings.json（例如“恢复默认”）。返回是否成功。</summary>
        public bool SaveAll(string pluginId, IReadOnlyDictionary<string, JsonElement> values) => SaveAll(values);

        /// <summary>整体覆盖 settings.json（例如“恢复默认”）。返回是否成功。</summary>
        public bool SaveAll(IReadOnlyDictionary<string, JsonElement>? values)
        {
            lock (_gate)
            {
                var copy = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                if (values != null)
                {
                    foreach (var pair in values)
                    {
                        if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                        copy[pair.Key.Trim()] = pair.Value;
                    }
                }

                return _store.Save(copy, SettingsName);
            }
        }

        /// <summary>删除一个普通设置。返回是否成功（键本来就不存在也算成功）。</summary>
        public bool RemoveValue(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return true;

            lock (_gate)
            {
                Dictionary<string, JsonElement> settings = ReadSettings();
                if (!settings.Remove(key.Trim())) return true;
                return _store.Save(settings, SettingsName);
            }
        }

        /// <summary>
        /// 读取一个普通设置并反序列化为 <typeparamref name="T"/>。
        /// 键不存在、值为 null、JSON 类型与 T 不匹配时返回 <paramref name="fallback"/>。
        /// </summary>
        public T? GetValue<T>(string key, T? fallback = default)
        {
            if (string.IsNullOrWhiteSpace(key)) return fallback;

            try
            {
                JsonElement element;
                lock (_gate)
                {
                    if (!ReadSettings().TryGetValue(key.Trim(), out element)) return fallback;
                }

                if (element.ValueKind == JsonValueKind.Null || element.ValueKind == JsonValueKind.Undefined)
                {
                    return fallback;
                }

                T? value = element.Deserialize<T>(JsonOptions);
                return value is null ? fallback : value;
            }
            catch (Exception ex)
            {
                // 类型不匹配等：回退默认值，不打扰 UI。
                try { DiagLog.Warn("Plugin", $"setting '{key}' unreadable: {ex.Message}"); } catch { }
                return fallback;
            }
        }

        // ==================== 密钥（DPAPI） ====================

        /// <summary>
        /// 写入密钥：DPAPI（CurrentUser）加密后存 secrets.bin，settings.json 永远不会出现明文。
        /// <paramref name="value"/> 为空/null 等价于 <see cref="ClearSecret"/>。
        /// </summary>
        public bool SetSecret(string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            if (string.IsNullOrEmpty(value)) return ClearSecret(key);

            string? cipher = Protect(value);
            if (cipher == null) return false;

            lock (_gate)
            {
                Dictionary<string, string> secrets = ReadSecrets();
                secrets[key.Trim()] = cipher;
                return WriteSecrets(secrets);
            }
        }

        /// <summary>读取密钥明文；没有、文件损坏或 DPAPI 解密失败都返回 null。</summary>
        public string? GetSecret(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;

            lock (_gate)
            {
                Dictionary<string, string> secrets = ReadSecrets();
                if (!secrets.TryGetValue(key.Trim(), out string? cipher)) return null;
                return Unprotect(cipher);
            }
        }

        /// <summary>是否已经存过密钥（只看容器里有没有条目，不做解密）。</summary>
        public bool HasSecret(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;

            lock (_gate)
            {
                Dictionary<string, string> secrets = ReadSecrets();
                return secrets.TryGetValue(key.Trim(), out string? cipher) && !string.IsNullOrEmpty(cipher);
            }
        }

        /// <summary>删除密钥。返回是否成功（原本不存在也算成功）。</summary>
        public bool ClearSecret(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return true;

            lock (_gate)
            {
                Dictionary<string, string> secrets = ReadSecrets();
                if (!secrets.Remove(key.Trim())) return true;
                return WriteSecrets(secrets);
            }
        }

        /// <summary>清空所有密钥（插件被卸载/隐私模式用）。</summary>
        public bool ClearAllSecrets()
        {
            lock (_gate)
            {
                return WriteSecrets(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            }
        }

        // ==================== 内部实现 ====================

        private Dictionary<string, JsonElement> ReadSettings()
        {
            // 用忽略大小写的字典：插件写 "ApiKey"、宿主读 "apikey" 也能对上。
            var result = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

            try
            {
                Dictionary<string, JsonElement>? raw = _store.Load<Dictionary<string, JsonElement>>(SettingsName);
                if (raw == null) return result;

                foreach (var pair in raw)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                    result[pair.Key.Trim()] = pair.Value;
                }
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", $"settings read failed ({PluginId}): {ex.Message}"); } catch { }
            }

            return result;
        }

        private Dictionary<string, string> ReadSecrets()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string path = SecretsPath;
                if (!File.Exists(path)) return result;

                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0) return result;

                Dictionary<string, string>? raw = JsonSerializer.Deserialize<Dictionary<string, string>>(bytes, JsonOptions);
                if (raw == null) return result;

                foreach (var pair in raw)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrEmpty(pair.Value)) continue;
                    result[pair.Key.Trim()] = pair.Value;
                }
            }
            catch (Exception ex)
            {
                // 损坏的 secrets.bin：当作没有密钥（不覆盖，用户还能手动备份/排查）。
                try { DiagLog.Warn("Plugin", $"secrets read failed ({PluginId}): {ex.Message}"); } catch { }
            }

            return result;
        }

        private bool WriteSecrets(Dictionary<string, string> secrets)
        {
            string path = SecretsPath;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                Directory.CreateDirectory(_store.Root);
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(secrets, JsonOptions));

                // File.Move(overwrite: true) 在 NTFS 上是原子替换，避免半截文件。
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Plugin", $"secrets write failed ({PluginId})", ex); } catch { }
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return false;
            }
        }

        private static string? Protect(string plainText)
        {
            try
            {
                byte[] cipher = ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(plainText), SecretEntropy, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(cipher);
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", "secret encrypt failed: " + ex.Message); } catch { }
                return null;
            }
        }

        private static string? Unprotect(string cipherBase64)
        {
            try
            {
                byte[] cipher = Convert.FromBase64String(cipherBase64);
                byte[] plain = ProtectedData.Unprotect(cipher, SecretEntropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", "secret decrypt failed: " + ex.Message); } catch { }
                return null;
            }
        }

        private static string SafeFolderName(string? path)
        {
            try
            {
                string name = Path.GetFileName((path ?? "").TrimEnd('\\', '/'));
                return string.IsNullOrWhiteSpace(name) ? "unknown-plugin" : name;
            }
            catch
            {
                return "unknown-plugin";
            }
        }
    }
}
