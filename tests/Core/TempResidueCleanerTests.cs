using System;
using System.IO;
using Xunit;

namespace SnapFind.Tests
{
    public class TempResidueCleanerTests
    {
        [Fact]
        public void Cleanup_DeletesOnlySnapFindTempEntries()
        {
            string root = Path.Combine(Path.GetTempPath(), "SnapFindTests", "temp-cleanup", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string ocr = Path.Combine(root, "snapfind-ocr-abc123.png");
                File.WriteAllBytes(ocr, new byte[] { 1, 2, 3 });

                string pluginDir = Path.Combine(root, "SnapFind_Plugin_Ext_abc");
                Directory.CreateDirectory(pluginDir);
                File.WriteAllText(Path.Combine(pluginDir, "plugin.json"), "{}");

                string pluginZip = Path.Combine(root, "SnapFind_Plugin_Dl_abc.zip");
                File.WriteAllText(pluginZip, "zip");

                string keepPng = Path.Combine(root, "other-ocr-abc.png");
                string keepDir = Path.Combine(root, "SnapFind_Other_abc");
                File.WriteAllText(keepPng, "keep");
                Directory.CreateDirectory(keepDir);
                File.WriteAllText(Path.Combine(keepDir, "keep.txt"), "keep");

                TempResidueCleaner.Cleanup(root);

                Assert.False(File.Exists(ocr));
                Assert.False(Directory.Exists(pluginDir));
                Assert.False(File.Exists(pluginZip));
                Assert.True(File.Exists(keepPng));
                Assert.True(Directory.Exists(keepDir));
                Assert.True(File.Exists(Path.Combine(keepDir, "keep.txt")));
            }
            finally
            {
                try { Directory.Delete(root, recursive: true); } catch { }
            }
        }

        [Fact]
        public void CleanCache_DeletesUpdateResidueOnly()
        {
            string baseDir = Path.Combine(Path.GetTempPath(), "SnapFindTests", "cache-cleanup", Guid.NewGuid().ToString("N"));
            string cache = Path.Combine(baseDir, "cache");
            Directory.CreateDirectory(cache);
            try
            {
                File.WriteAllText(Path.Combine(cache, "update.ps1"), "x");
                File.WriteAllText(Path.Combine(cache, "update.log"), "x");
                File.WriteAllText(Path.Combine(cache, "SnapFindSetup_v1.exe"), "x");
                Directory.CreateDirectory(Path.Combine(cache, "temp_update"));
                File.WriteAllText(Path.Combine(cache, "temp_update", "a.txt"), "x");
                File.WriteAllText(Path.Combine(cache, "config.json"), "{}");

                StartupCleanup.CleanCache(baseDir);

                Assert.False(File.Exists(Path.Combine(cache, "update.ps1")));
                Assert.False(File.Exists(Path.Combine(cache, "update.log")));
                Assert.False(File.Exists(Path.Combine(cache, "SnapFindSetup_v1.exe")));
                Assert.False(Directory.Exists(Path.Combine(cache, "temp_update")));
                Assert.True(File.Exists(Path.Combine(cache, "config.json")));
            }
            finally
            {
                try { Directory.Delete(baseDir, recursive: true); } catch { }
            }
        }
    }
}
