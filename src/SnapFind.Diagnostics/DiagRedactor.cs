using System;
using System.Text.RegularExpressions;

namespace SnapFind
{
    /// <summary>
    /// 诊断日志/报告脱敏：去掉 Windows 用户名目录与 URL 查询串。
    /// </summary>
    public static class DiagRedactor
    {
        private static readonly Regex UserProfilePath = new(
            @"[A-Za-z]:[\\/]Users[\\/][^\\/\s""'<>]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex UrlPattern = new(
            @"https?://[^\s""'<>]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string Redact(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";

            string result = UserProfilePath.Replace(text, "%USERPROFILE%");
            return UrlPattern.Replace(result, match => StripQuery(match.Value));
        }

        private static string StripQuery(string url)
        {
            int cut = url.IndexOfAny(new[] { '?', '#' });
            return cut >= 0 ? url.Substring(0, cut) : url;
        }
    }
}
