using System;
using System.Linq;

namespace SnapFind
{
    public static partial class PluginManager
    {
        private static readonly string[] SafeFaultSuffixes =
        {
            "timed out", "skipped", "cancelled", "IsEnabled threw", "No action"
        };

        private static void RecordExtensionFault(string pluginId, string message)
        {
            string safe = SanitizeExtensionFault(message);
            string entry = $"[{pluginId}] {safe}";
            lock (_extensionFaultsLock)
            {
                if (!_extensionFaults.Contains(entry))
                {
                    _extensionFaults.Add(entry);
                    if (_extensionFaults.Count > 50) _extensionFaults.RemoveAt(0);
                }
            }
            try { DiagLog.Warn("Plugin", "extension fault " + entry); } catch { }
        }

        internal static string SanitizeExtensionFault(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "";
            string text = DiagRedactor.Redact(message).Trim();
            int split = text.IndexOf(": ", StringComparison.Ordinal);
            if (split < 0) return text;

            string prefix = text.Substring(0, split);
            string rest = text.Substring(split + 2);

            if (prefix.EndsWith("ignored", StringComparison.OrdinalIgnoreCase)) return text;
            if (SafeFaultSuffixes.Any(s => rest.StartsWith(s, StringComparison.OrdinalIgnoreCase))) return text;

            int next = rest.IndexOf(": ", StringComparison.Ordinal);
            string head = next >= 0 ? rest.Substring(0, next) : rest;
            if (head.Length is > 0 and <= 120
                && (head.EndsWith("Exception", StringComparison.Ordinal) || head.EndsWith("Error", StringComparison.Ordinal)))
            {
                return prefix + ": " + head;
            }
            return prefix;
        }
    }
}
