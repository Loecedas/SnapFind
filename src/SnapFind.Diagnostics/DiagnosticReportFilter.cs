using System;
using System.Collections.Generic;

namespace SnapFind
{
    /// <summary>
    /// 诊断报告里的插件日志过滤：插件可以写入任意文本，默认不附原文，只留条数。
    /// </summary>
    public static class DiagnosticReportFilter
    {
        public static bool IsPluginCategory(string? category)
        {
            if (string.IsNullOrWhiteSpace(category)) return false;
            string c = category!.Trim();
            return c.StartsWith("Plugin", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsPluginLogLine(string? line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            return line!.IndexOf("[Plugin", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static List<DiagEntry> FilterEntries(IEnumerable<DiagEntry> entries, out int omitted)
        {
            var kept = new List<DiagEntry>();
            omitted = 0;
            if (entries == null) return kept;

            foreach (DiagEntry entry in entries)
            {
                if (entry == null) continue;
                if (IsPluginCategory(entry.Category)) omitted++;
                else kept.Add(entry);
            }
            return kept;
        }

        public static List<string> FilterTailLines(IEnumerable<string> lines, out int omitted)
        {
            var kept = new List<string>();
            omitted = 0;
            if (lines == null) return kept;

            foreach (string line in lines)
            {
                if (IsPluginLogLine(line)) omitted++;
                else if (line != null) kept.Add(line);
            }
            return kept;
        }
    }
}
