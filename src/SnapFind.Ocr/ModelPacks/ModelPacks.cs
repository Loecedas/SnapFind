using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    /// <summary>语系包对应的 OCR 引擎（文件格式不同：Rapid=ONNX，Paddle=Paddle Inference）。</summary>
    public enum ModelPackEngine
    {
        Rapid,
        Paddle
    }

    /// <summary>语系包在磁盘上的状态。Installed 以“文件齐全且大小与官方清单一致”为准（安装时已做过 SHA256 校验）。</summary>
    public enum ModelPackState
    {
        Missing,
        Installed,
        Corrupt
    }

    /// <summary>
    /// 语系包当前进行中的活动。旧实现只有 Busy=true，UI 无法区分“正在安装”和“正在删除”，
    /// 删除时也会显示“正在安装…”。
    /// </summary>
    public enum ModelPackActivity
    {
        None,
        Installing,
        Removing
    }

    /// <summary>语系包 UI 契约（名称/覆盖语种/大小/安装状态/下载进度）。Progress 为 0–100；Bundled 表示来自程序目录的内置包（不可删除）。</summary>
    public sealed record ModelPackInfo(
        string Id,
        ModelPackEngine Engine,
        string NameZh,
        string NameEn,
        string CoverageZh,
        string CoverageEn,
        long Bytes,
        bool Installed,
        bool Busy,
        double Progress,
        string Error,
        bool Bundled = false,
        ModelPackActivity Activity = ModelPackActivity.None);

    /// <summary>
    /// 语系模型按需下载 / 删除。
    /// 下载源固定为 RapidAI/RapidOCR v3.10.0（ModelScope），文件清单、大小与 SHA256 见
    /// Resources/modelpacks.json；模型文件哈希取自官方 python/rapidocr/default_models.yaml，
    /// 词典哈希由 ModelScope 实际文件计算后写死。
    /// 下载完成后先校验临时文件，再原子替换到目标目录；支持取消、失败回退与并发保护。
    /// </summary>
    public static partial class ModelPacks
    {
        private const string ManifestResourceName = "SnapFind.Resources.modelpacks.json";
        private const string UserAgent = "SnapFind/2.7.17";

        // 串行化所有语系包文件操作（下载/删除），避免并发替换同一目录。
        private static readonly SemaphoreSlim FileGate = new SemaphoreSlim(1, 1);

        // 下载用共享 HttpClient（跟随重定向，10 分钟超时）。
        private static readonly HttpClient Http = CreateHttpClient();

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, PackRuntimeState> RuntimeStates =
            new Dictionary<string, PackRuntimeState>(StringComparer.OrdinalIgnoreCase);

        // 存储根解析缓存：按“配置值”失效；程序目录权限变化可通过 ResetStorageRootCache 强制重算。
        private static readonly object StorageSync = new object();
        private static readonly Dictionary<ModelPackEngine, StorageCacheEntry> StorageCache =
            new Dictionary<ModelPackEngine, StorageCacheEntry>();

        private sealed class StorageCacheEntry
        {
            public string Configured = string.Empty;
            public string Root = string.Empty;
        }

        private static Manifest? _manifest;

        /// <summary>任一语系包状态变化（开始/结束下载、进度、失败、删除）时触发；可能在后台线程触发，UI 需自行切回主线程。</summary>
        public static event Action? Changed;


        public static IReadOnlyList<ModelPackInfo> GetPacks(ModelPackEngine engine)
        {
            Manifest manifest = GetManifest();
            var result = new List<ModelPackInfo>(manifest.Packs.Count);
            foreach (ManifestPack pack in manifest.Packs)
            {
                ModelPackState state = GetState(engine, pack.Id);
                PackRuntimeState runtime = GetRuntimeState(Key(engine, pack.Id));
                long bytes = ResolveFilesAt(engine, pack, GetStorageRoot(engine)).Sum(item => item.File.Bytes);
                bool bundled = state == ModelPackState.Installed && IsBundled(engine, pack.Id);
                result.Add(new ModelPackInfo(
                    pack.Id,
                    engine,
                    pack.NameZh,
                    pack.NameEn,
                    pack.CoverageZh,
                    pack.CoverageEn,
                    bytes,
                    state == ModelPackState.Installed,
                    runtime.Busy,
                    runtime.Progress,
                    runtime.Error,
                    bundled,
                    runtime.Activity));
            }
            return result;
        }

        public static bool IsInstalled(ModelPackEngine engine, string id)
        {
            return GetState(engine, id) == ModelPackState.Installed;
        }

        /// <summary>
        /// 检查语系包文件状态（用户存储根 + 程序目录内置包）：
        /// 任一位置文件齐全且大小符合清单 → Installed；只有部分文件/大小不符 → Corrupt；都没有 → Missing。
        /// 只做文件系统检查（不重新计算 SHA256），安装/修复时会校验哈希。
        /// </summary>
        public static ModelPackState GetState(ModelPackEngine engine, string id)
        {
            ManifestPack pack = GetPack(id);
            string userRoot = GetStorageRoot(engine);
            string programRoot = GetProgramPackDirectory(engine);
            bool sameRoot = PathsEqual(userRoot, programRoot);

            if (IsCompleteAt(engine, pack, userRoot)) return ModelPackState.Installed;
            if (!sameRoot && IsCompleteAt(engine, pack, programRoot)) return ModelPackState.Installed;

            bool any = HasAnyFileAt(engine, pack, userRoot);
            if (!sameRoot) any |= HasAnyFileAt(engine, pack, programRoot);
            return any ? ModelPackState.Corrupt : ModelPackState.Missing;
        }

        /// <summary>
        /// 程序目录中的内置/离线包（完整离线版或旧版本）：文件齐全但位于程序目录且没有 SnapFind 下载标记，属于 bundled，不可通过设置页删除。
        /// 用户存储根中的同名包优先；若用户根已完整安装则不算 bundled。
        /// </summary>
        public static bool IsBundled(ModelPackEngine engine, string id)
        {
            ManifestPack pack = GetPack(id);
            string userRoot = GetStorageRoot(engine);
            string programRoot = GetProgramPackDirectory(engine);
            if (PathsEqual(userRoot, programRoot))
            {
                return IsCompleteAt(engine, pack, programRoot) && !IsManagedPack(programRoot, id);
            }
            if (IsCompleteAt(engine, pack, userRoot)) return false;
            return IsCompleteAt(engine, pack, programRoot) && !IsManagedPack(programRoot, id);
        }

        /// <summary>已安装语系包占用的磁盘字节数（用户存储根 + 程序目录内置包，两处都统计）。</summary>
        public static long GetInstalledBytes(ModelPackEngine engine)
        {
            Manifest manifest = GetManifest();
            long total = 0;
            foreach (ManifestPack pack in manifest.Packs)
            {
                string userRoot = GetStorageRoot(engine);
                string programRoot = GetProgramPackDirectory(engine);
                bool sameRoot = PathsEqual(userRoot, programRoot);

                foreach (string root in sameRoot ? new[] { userRoot } : new[] { userRoot, programRoot })
                {
                    if (!IsCompleteAt(engine, pack, root)) continue;
                    foreach (var (_, path) in ResolveFilesAt(engine, pack, root))
                    {
                        try
                        {
                            var info = new FileInfo(path);
                            if (info.Exists) total += info.Length;
                        }
                        catch
                        {
                            // 统计失败按 0 处理，不影响其它包。
                        }
                    }
                }
            }
            return total;
        }


        /// <summary>
        /// 语系包存储根（单引擎的包目录，不含 rapid_models/inference 之类的程序子目录）：
        /// 1) 配置 ModelPackStorageRoot 非空且可写 → {配置根}\{rapid|paddle}；
        /// 2) 程序目录可写 → 程序内置目录（保持旧行为；安装版在 Program Files 通常只读）；
        /// 3) 回退 %LOCALAPPDATA%\SnapFind\model-packs\{rapid|paddle}。
        /// </summary>
        public static string GetStorageRoot(ModelPackEngine engine)
        {
            string configured = string.Empty;
            try { configured = (ConfigManager.Current.ModelPackStorageRoot ?? string.Empty).Trim(); } catch { }

            lock (StorageSync)
            {
                if (StorageCache.TryGetValue(engine, out StorageCacheEntry? cached)
                    && string.Equals(cached.Configured, configured, StringComparison.Ordinal)
                    && !string.IsNullOrEmpty(cached.Root))
                {
                    return cached.Root;
                }
            }

            string root = ResolveStorageRoot(engine, configured);
            lock (StorageSync)
            {
                StorageCache[engine] = new StorageCacheEntry { Configured = configured, Root = root };
            }
            return root;
        }

        /// <summary>清除存储根缓存（配置被外部修改、程序目录权限变化或下载因权限失败后调用）。</summary>
        public static void ResetStorageRootCache()
        {
            lock (StorageSync)
            {
                StorageCache.Clear();
            }
        }

        /// <summary>写临时文件探测目录可写；目录不存在时先创建。任何异常都返回 false。</summary>
        public static bool IsWritable(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) return false;
            string probe = string.Empty;
            try
            {
                Directory.CreateDirectory(directory);
                probe = Path.Combine(directory, ".snapfind-write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.None))
                {
                    stream.WriteByte(0);
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                try
                {
                    if (probe.Length > 0 && File.Exists(probe)) File.Delete(probe);
                }
                catch
                {
                    // 探测文件残留不影响功能。
                }
            }
        }

        /// <summary>
        /// 设置语系包存储根：null/空白 = 恢复自动。非空时检查路径可创建、可写，并预检 rapid/paddle 子目录；
        /// 成功后写入 ConfigManager.Current.ModelPackStorageRoot 并保存配置。
        /// </summary>
        public static bool TrySetStorageRoot(string? path, out string error)
        {
            error = string.Empty;
            bool en = Localization.IsEnglish;
            string normalized = (path ?? string.Empty).Trim();
            string previous = ConfigManager.Current.ModelPackStorageRoot ?? string.Empty;

            if (normalized.Length == 0)
            {
                try
                {
                    ConfigManager.Current.ModelPackStorageRoot = string.Empty;
                    ConfigManager.Save();
                    ResetStorageRootCache();
                    return true;
                }
                catch (Exception ex)
                {
                    ConfigManager.Current.ModelPackStorageRoot = previous;
                    error = ex.Message;
                    return false;
                }
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(normalized);
            }
            catch (Exception ex)
            {
                error = (en ? "Invalid path: " : "路径无效：") + ex.Message;
                return false;
            }

            if (File.Exists(fullPath))
            {
                error = en ? "The selected path is a file, not a folder." : "所选路径是文件，不是文件夹。";
                return false;
            }

            try
            {
                Directory.CreateDirectory(fullPath);
            }
            catch (Exception ex)
            {
                error = (en ? "Cannot create the folder: " : "无法创建目录：") + ex.Message;
                return false;
            }

            if (!IsWritable(fullPath))
            {
                error = en ? "The selected folder is not writable." : "所选目录不可写。";
                return false;
            }

            foreach (string leaf in new[] { "rapid", "paddle" })
            {
                string candidate = Path.Combine(fullPath, leaf);
                if (IsWritable(candidate)) continue;
                error = en
                    ? $"The subfolder '{leaf}' cannot be created or written."
                    : $"无法创建或写入子目录“{leaf}”。";
                return false;
            }

            try
            {
                ConfigManager.Current.ModelPackStorageRoot = fullPath;
                ConfigManager.Save();
            }
            catch (Exception ex)
            {
                ConfigManager.Current.ModelPackStorageRoot = previous;
                error = (en ? "Cannot save the setting: " : "无法保存设置：") + ex.Message;
                return false;
            }

            ResetStorageRootCache();
            return true;
        }

        /// <summary>语系包下载源说明（UI 用）。华为云只镜像 PaddleOCR 运行库，语系包固定从 ModelScope 获取。</summary>
        public static string GetPackSourceLabel()
        {
            return "ModelScope";
        }

        /// <summary>程序目录中的语系包目录（内置/离线包）；与用户存储根无关。</summary>
        public static string GetProgramPackDirectory(ModelPackEngine engine)
        {
            return engine == ModelPackEngine.Rapid
                ? OcrHelper.GetRapidModelsDirectory()
                : OcrHelper.GetPaddleInferenceDirectory();
        }

        /// <summary>
        /// 解析某语系包当前生效的文件位置（用户存储根优先，其次程序目录内置包）。
        /// Rapid 返回 onnx 与词典文件路径；Paddle 返回 rec 目录与词典文件路径；bundled 表示来自程序目录。
        /// </summary>
        internal static bool TryResolvePackFiles(
            ModelPackEngine engine, string id, out string recPath, out string dictPath, out bool bundled)
        {
            recPath = string.Empty;
            dictPath = string.Empty;
            bundled = false;

            ManifestPack pack = GetPack(id);
            string userRoot = GetStorageRoot(engine);
            string programRoot = GetProgramPackDirectory(engine);
            bool sameRoot = PathsEqual(userRoot, programRoot);

            if (IsCompleteAt(engine, pack, userRoot))
            {
                ResolvePair(engine, pack, userRoot, out recPath, out dictPath);
                bundled = sameRoot && !IsManagedPack(userRoot, id); // 自动模式下程序目录可写时，两个根是同一个目录
                return recPath.Length > 0 && dictPath.Length > 0;
            }

            if (!sameRoot && IsCompleteAt(engine, pack, programRoot))
            {
                ResolvePair(engine, pack, programRoot, out recPath, out dictPath);
                bundled = !IsManagedPack(programRoot, id);
                return recPath.Length > 0 && dictPath.Length > 0;
            }

            return false;
        }

        private static string ResolveStorageRoot(ModelPackEngine engine, string configured)
        {
            string leaf = engine == ModelPackEngine.Rapid ? "rapid" : "paddle";

            if (!string.IsNullOrWhiteSpace(configured))
            {
                try
                {
                    string candidate = Path.Combine(Path.GetFullPath(configured), leaf);
                    if (IsWritable(candidate)) return candidate;
                }
                catch
                {
                    // 配置路径无效时按自动规则回退。
                }
            }

            string programRoot = GetProgramPackDirectory(engine);
            try
            {
                if (IsWritable(programRoot)) return programRoot;
            }
            catch
            {
                // 程序目录不可写时继续回退。
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Path.Combine(AppContext.BaseDirectory, "cache");
            }
            string fallback = Path.Combine(localAppData, "SnapFind", "model-packs", leaf);
            try { Directory.CreateDirectory(fallback); } catch { }
            return fallback;
        }

        private static bool PathsEqual(string left, string right)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsCompleteAt(ModelPackEngine engine, ManifestPack pack, string root)
        {
            try
            {
                foreach (var (file, path) in ResolveFilesAt(engine, pack, root))
                {
                    var info = new FileInfo(path);
                    if (!info.Exists || info.Length != file.Bytes) return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool HasAnyFileAt(ModelPackEngine engine, ManifestPack pack, string root)
        {
            try
            {
                foreach (var (_, path) in ResolveFilesAt(engine, pack, root))
                {
                    try
                    {
                        if (new FileInfo(path).Exists) return true;
                    }
                    catch
                    {
                    }
                }

                if (engine == ModelPackEngine.Paddle && !string.IsNullOrEmpty(pack.Paddle?.Directory))
                {
                    if (Directory.Exists(Path.Combine(root, pack.Paddle!.Directory!))) return true;
                }
            }
            catch
            {
            }
            return false;
        }

    }
}
