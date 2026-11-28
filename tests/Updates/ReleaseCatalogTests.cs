using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    public class UpdateSourceFallbackTests
    {
        private const string PackageUrl = "https://github.com/Loecedas/SnapFind/releases/download/v3.3.11/SnapFindPortable_v3.3.11.zip";

        [Fact]
        public void Auto_StartsWithOfficialThenFallsBackToMirrors()
        {
            var candidates = UpdateHelper.BuildDownloadCandidates(PackageUrl, "auto");

            Assert.Equal(PackageUrl, candidates[0]);
            Assert.Contains(UpdateHelper.MirrorPrefix + PackageUrl, candidates);
            Assert.Contains(UpdateHelper.SecondaryMirrorPrefix + PackageUrl, candidates);
        }

        [Fact]
        public void Official_NeverUsesMirror()
        {
            var candidates = UpdateHelper.BuildDownloadCandidates(PackageUrl, "official");

            Assert.Single(candidates);
            Assert.Equal(PackageUrl, candidates[0]);
        }

        [Fact]
        public void Mirror_PutsMirrorFirstAndKeepsOfficialFallback()
        {
            var candidates = UpdateHelper.BuildDownloadCandidates(PackageUrl, "mirror");

            Assert.StartsWith(UpdateHelper.MirrorPrefix, candidates[0]);
            Assert.Equal(PackageUrl, candidates[candidates.Count - 1]);
        }

        [Fact]
        public void EmptyUrl_ProducesNoCandidates()
        {
            Assert.Empty(UpdateHelper.BuildDownloadCandidates("", "auto"));
        }

        [Fact]
        public void SilentInstallerArguments_MatchInnoSetupSpelling()
        {
            Assert.Equal("/SILENT /SUPPRESSMSGBOXES /NORESTART /SP-", UpdateHelper.InstallerSilentArgs);
            Assert.DoesNotContain("MSGBBOXES", UpdateHelper.InstallerSilentArgs);
        }

        [Fact]
        public void CheckCandidates_OnlyUseGitHubApiAndItsMirrors()
        {
            var candidates = UpdateHelper.BuildCheckCandidates(ReleaseCatalog.GitHubApiUrl);

            Assert.Equal(ReleaseCatalog.GitHubApiUrl, candidates[0]);
            Assert.Contains(UpdateHelper.MirrorPrefix + ReleaseCatalog.GitHubApiUrl, candidates);
            Assert.Contains(UpdateHelper.SecondaryMirrorPrefix + ReleaseCatalog.GitHubApiUrl, candidates);
            Assert.All(candidates, url => Assert.Contains("api.github.com", url));
        }

        [Fact]
        public void UpdateCheck_DefaultsToGitHubOnly()
        {
            var config = new AppConfig();

            Assert.Equal("auto", config.UpdateDownloadSource);
        }
    }
}
