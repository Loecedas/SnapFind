using System;
using System.IO;
using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    public class PluginDeleteDataTests
    {
        [Fact]
        public void DeletePlugin_RemovesPluginDirectoryAndPluginDataAndSecrets()
        {
            string root = Path.Combine(Path.GetTempPath(), "snapfind-delete-test-" + Guid.NewGuid().ToString("N"));
            string pluginDir = Path.Combine(root, "plugins", "Test.Delete.Data");
            string localRoot = Path.Combine(root, "local");
            string cacheRoot = Path.Combine(root, "cache");
            string localDataDir = Path.Combine(localRoot, "SnapFind", "plugin-data", "Test.Delete.Data");
            string directPluginDir = Path.Combine(localRoot, "SnapFind", "Test.Delete.Data");
            string cacheDataDir = Path.Combine(cacheRoot, "Test.Delete.Data");

            try
            {
                Directory.CreateDirectory(pluginDir);
                File.WriteAllText(Path.Combine(pluginDir, "plugin.json"),
                    "{ \"id\": \"Test.Delete.Data\", \"name\": \"Delete test\", \"entry\": \"x.dll\" }");
                Directory.CreateDirectory(localDataDir);
                File.WriteAllText(Path.Combine(localDataDir, "settings.json"), "{}");
                File.WriteAllText(Path.Combine(localDataDir, "secrets.bin"), "ciphertext");
                Directory.CreateDirectory(Path.Combine(directPluginDir, "history"));
                File.WriteAllText(Path.Combine(directPluginDir, "history", "shot.json"), "{}");
                Directory.CreateDirectory(cacheDataDir);
                File.WriteAllText(Path.Combine(cacheDataDir, "settings.json"), "{}");

                var (ok, msg) = PluginManager.DeletePlugin(pluginDir, localRoot, cacheRoot);

                Assert.True(ok, msg);
                Assert.False(Directory.Exists(pluginDir));
                Assert.False(Directory.Exists(localDataDir));
                Assert.False(File.Exists(Path.Combine(localDataDir, "secrets.bin")));
                Assert.False(Directory.Exists(directPluginDir));
                Assert.False(Directory.Exists(cacheDataDir));
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void DeletePluginUserData_DoesNotDeleteReservedHostDirectories()
        {
            string root = Path.Combine(Path.GetTempPath(), "snapfind-delete-test-" + Guid.NewGuid().ToString("N"));
            string reservedDir = Path.Combine(root, "SnapFind", "cache");
            try
            {
                Directory.CreateDirectory(reservedDir);
                File.WriteAllText(Path.Combine(reservedDir, "config.json"), "{}");
                PluginManager.DeletePluginUserData("cache", root, root);
                Assert.True(Directory.Exists(reservedDir));
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void DeletePluginUserData_HandlesMissingDirectories()
        {
            string root = Path.Combine(Path.GetTempPath(), "snapfind-delete-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                PluginManager.DeletePluginUserData("Missing.Plugin", root, root);
                Assert.True(true);
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }
    }
}
