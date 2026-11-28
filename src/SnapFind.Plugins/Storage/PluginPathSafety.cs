using System;
using System.IO;

namespace SnapFind
{
    /// <summary>
    /// 插件路径安全：所有来自 plugin.json / 压缩包的相对路径都必须落在插件目录内。
    /// 纯函数，便于单测；不依赖 UI。
    /// </summary>
    public static class PluginPathSafety
    {
        /// <summary>
        /// 把 relative 解析到 root 之下；越界（../、绝对路径、盘符跳转）返回 false。
        /// </summary>
        public static bool TryResolveInside(string root, string? relative, out string fullPath, out string error)
        {
            fullPath = "";
            error = "";

            if (string.IsNullOrWhiteSpace(root))
            {
                error = "Root directory is empty.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(relative))
            {
                error = "Relative path is empty.";
                return false;
            }

            string rootFull;
            try
            {
                rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (Exception ex)
            {
                error = "Invalid root: " + ex.Message;
                return false;
            }

            string candidate;
            try
            {
                candidate = Path.GetFullPath(Path.Combine(rootFull, relative));
            }
            catch (Exception ex)
            {
                error = "Invalid path: " + ex.Message;
                return false;
            }

            string prefix = rootFull + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                error = "Path escapes the plugin directory: " + relative;
                return false;
            }

            fullPath = candidate;
            return true;
        }

        /// <summary>插件 ID 只允许字母、数字、点、下划线、连字符；同时拒绝 "." / ".."。</summary>
        public static bool IsValidPluginId(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            if (id.Length > 100) return false;
            if (id == "." || id == "..") return false;

            foreach (char c in id)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
                if (!ok) return false;
            }

            // 不允许以点开头（避免隐藏目录/与 .. 混淆）
            return !id.StartsWith(".", StringComparison.Ordinal);
        }

        /// <summary>把插件 ID 变成安全的单层目录名（用于数据目录）。</summary>
        public static string ToSafeDirectoryName(string? id)
        {
            if (!IsValidPluginId(id)) return "unknown-plugin";

            string trimmed = id!.Trim();
            if (trimmed.Length > 80) trimmed = trimmed.Substring(0, 80);
            return trimmed;
        }
    }
}
