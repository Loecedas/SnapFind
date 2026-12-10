using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace SnapFind
{
    /// <summary>
    /// 读取 <c>plugins/.pending</c> 中已暂存、等待下次启动应用的插件更新版本号。
    /// </summary>
    public static class PendingPluginUpdateStore
    {
        /// <summary>获取所有待重启生效的插件版本映射（key 为插件 id 或目录名，忽略大小写）。</summary>
        public static Dictionary<string, string> GetAllPendingVersions(string pluginsDir)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(pluginsDir)) return result;

            string pendingRoot = Path.Combine(pluginsDir, ".pending");
            if (!Directory.Exists(pendingRoot)) return result;

            try
            {
                foreach (string stagedDir in Directory.GetDirectories(pendingRoot))
                {
                    string folderName = Path.GetFileName(stagedDir);
                    string manifestPath = Path.Combine(stagedDir, "plugin.json");
                    if (!File.Exists(manifestPath)) continue;

                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                        var root = doc.RootElement;
                        string? version = root.TryGetProperty("version", out var v) ? v.GetString() : null;
                        if (string.IsNullOrWhiteSpace(version)) continue;

                        string cleanVer = version.Trim().TrimStart('v', 'V');
                        if (!string.IsNullOrWhiteSpace(folderName))
                        {
                            result[folderName] = cleanVer;
                        }

                        string? id = root.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            result[id.Trim()] = cleanVer;
                        }
                    }
                    catch
                    {
                        // 忽略损坏的待更新清单，不阻断正常插件列表显示
                    }
                }
            }
            catch
            {
                // 忽略目录枚举异常
            }

            return result;
        }

        /// <summary>查找指定插件是否存在待重启生效的更新版本。</summary>
        public static string? GetPendingVersion(string pluginsDir, string? pluginLocation, string pluginId)
        {
            var all = GetAllPendingVersions(pluginsDir);
            if (all.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(pluginId) && all.TryGetValue(pluginId, out string? byId))
            {
                return byId;
            }

            if (!string.IsNullOrWhiteSpace(pluginLocation))
            {
                string folder = Path.GetFileName(pluginLocation.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.IsNullOrWhiteSpace(folder) && all.TryGetValue(folder, out string? byFolder))
                {
                    return byFolder;
                }
            }

            return null;
        }
    }
}
