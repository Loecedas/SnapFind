using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace SnapFind.Tests
{
    public class DiagnosticsRedactionTests
    {
        [Fact]
        public void Redact_ReplacesUserProfileAndStripsUrlQuery()
        {
            string raw = @"ExePath: C:\Users\demo-user\AppData\Local\SnapFind\SnapFind.exe " +
                         "url=https://api.example.com/translate?api_key=secret#frag " +
                         "plain=https://example.com/path";

            string redacted = DiagRedactor.Redact(raw);

            Assert.DoesNotContain("demo-user", redacted);
            Assert.Contains(@"%USERPROFILE%\AppData\Local\SnapFind\SnapFind.exe", redacted);
            Assert.Contains("https://api.example.com/translate", redacted);
            Assert.DoesNotContain("api_key", redacted);
            Assert.DoesNotContain("#frag", redacted);
            Assert.Contains("https://example.com/path", redacted);
        }

        [Fact]
        public void FilterEntries_OmitsPluginCategoryAndCountsThem()
        {
            var entries = new List<DiagEntry>
            {
                new() { Category = "Lifecycle", Message = "start" },
                new() { Category = "Plugin", Message = "plugin text" },
                new() { Category = "Plugins", Message = "plugin fault" },
                new() { Category = "OCR", Message = "recognize" }
            };

            var kept = DiagnosticReportFilter.FilterEntries(entries, out int omitted);

            Assert.Equal(2, kept.Count);
            Assert.Equal(2, omitted);
            Assert.All(kept, e => Assert.False(DiagnosticReportFilter.IsPluginCategory(e.Category)));
        }

        [Fact]
        public void FilterTailLines_OmitsPluginLines()
        {
            var lines = new List<string>
            {
                "12:00:00 [INFO] [Lifecycle] Start",
                "12:00:01 [INFO] [Plugin] [demo] secret text",
                "12:00:02 [WARN] [Plugins] plugin fault"
            };

            var kept = DiagnosticReportFilter.FilterTailLines(lines, out int omitted);

            Assert.Single(kept);
            Assert.Equal(2, omitted);
        }

        [Theory]
        [InlineData("text transform cast failed: InvalidOperationException: user OCR text", "text transform cast failed: InvalidOperationException")]
        [InlineData("event Text: System.Net.Http.HttpRequestException: https://x.test/a?token=1", "event Text: System.Net.Http.HttpRequestException")]
        [InlineData("CreateOcrPanel failed: Specified cast is not valid.", "CreateOcrPanel failed")]
        [InlineData("OCR engine ignored: plugin.json must declare the 'screenshot' permission", "OCR engine ignored: plugin.json must declare the 'screenshot' permission")]
        [InlineData("demo: cancelled", "demo: cancelled")]
        public void SanitizeExtensionFault_DropsArbitraryPluginText(string raw, string expected)
        {
            Assert.Equal(expected, PluginManager.SanitizeExtensionFault(raw));
        }

        [Fact]
        public void SanitizeExtensionFault_RedactsUserPaths()
        {
            string raw = @"CreateOcrPanel failed: IOException: C:\Users\demo-user\secret.txt";

            string safe = PluginManager.SanitizeExtensionFault(raw);

            Assert.DoesNotContain("demo-user", safe);
            Assert.Contains("IOException", safe);
        }

        [Fact]
        public void BuildDiagnosticReport_RedactsUserInfoAndOmitsPluginLogs()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                string previousLanguage = ConfigManager.Current.Language;
                try
                {
                    ConfigManager.Current.Language = "zh-CN";
                    DiagLog.ResetInMemoryForTests();
                    DiagLog.Info("Test", @"C:\Users\demo-user\file https://x.test/p?token=abc");
                    DiagLog.Info("Plugin", "plugin secret text");

                    var window = new SettingsWindow();
                    string report = window.BuildDiagnosticReport();

                    Assert.DoesNotContain("demo-user", report);
                    Assert.DoesNotContain("token=abc", report);
                    Assert.DoesNotContain("plugin secret text", report);
                    Assert.Contains("%USERPROFILE%", report);
                    Assert.Contains("plugin log omitted", report);
                }
                finally
                {
                    ConfigManager.Current.Language = previousLanguage;
                    DiagLog.Clear();
                }
            });
        }

        [Fact]
        public void DiagLog_RedactsAndClears()
        {
            try
            {
                DiagLog.ResetInMemoryForTests();
                DiagLog.Info("Test", @"C:\Users\demo-user\file https://x.test/p?token=1");

                var recent = DiagLog.RecentEntries(10);
                Assert.NotEmpty(recent);
                string last = recent[recent.Count - 1].Message;
                Assert.DoesNotContain("demo-user", last);
                Assert.DoesNotContain("token=1", last);

                DiagLog.Clear();
                Assert.Equal(0, DiagLog.RecentCount);
                Assert.False(File.Exists(DiagLog.LogFilePath));
                Assert.False(File.Exists(DiagLog.ArchivedLogFilePath));
            }
            finally
            {
                try { DiagLog.Clear(); } catch { }
                DiagLog.ResetInMemoryForTests();
            }
        }
    }
}
