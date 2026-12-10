using System;
using System.IO;
using System.Linq;
using Xunit;

namespace SnapFind.Tests
{
    public class AutoStartAndInstallerTests
    {
        [Theory]
        [InlineData(null, false)]
        [InlineData(new byte[0], false)]
        [InlineData(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
        [InlineData(new byte[] { 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
        [InlineData(new byte[] { 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
        [InlineData(new byte[] { 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
        public void StartupApproved_DetectsSystemDisabledFlag(byte[]? data, bool expectedDisabled)
        {
            Assert.Equal(expectedDisabled, ConfigManager.IsStartupApprovedDisabled(data));
        }

        [Fact]
        public void SetupIss_RunSection_DoesNotSkipSilentRelaunch()
        {
            string? dir = AppContext.BaseDirectory;
            string? issPath = null;
            while (!string.IsNullOrEmpty(dir))
            {
                string candidate = Path.Combine(dir, "src", "setup.iss");
                if (File.Exists(candidate))
                {
                    issPath = candidate;
                    break;
                }
                dir = Path.GetDirectoryName(dir);
            }

            Assert.NotNull(issPath);
            string[] lines = File.ReadAllLines(issPath!);
            int runIndex = Array.FindIndex(lines, l => l.Trim().Equals("[Run]", StringComparison.OrdinalIgnoreCase));
            Assert.True(runIndex >= 0, "[Run] section missing in setup.iss");

            var runLines = lines.Skip(runIndex + 1)
                .TakeWhile(l => !l.TrimStart().StartsWith("[", StringComparison.Ordinal))
                .Where(l => l.Contains("SnapFind.exe", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.NotEmpty(runLines);
            Assert.All(runLines, line =>
                Assert.DoesNotContain("skipifsilent", line, StringComparison.OrdinalIgnoreCase));
        }
    }
}
