using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SnapFind
{
    public static partial class PluginManager
    {
        public static (bool ok, string errorMessage) DeletePlugin(string idOrLocation)
            => DeletePlugin(idOrLocation, null, null);

        internal static (bool ok, string errorMessage) DeletePlugin(
            string idOrLocation, string? localAppDataRoot, string? cacheRoot)
        {
            try
            {
                string targetPath = idOrLocation;
                string pluginId = "";
                LoadedPluginInstance? targetInstance = null;

                foreach (var pair in _loadedPlugins)
                {
                    if (string.Equals(pair.Key, idOrLocation, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pair.Value.PluginDirectory, idOrLocation, StringComparison.OrdinalIgnoreCase))
                    {
                        pluginId = pair.Key;
                        targetPath = pair.Value.PluginDirectory;
                        targetInstance = pair.Value;
                        break;
                    }
                }

                if (string.IsNullOrEmpty(pluginId) && Directory.Exists(targetPath))
                {
                    pluginId = TryReadPluginId(targetPath);
                }
                if (string.IsNullOrEmpty(pluginId))
                {
                    pluginId = Path.GetFileName(targetPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                }

                if (!string.IsNullOrEmpty(pluginId) && targetInstance != null)
                {
                    _loadedPlugins.Remove(pluginId);
                    SafeUnloadPluginInstance(targetInstance);
                }

                bool removed = false;
                if (Directory.Exists(targetPath))
                {
                    SafeDeleteDirectory(targetPath);
                    removed = true;
                }
                else if (File.Exists(targetPath))
                {
                    SafeDeleteFile(targetPath);
                    removed = true;
                }
                else
                {
                    string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", idOrLocation);
                    if (Directory.Exists(pluginsDir))
                    {
                        SafeDeleteDirectory(pluginsDir);
                        removed = true;
                    }
                }

                if (!removed)
                {
                    return (false, Localization.IsEnglish ? "Target plugin file or directory does not exist." : "目标插件文件或目录不存在。");
                }

                if (!string.IsNullOrEmpty(pluginId))
                {
                    DeletePluginUserData(pluginId, localAppDataRoot, cacheRoot);
                    CleanPluginConfigReferences(pluginId);
                }
                return (true, "");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        private static readonly System.Collections.Generic.HashSet<string> ReservedLocalDataNames =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "cache", "libs", "logs", "model-packs", "plugin-data", "plugins"
            };

        internal static void DeletePluginUserData(string pluginId, string? localAppDataRoot = null, string? cacheRoot = null)
        {
            if (string.IsNullOrWhiteSpace(pluginId)) return;
            string safeId = PluginPathSafety.ToSafeDirectoryName(pluginId);

            string localRoot = localAppDataRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localRoot))
            {
                DeleteDirectoryIfExists(Path.Combine(localRoot, "SnapFind", "plugin-data", safeId));

                // 有些插件（如 SnapStudio）会在 %LOCALAPPDATA%\SnapFind\<插件id> 自建数据目录；
                // 仅在合法插件 id 且不是宿主保留目录名时清理，避免误删程序目录/缓存。
                if (!ReservedLocalDataNames.Contains(safeId))
                {
                    DeleteDirectoryIfExists(Path.Combine(localRoot, "SnapFind", safeId));
                }
            }

            string cacheBase = cacheRoot ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "plugin-data");
            DeleteDirectoryIfExists(Path.Combine(cacheBase, safeId));
        }

        private static string TryReadPluginId(string pluginDirectory)
        {
            try
            {
                string manifestPath = Path.Combine(pluginDirectory, "plugin.json");
                if (!File.Exists(manifestPath)) return "";
                using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                return doc.RootElement.TryGetProperty("id", out JsonElement id) ? (id.GetString() ?? "").Trim() : "";
            }
            catch
            {
                return "";
            }
        }

        private static void DeleteDirectoryIfExists(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", $"delete plugin data failed ({path}): {ex.Message}"); } catch { }
            }
        }

        private static void CleanPluginConfigReferences(string pluginId)
        {
            try
            {
                var cfg = ConfigManager.Current;
                if (cfg.PluginHotkeyGestures != null)
                {
                    foreach (string key in cfg.PluginHotkeyGestures.Keys
                        .Where(k => k.StartsWith(pluginId + "|", StringComparison.OrdinalIgnoreCase))
                        .ToList())
                    {
                        cfg.PluginHotkeyGestures.Remove(key);
                    }
                }
                cfg.DisabledPlugins?.RemoveAll(x => string.Equals(x, pluginId, StringComparison.OrdinalIgnoreCase));
                ConfigManager.Save();
            }
            catch
            {
                // 配置清理失败不影响插件删除结果
            }
        }
    }
}
