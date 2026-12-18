using System;
using System.IO;

namespace SnapFind
{
    /// <summary>
    /// 清理 %TEMP% 里 SnapFind 留下的临时文件：OCR 回落截图与插件临时目录。
    /// 只删除命名匹配的条目；被占用或权限不足时静默跳过。
    /// </summary>
    public static class TempResidueCleaner
    {
        public const string OcrTempPattern = "snapfind-ocr-*.png";
        public const string PluginTempPattern = "SnapFind_Plugin_*";

        public static void Cleanup(string? tempRoot = null)
        {
            try
            {
                string root = string.IsNullOrWhiteSpace(tempRoot) ? Path.GetTempPath() : tempRoot!;
                if (!Directory.Exists(root)) return;

                foreach (string file in SafeGetFiles(root, OcrTempPattern))
                {
                    TryDeleteFile(file);
                }

                foreach (string entry in SafeGetFileSystemEntries(root, PluginTempPattern))
                {
                    if (Directory.Exists(entry)) TryDeleteDirectory(entry);
                    else if (File.Exists(entry)) TryDeleteFile(entry);
                }
            }
            catch
            {
                // 清理失败不影响启动。
            }
        }

        private static string[] SafeGetFiles(string root, string pattern)
        {
            try { return Directory.GetFiles(root, pattern, SearchOption.TopDirectoryOnly); }
            catch { return Array.Empty<string>(); }
        }

        private static string[] SafeGetFileSystemEntries(string root, string pattern)
        {
            try { return Directory.GetFileSystemEntries(root, pattern, SearchOption.TopDirectoryOnly); }
            catch { return Array.Empty<string>(); }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
        }
    }
}
