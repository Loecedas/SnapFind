using System;
using System.Collections.Generic;
using System.IO;

namespace SnapFind
{
    /// <summary>
    /// 旧「Paddle 版 / Rapid 版」双版本时代 → 单一版本 的一次性升级迁移。
    ///
    /// 背景：旧版 Paddle 版把 PaddleOCR 运行库直接摊在 {app}\libs 根目录
    /// （PaddleOCR.dll、paddle_inference.dll、*.dll、inference\**），而新版固定在
    /// {app}\libs\paddle 并要求 PaddleOCRSharp 6.2.0 + PP-OCRv6 模型，旧文件既不会被
    /// 识别也不会被加载（PaddleRuntimeManager.IsInstalledFor / ResolvePaddleLibsDir 都只看新路径）。
    ///
    /// 由此产生两个必须处理的问题：
    ///   1) 旧 Paddle 版用户的 config.json 里 OcrEngine=PaddleOCR，升级后第一次识别会直接抛
    ///      「PaddleOCR 运行库尚未安装」。这里回落到随包内置的 RapidOCR，保证开箱即用；
    ///   2) 旧运行库残留约 250–300MB。安装版由 src\setup.iss 的 [InstallDelete] 清理，
    ///      便携版没有安装程序，所以由这里补一次自清理（只删旧版已知的运行时物证）。
    /// </summary>
    public static class LegacyOcrMigration
    {
        /// <summary>本次进程已执行过迁移（避免重复跑）。</summary>
        private static bool _applied;

        /// <summary>用户在迁移提示里选了“重新下载运行库”，设置页加载后自动开始下载。</summary>
        private static bool _pendingPaddleInstall;

        /// <summary>配置里的引擎已从 PaddleOCR 回落到 RapidOCR（调用方据此提示一次）。</summary>
        public static bool EngineFellBackToRapid { get; private set; }

        /// <summary>安装器在删除旧 Paddle 卸载项前写入的标记文件（安装版升级专用）。</summary>
        public const string InstallerMarkerFileName = "legacy-paddle.migration";

        private static string InstallerMarkerPath =>
            Path.Combine(AppContext.BaseDirectory, "cache", InstallerMarkerFileName);

        private const string LegacyPaddleUninstallKey =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind-Paddle_is1";

        /// <summary>需要用户就“是否重新下载 PaddleOCR 运行库”做一次决定。</summary>
        public static bool NeedsPaddleRestoreDecision =>
            EngineFellBackToRapid && ConfigManager.Current.PaddleRestorePending;

        /// <summary>程序目录 libs 根下的旧版 PaddleOCR 运行库目录/文件（新布局下这些位置只应有 rapid / paddle 子目录）。</summary>
        private static string LibsRoot => Path.Combine(AppContext.BaseDirectory, "libs");

