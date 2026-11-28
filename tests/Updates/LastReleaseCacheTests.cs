#nullable enable
using System;
using System.IO;
using System.Threading.Tasks;
using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    public class LastReleaseCacheTests
    {
        [Fact]
        public async Task SaveAndLoad_RoundTrip_WorksSuccessfully()
        {
            string cachePath = LastReleaseCache.GetCacheFilePath();
            string? backup = null;
            if (File.Exists(cachePath))
            {
                backup = File.ReadAllText(cachePath);
            }

            try
            {
                string testTag = "v99.9.9";
                string testBody = "### Test Changelog\n- Feature X";

                await LastReleaseCache.SaveAsync(testTag, testBody);
                var entry = LastReleaseCache.Load();

                Assert.NotNull(entry);
                Assert.Equal(testTag, entry!.TagName);
                Assert.Equal(testBody, entry.Body);
            }
            finally
            {
                if (backup != null)
                {
                    File.WriteAllText(cachePath, backup);
                }
                else if (File.Exists(cachePath))
                {
                    File.Delete(cachePath);
                }
            }
        }

        [Fact]
        public async Task SaveRelease_KeepsDownloadInformationForOfflineUse()
        {
            string cachePath = LastReleaseCache.GetCacheFilePath();
            string? backup = File.Exists(cachePath) ? File.ReadAllText(cachePath) : null;

            try
            {
                var release = new GitHubRelease
                {
                    TagName = "v98.7.6",
                    Body = "notes",
                    DownloadUrl = "https://github.com/Loecedas/SnapFind/releases/download/v98.7.6/SnapFindPortable_v98.7.6.zip",
                    Size = 4096,
                    Source = "github"
                };

                await LastReleaseCache.SaveAsync(release);
                var entry = LastReleaseCache.Load();

                Assert.NotNull(entry);
                Assert.Equal(release.DownloadUrl, entry!.DownloadUrl);

                var restored = entry.ToRelease();
                Assert.Equal("cache", restored.Source);
                Assert.Equal(release.DownloadUrl, restored.DownloadUrl);
            }
            finally
            {
                if (backup != null)
                {
                    File.WriteAllText(cachePath, backup);
                }
                else if (File.Exists(cachePath))
                {
                    File.Delete(cachePath);
                }
            }
        }

        [Fact]
        public void Load_CorruptedFile_ReturnsNullWithoutThrowing()
        {
            string cachePath = LastReleaseCache.GetCacheFilePath();
            string? backup = null;
            if (File.Exists(cachePath))
            {
                backup = File.ReadAllText(cachePath);
            }

            try
            {
                string? dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(cachePath, "{ invalid json content !!!");
                var entry = LastReleaseCache.Load();
                Assert.Null(entry);
            }
            finally
            {
                if (backup != null)
                {
                    File.WriteAllText(cachePath, backup);
                }
                else if (File.Exists(cachePath))
                {
                    File.Delete(cachePath);
                }
            }
        }
    }
}
