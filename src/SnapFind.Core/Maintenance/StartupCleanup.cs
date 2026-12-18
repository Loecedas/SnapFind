using System;
using System.IO;
using System.Threading;

namespace SnapFind
{
    /// <summary>启动后的后台清理：程序目录 cache 里的旧更新残留 + %TEMP% 临时残留。</summary>
    public static class StartupCleanup
    {
        public static void Run(string baseDir, string? tempRoot = null)
        {
            CleanCache(baseDir);
            TempResidueCleaner.Cleanup(tempRoot);
        }

        public static void CleanCache(string baseDir)
        {
            if (string.IsNullOrWhiteSpace(baseDir)) return;

            try
            {
                string cacheDir = Path.Combine(baseDir, "cache");
                string updaterExe = Path.Combine(cacheDir, "temp_updater.exe");

                // 等待最多 5 秒，直到 temp_updater.exe 进程完全退出并释放文件锁
                for (int i = 0; i < 10; i++)
                {
                    if (!File.Exists(updaterExe)) break;
                    try
                    {
                        File.Delete(updaterExe);
                        break;
                    }
                    catch
                    {
                        Thread.Sleep(500);
                    }
                }

                TryDeleteFile(Path.Combine(cacheDir, "update.ps1"));
                TryDeleteFile(Path.Combine(cacheDir, "update.log"));
                TryDeleteDirectory(Path.Combine(cacheDir, "temp_update"));

                if (Directory.Exists(cacheDir))
                {
                    string[] patterns = { "SnapFindSetup_*.exe", "SnapFindPortable_*.7z.exe", "SnapFindPortable_*.zip", "SnapFindUpdate_*.exe" };
                    foreach (string pattern in patterns)
                    {
                        try
                        {
                            foreach (string file in Directory.GetFiles(cacheDir, pattern))
                            {
                                TryDeleteFile(file);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
        }
    }
}
