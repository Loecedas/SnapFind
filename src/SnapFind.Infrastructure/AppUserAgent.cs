using System.Net.Http.Headers;
using System.Reflection;

namespace SnapFind
{
    /// <summary>
    /// 出站 HTTP 请求的 User-Agent，所有联网下载都必须带上。
    ///
    /// 不是可选项：modelscope 的 LFS CDN 对没有 User-Agent 的请求直接回 403，
    /// 模型下载会死在 EnsureSuccessStatusCode（PP-OCRv6 small 档位就这样失败过）。
    /// 版本号取宿主程序集，避免像以前那样三处各写一个、各自漂移
    /// （曾同时存在 2.7.17 / 2.5.5 / 根本没设）。
    /// </summary>
    public static class AppUserAgent
    {
        public static string Value { get; } = Build();

        private static string Build()
        {
            Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(AppUserAgent).Assembly;

            // InformationalVersion 可能是 "2.5.8"、"2.5.8+<sha>"，也可能是 "7.6.10 SHA: <sha>"，
            // 只留版本号本身。
            string? info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            string version = (info ?? "").Split('+')[0].Split(' ')[0].Trim();

            string candidate = version.Length == 0 ? "SnapFind" : "SnapFind/" + version;

            // 拼错了会在第一次下载时抛 FormatException——比 403 更难查，这里直接退回裸名字。
            return ProductInfoHeaderValue.TryParse(candidate, out _) ? candidate : "SnapFind";
        }
    }
}
