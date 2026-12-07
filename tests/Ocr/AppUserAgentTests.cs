using System;
using System.Net.Http.Headers;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 联网下载必须带 User-Agent：modelscope 的 LFS CDN 对没有 UA 的请求直接回 403，
    /// 模型下载会死在 EnsureSuccessStatusCode（PP-OCRv6 small 档位就这样失败过）。
    /// </summary>
    public class AppUserAgentTests
    {
        [Fact]
        public void Value_Is_A_Valid_Request_Header()
        {
            string ua = AppUserAgent.Value;

            Assert.False(string.IsNullOrWhiteSpace(ua));
            Assert.True(ua.StartsWith("SnapFind", StringComparison.Ordinal), $"UA 应以 SnapFind 开头，实际：{ua}");

            // 这一行本身就是回归点：以前它被写死在三个下载器里，其中一处直接漏了。
            Assert.DoesNotContain(" ", ua);
            Assert.DoesNotContain("\r", ua);
            Assert.DoesNotContain("\n", ua);

            // HttpClient 写请求头时用的就是这个解析器，能过说明格式合法。
            Assert.NotNull(ProductInfoHeaderValue.Parse(ua));
        }
    }
}
