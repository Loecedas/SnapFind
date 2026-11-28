using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SnapFind
{
    /// <summary>
    /// 每个插件独立的 JSON 配置存储。写入采用“临时文件 + 替换”，避免半截文件。
    /// 纯文件 IO，不依赖 UI；root 由调用方注入，便于测试。
    /// </summary>
    public sealed class PluginDataStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly string _root;

        public PluginDataStore(string root)
        {
            _root = string.IsNullOrWhiteSpace(root)
                ? Path.Combine(AppContext.BaseDirectory, "cache", "plugin-data", "unknown-plugin")
                : root;
        }

        public string Root => _root;

        public string GetPath(string name)
        {
            return Path.Combine(_root, SanitizeName(name) + ".json");
        }

        public T? Load<T>(string name)
        {
            try
            {
                string path = GetPath(name);
                if (!File.Exists(path)) return default;

                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return default;

                return JsonSerializer.Deserialize<T>(json, JsonOptions);
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", $"config read failed ({name}): {ex.Message}"); } catch { }
                return default;
            }
        }

        public bool Save<T>(T value, string name)
        {
            string path = GetPath(name);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(_root);
                File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonOptions));

                // File.Move(overwrite: true) 在 NTFS 上是原子替换。
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Plugin", $"config write failed ({name})", ex); } catch { }
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return false;
            }
        }

        private static string SanitizeName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "config";

            var chars = name!.Trim().Where(c =>
                (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.')
                .Take(60)
                .ToArray();

            string cleaned = new string(chars).Trim('.');
            if (cleaned.Length == 0) return "config";
            if (cleaned == "." || cleaned == "..") return "config";
            return cleaned;
        }
    }
}
