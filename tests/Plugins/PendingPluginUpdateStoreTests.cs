using System;
using System.IO;
using Xunit;

namespace SnapFind.Tests
{
    public class PendingPluginUpdateStoreTests
    {
        [Fact]
        public void GetPendingVersion_MatchesByIdAndFolderName()
        {
            string root = Path.Combine(Path.GetTempPath(), "SnapFind_PendingTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                string stagedDir = Path.Combine(root, ".pending", "Translation");
                Directory.CreateDirectory(stagedDir);
                File.WriteAllText(
                    Path.Combine(stagedDir, "plugin.json"),
                    """{"id":"SnapFind.Plugin.Translation","version":"v1.2.3"}""");

                Assert.Equal("1.2.3", PendingPluginUpdateStore.GetPendingVersion(root, null, "SnapFind.Plugin.Translation"));
                Assert.Equal("1.2.3", PendingPluginUpdateStore.GetPendingVersion(root, Path.Combine(root, "Translation"), "Other.Id"));
                Assert.Null(PendingPluginUpdateStore.GetPendingVersion(root, Path.Combine(root, "Unrelated"), "Unrelated.Id"));
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void GetPendingVersion_IgnoresMissingOrBrokenManifest()
        {
            string root = Path.Combine(Path.GetTempPath(), "SnapFind_PendingBroken_" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.Null(PendingPluginUpdateStore.GetPendingVersion(root, null, "Any"));

                string brokenDir = Path.Combine(root, ".pending", "Broken");
                Directory.CreateDirectory(brokenDir);
                File.WriteAllText(Path.Combine(brokenDir, "plugin.json"), "{invalid json");

                Assert.Null(PendingPluginUpdateStore.GetPendingVersion(root, Path.Combine(root, "Broken"), "Broken"));
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }
    }
}
