using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    public class UpdateIntegrityTests
    {
        [Fact]
        public void Planner_Official_OnlyUsesGitHub()
        {
            Assert.Equal(new[] { "github" }, UpdateSourcePlanner.BuildOrder("official", "mirror", hasGitee: true));
        }

        [Fact]
        public void Planner_Auto_WithoutMemory_TriesGitHubThenAccelerators()
        {
            Assert.Equal(
                new[] { "github", "gitee", "mirror" },
                UpdateSourcePlanner.BuildOrder("auto", "", hasGitee: true));
            Assert.Equal(
                new[] { "github", "mirror" },
                UpdateSourcePlanner.BuildOrder("auto", "", hasGitee: false));
        }

        [Fact]
        public void Planner_Auto_RememberedAcceleratorIsTriedFirst()
        {
            Assert.Equal(
                new[] { "mirror", "github", "gitee" },
                UpdateSourcePlanner.BuildOrder("auto", "mirror", hasGitee: true));
            Assert.Equal(
                new[] { "gitee", "github", "mirror" },
                UpdateSourcePlanner.BuildOrder("auto", "gitee", hasGitee: true));
            Assert.Equal(
                new[] { "github", "mirror" },
                UpdateSourcePlanner.BuildOrder("auto", "gitee", hasGitee: false));
        }

        [Fact]
        public void DownloadCandidates_AutoWithRememberedMirror_StartsWithMirror()
        {
            const string url = "https://github.com/Loecedas/SnapFind/releases/download/v3.3.11/SnapFindPortable_v3.3.11.zip";
            var candidates = UpdateHelper.BuildDownloadCandidates(url, "auto", "mirror");

            Assert.StartsWith(UpdateHelper.MirrorPrefix, candidates[0]);
            Assert.Contains(url, candidates);
        }

        [Fact]
        public void NormalizeSha256Digest_AcceptsGithubDigestFormat()
        {
            string hex = new string('A', 64);
            Assert.Equal(hex, UpdateHelper.NormalizeSha256Digest("sha256:" + new string('a', 64)));
            Assert.Equal("", UpdateHelper.NormalizeSha256Digest("sha512:" + new string('a', 64)));
            Assert.Equal("", UpdateHelper.NormalizeSha256Digest("not-a-digest"));
        }

        [Fact]
        public void Config_RemembersOnlyKnownSourceNames()
        {
            Assert.Equal("github", ConfigManager.NormalizeUpdateSourceName(" GitHub "));
            Assert.Equal("gitee", ConfigManager.NormalizeUpdateSourceName("gitee"));
            Assert.Equal("mirror", ConfigManager.NormalizeUpdateSourceName("mirror"));
            Assert.Equal("", ConfigManager.NormalizeUpdateSourceName("cloudflare"));
            Assert.Equal("", new AppConfig().LastGoodUpdateSource);
        }
    }
}