        /// <summary>
        /// 启动时调用一次（必须在任何 OCR 初始化、设置窗口读取配置之前）。
        /// </summary>
        public static void RunOnce()
        {
            if (_applied) return;
            _applied = true;

            try
            {
                ApplyEngineFallback();
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "legacy engine migration failed", ex); } catch { }
            }
        }

        /// <summary>
        /// 旧 Paddle 版用户：配置仍是 PaddleOCR，但新位置没有可用运行库 → 回落 RapidOCR 并保存。
        /// 旧配置（没有 OcrEngine 字段）被默认成 RapidOCR 时，靠旧版物证识别并标记待恢复。
        /// 已经下载过新版 PaddleOCR 运行库的用户不受影响（引擎保持 PaddleOCR）。
        /// </summary>
        private static void ApplyEngineFallback()
        {
            string engine = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);

            if (string.Equals(engine, "PaddleOCR", StringComparison.OrdinalIgnoreCase))
            {
                if (PaddleRuntimeManager.IsInstalledFor(ConfigManager.Current.OcrModel)) return;

                ConfigManager.Current.OcrEngine = "RapidOCR";
                // 记住用户原本的偏好：等重新下载运行库成功后自动恢复 PaddleOCR。
                ConfigManager.Current.PaddleRestorePending = true;
                ConfigManager.Save();
                EngineFellBackToRapid = true;
                try
                {
                    DiagLog.Info("OCR", "legacy migration: PaddleOCR runtime missing, switched engine to RapidOCR");
                }
                catch { }
                return;
            }

            // 旧版 config.json 没有 OcrEngine 字段，反序列化会直接得到 RapidOCR 默认值；
            // 旧用户也可能从未保存过设置（根本没有 config.json）。两种都靠旧版物证补上身份识别。
            if (ConfigManager.LastLoadHadOcrEngineField && ConfigManager.LastLoadHadConfigFile) return;
            if (ConfigManager.Current.PaddleRestorePending) return;
            if (PaddleRuntimeManager.IsInstalledFor(ConfigManager.Current.OcrModel)) return;
            if (!HasLegacyPaddleEvidence()) return;

            ConfigManager.Current.PaddleRestorePending = true;
            ConfigManager.Save();
            EngineFellBackToRapid = true;
            ConsumeInstallerMarker();
            try
            {
                DiagLog.Info("OCR", "legacy migration: Paddle edition detected from legacy artifacts, restore offered");
            }
            catch { }
        }

        private static bool HasLegacyPaddleEvidence()
        {
            try
            {
                if (File.Exists(InstallerMarkerPath)) return true;

                string libs = LibsRoot;
                if (File.Exists(Path.Combine(libs, "PaddleOCR.dll"))) return true;
                if (File.Exists(Path.Combine(libs, "paddle_inference.dll"))) return true;
                if (Directory.Exists(Path.Combine(libs, "inference"))) return true;

                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(LegacyPaddleUninstallKey, false);
                return key != null;
            }
            catch
            {
                return false;
            }
        }

        private static void ConsumeInstallerMarker()
        {
            try
            {
                if (File.Exists(InstallerMarkerPath)) File.Delete(InstallerMarkerPath);
            }
            catch { }
        }

        /// <summary>用户在迁移提示里选择“重新下载运行库”：标记待下载，设置页加载后自动开始。</summary>
        public static void RequestPaddleRestore()
        {
            _pendingPaddleInstall = true;
        }

        /// <summary>取出并清除“待下载”标记（只消费一次）。</summary>
        public static bool TakePaddleRestoreRequest()
        {
            if (!_pendingPaddleInstall) return false;
            _pendingPaddleInstall = false;
            return true;
        }

        /// <summary>用户选择“先用 RapidOCR”：清掉偏好恢复标记，不再提示。</summary>
        public static void DeclinePaddleRestore()
        {
            try
            {
                if (!ConfigManager.Current.PaddleRestorePending) return;
                ConfigManager.Current.PaddleRestorePending = false;
                ConfigManager.Save();
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "decline paddle restore failed", ex); } catch { }
            }
        }

        /// <summary>
        /// 旧版 Paddle 运行库残留（只匹配旧版打包时的已知物证，绝不动 libs\rapid / libs\paddle）。
        /// </summary>
        private static List<string> FindLegacyRuntimeArtifacts()
        {
            var artifacts = new List<string>();
            try
            {
                string libs = LibsRoot;
                if (!Directory.Exists(libs)) return artifacts;

                // 旧版：libs 根目录平铺运行库 DLL；新布局根目录只有 rapid / paddle 两个子目录。
                foreach (string file in Directory.EnumerateFiles(libs, "*.dll"))
                {
                    artifacts.Add(file);
                }

                // 旧版：主模型与词典放在 libs\inference（新布局是 libs\paddle\inference）。
                string legacyInference = Path.Combine(libs, "inference");
                if (Directory.Exists(legacyInference))
                {
                    artifacts.Add(legacyInference);
                }

                // lite 包已不再投放、代码也不再引用的旧 Rapid 模型与词典（旧版会残留约 10MB）。
                // PP-OCRv4 的 det 已被 v6 取代，v2.0 方向分类被 v5 的 PP-LCNet 取代，升级后一并清掉。
                foreach (string stale in new[]
                {
                    "ch_PP-OCRv4_rec_mobile.onnx",
                    "ch_PP-OCRv4_det_mobile.onnx",
                    "ch_ppocr_mobile_v2.0_cls_mobile.onnx",
                    "ppocr_keys.txt"
                })
                {
                    string path = Path.Combine(libs, "rapid", "rapid_models", stale);
                    if (File.Exists(path)) artifacts.Add(path);
                }
            }
            catch { }
            return artifacts;
        }

        /// <summary>
        /// 清理旧版 Paddle 运行库残留，返回释放的字节数（0 表示没有残留）。
        /// 只删旧版打包产物，失败（占用/权限）时静默跳过，不影响启动。
        /// </summary>
        public static long PurgeLegacyRuntime()
        {
            long purged = 0;
            foreach (string artifact in FindLegacyRuntimeArtifacts())
            {
                try
                {
                    if (Directory.Exists(artifact))
                    {
                        foreach (string file in Directory.EnumerateFiles(artifact, "*", SearchOption.AllDirectories))
                        {
                            try { purged += new FileInfo(file).Length; } catch { }
                        }
                        Directory.Delete(artifact, true);
                    }
                    else if (File.Exists(artifact))
                    {
                        long size = 0;
                        try { size = new FileInfo(artifact).Length; } catch { }
                        File.Delete(artifact);
                        purged += size;
                    }
                }
                catch (Exception ex)
                {
                    try { DiagLog.Warn("OCR", $"legacy paddle artifact not removed: {artifact}: {ex.Message}"); } catch { }
                }
            }

            if (purged > 0)
            {
                try { DiagLog.Info("OCR", $"legacy paddle runtime purged: {purged / (1024 * 1024)} MB"); } catch { }
            }
            return purged;
        }
    }
}
