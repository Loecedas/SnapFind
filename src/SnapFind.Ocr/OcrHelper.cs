using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SnapFind.Rapid;

namespace SnapFind
{
    public static partial class OcrHelper
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        [DllImport("psapi.dll", EntryPoint = "EmptyWorkingSet", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("mklml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "MKL_Free_Buffers", CharSet = CharSet.Ansi)]
        private static extern void MKL_Free_Buffers();

        [DllImport("mklml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "mkl_free_buffers", CharSet = CharSet.Ansi)]
        private static extern void mkl_free_buffers();

        private static object? _engine;

        // 方向分类：PP-OCRv6 没有 cls 模型，官方（含 RapidOcrNet 的 v6 预设）都复用 v5 的 PP-LCNet。
        internal const string RapidClsModelFile = "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx";

        internal static bool IsTinyModel(string? model) =>
            string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 档位 → det / rec / 词典 文件名。
        /// 随包只带默认档（tiny）；small 档不随包，文件缺失时自动回落 tiny，
        /// 避免用户切到 small 后直接报“模型缺失”。
        /// </summary>
        internal static (string Det, string Rec, string Dict) RapidModelFiles(string? model) => IsTinyModel(model)
            ? (TinyModelFiles.Det, TinyModelFiles.Rec, TinyModelFiles.Dict)
            : SmallModelFiles;

        private static readonly (string Det, string Rec, string Dict) TinyModelFiles =
            ("PP-OCRv6_det_tiny.onnx", "PP-OCRv6_rec_tiny.onnx", "ppocrv6_tiny_dict.txt");

        private static readonly (string Det, string Rec, string Dict) SmallModelFiles =
            ("PP-OCRv6_det_small.onnx", "PP-OCRv6_rec_small.onnx", "ppocrv6_dict.txt");

        /// <summary>按目录判断某档模型是否齐备（随包的只有 tiny）。</summary>
        internal static bool RapidModelSetAvailable(string? model, string modelsDir)
        {
            var files = RapidModelFiles(model);
            return File.Exists(Path.Combine(modelsDir, files.Det))
                && File.Exists(Path.Combine(modelsDir, files.Rec))
                && File.Exists(Path.Combine(modelsDir, files.Dict));
        }

        /// <summary>UI 用：当前安装里是否带了某个 Rapid 档位的模型文件。</summary>
        public static bool IsRapidTierAvailable(string? model)
        {
            try
            {
                string? modelsDir = ResolveRapidModelsDir();
                return modelsDir != null && RapidModelSetAvailable(model, modelsDir);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>下载档位模型时的落盘目录（目录不存在也可返回路径）。</summary>
        public static string ResolveRapidModelsDirectoryForInstall()
        {
            try
            {
                string? existing = ResolveRapidModelsDir();
                if (!string.IsNullOrWhiteSpace(existing)) return existing;
            }
            catch { }

            return Path.Combine(AppContext.BaseDirectory, "libs", "rapid", "rapid_models");
        }

        /// <summary>
        /// 组装 RapidOCR 的模型集合。
        /// 必须走 ModelSet 重载：它带上了 v6 检测所需的 0.5 归一化；
        /// 按路径的 InitModels 会沿用 v4/v5 的 ImageNet 归一化，v6 的 det 会漏检或框整体偏移。
        /// </summary>
        internal static RapidOcrModelSet CreateRapidModelSet(string? model, string detPath, string clsPath, string recPath, string keysPath) =>
            (IsTinyModel(model) ? RapidOcrModelSet.PPOCRv6Tiny : RapidOcrModelSet.PPOCRv6Small) with
            {
                DetModelPath = detPath,
                ClsModelPath = clsPath,
                RecModelPath = recPath,
                KeysPath = keysPath
            };
        private static readonly RapidOcrOptions RapidOptions = RapidOcrOptions.Default with
        {
            DoAngle = false,
            MaxSideLen = 1200,
            ImgResize = 1200,
            // 控制识别并行度为 2，平衡延迟与并发推理激活内存峰值。
            RecMaxDegreeOfParallelism = Math.Min(2, Environment.ProcessorCount)
        };


        // PP-OCRv6 主模型覆盖中/英/日+拉丁系（约50种语言）；每个 PP-OCRv5 语系 rec 模型

        // 覆盖一个文字体系（西里尔/阿拉伯/韩/天城/泰/希腊/拉丁增强）。

        // det/cls 与主引擎共享，语系引擎惰性加载（没截到对应文字永不加载、不占内存）。

        private sealed class ScriptModelInfo

        {

            public required string Id { get; init; }

            public required string RapidRecFile { get; init; }

            public required string RapidDictFile { get; init; }

            public required string PaddleRecDir { get; init; }

            public required string PaddleDictFile { get; init; }

        }

        private static readonly ScriptModelInfo[] ScriptModels =

        {

            new() { Id = "cyrillic",   RapidRecFile = "cyrillic_PP-OCRv5_rec_mobile.onnx",   RapidDictFile = "ppocrv5_cyrillic_dict.txt",   PaddleRecDir = "cyrillic_PP-OCRv5_rec_infer",   PaddleDictFile = "ppocrv5_cyrillic_dict.txt" },

            new() { Id = "arabic",     RapidRecFile = "arabic_PP-OCRv5_rec_mobile.onnx",     RapidDictFile = "ppocrv5_arabic_dict.txt",     PaddleRecDir = "arabic_PP-OCRv5_rec_infer",     PaddleDictFile = "ppocrv5_arabic_dict.txt" },

            new() { Id = "korean",     RapidRecFile = "korean_PP-OCRv5_rec_mobile.onnx",     RapidDictFile = "ppocrv5_korean_dict.txt",     PaddleRecDir = "korean_PP-OCRv5_rec_infer",     PaddleDictFile = "ppocrv5_korean_dict.txt" },

            new() { Id = "devanagari", RapidRecFile = "devanagari_PP-OCRv5_rec_mobile.onnx", RapidDictFile = "ppocrv5_devanagari_dict.txt", PaddleRecDir = "devanagari_PP-OCRv5_rec_infer", PaddleDictFile = "ppocrv5_devanagari_dict.txt" },

            new() { Id = "th",         RapidRecFile = "th_PP-OCRv5_rec_mobile.onnx",         RapidDictFile = "ppocrv5_th_dict.txt",         PaddleRecDir = "th_PP-OCRv5_rec_infer",         PaddleDictFile = "ppocrv5_th_dict.txt" },

            new() { Id = "el",         RapidRecFile = "el_PP-OCRv5_rec_mobile.onnx",         RapidDictFile = "ppocrv5_el_dict.txt",         PaddleRecDir = "el_PP-OCRv5_rec_infer",         PaddleDictFile = "ppocrv5_el_dict.txt" },

            new() { Id = "latin",      RapidRecFile = "latin_PP-OCRv5_rec_mobile.onnx",      RapidDictFile = "ppocrv5_latin_dict.txt",      PaddleRecDir = "latin_PP-OCRv5_rec_infer",      PaddleDictFile = "ppocrv5_latin_dict.txt" },

            new() { Id = "eslav",      RapidRecFile = "eslav_PP-OCRv5_rec_mobile.onnx",      RapidDictFile = "ppocrv5_eslav_dict.txt",      PaddleRecDir = "eslav_PP-OCRv5_rec_infer",      PaddleDictFile = "ppocrv5_eslav_dict.txt" },

            new() { Id = "ta",         RapidRecFile = "ta_PP-OCRv5_rec_mobile.onnx",         RapidDictFile = "ppocrv5_ta_dict.txt",         PaddleRecDir = "ta_PP-OCRv5_rec_infer",         PaddleDictFile = "ppocrv5_ta_dict.txt" },

            new() { Id = "te",         RapidRecFile = "te_PP-OCRv5_rec_mobile.onnx",         RapidDictFile = "ppocrv5_te_dict.txt",         PaddleRecDir = "te_PP-OCRv5_rec_infer",         PaddleDictFile = "ppocrv5_te_dict.txt" },

        };

        // 语系引擎池（惰性加载）与重赛状态。_fallbackLock 只保护这两个字段与引擎池，与主引擎的 _lock 分离。

        private static readonly Dictionary<string, object> _scriptEngines = new(StringComparer.OrdinalIgnoreCase);

        private static readonly object _fallbackLock = new object();

        private static bool _fallbackBusy;

        // 上次重赛胜出的语系：连续截同一语言时优先尝试，几乎一次命中

        private static string? _lastWinningScript;

        // 重赛失败冷却时间戳：空白图/不支持的文字避免每次都白跑一轮

        private static DateTime _lastRefineFailAt = DateTime.MinValue;

        // 语系包安装/删除期间暂停该语系的引擎创建，避免文件替换过程中被重新加载占用。

        private static readonly HashSet<string> _scriptPackUpdating = new(StringComparer.OrdinalIgnoreCase);

        private static Task? _initTask;

        private static System.Threading.Timer? _disposeTimer;

        private static string _currentModel = "";
        private static string _currentEngineKind = "";

        // 正在初始化中的引擎与模型标识：避免同一组合被重复初始化。
        private static string _initializingModel = "";
        private static string _initializingEngineKind = "";

        // 最近一次初始化失败的原因

        private static string _initError = "";

        // 引擎初始化超时时间（毫秒）：超时后优雅降级，不让 UI 无限期挂起

        private const int InitTimeoutMs = 60000;

        // 空闲多久后释放引擎并整理内存（低内存优先模式）。
        // 代价：距上次识别超过该时长，下一次识别要重新加载模型（几百毫秒级）；
        // 换来的是托盘常驻时不必一直压着 onnxruntime + 模型权重。

        private const int IdleTimeoutMs = 30000;

        // 多语系重赛前的前置守卫阈值（阶段 0 / 0.2）：旧逻辑只要出现 1 个可疑块就后台加载
        // 2~4 个 PP-OCRv5 语系 rec 模型（每个 7~13MB 权重 + 推理 workspace），
        // 而正常中文截图偶发 1 个低置信块很常见，内存代价与识别收益不成比例。

        // 可疑块数量达到该值才直接判为“主模型字典可能不覆盖这段文字”并重赛。
        // 取 2 而不是 1：单个可疑块多为局部噪声（图标水印、连续标点、被边缘切掉的半行字），
        // 是正常截图里的常见现象；2 个及以上分散的可疑块才更像整段文字落在主模型字典之外。
        private const int RefineSuspiciousBlockThresholdCount = 2;

        // 可疑块数未达阈值时，再按主结果整体平均置信度兜底：平均低于该值说明“坏块虽少、
        // 其余块也普遍偏烂”，不能因为坏块数量少就放过。取值 0.70：块级可疑线是 0.60
        // （见 FindSuspiciousBlocks），清晰截图各块平均通常在 0.85 以上；0.70 卡在
        // “刚过可疑线”与“清晰截图平均水平”之间，既不漏掉整体发糊/低质的截图，也不误伤主结果尚可的图。
        private const float RefineLowAverageScoreThreshold = 0.70f;

        // _lock guards the engine/timer/initTask state for short-lived mutations.

        private static readonly object _lock = new object();

        // _syncLock serializes long-lived inference operations against engine disposal/replacement

        // so that an in-flight OCR inference cannot collide with a model swap or timer-triggered

        // disposal (which previously caused ObjectDisposedException / NullReferenceException crashes).

        private static readonly object _syncLock = new object();

        // Tracks the number of in-flight OCR inference operations so that Dispose/StartInitialize

        // can wait for all current users of the engine to finish before tearing it down.

        private static int _inFlightCount = 0;

        // 诊断用运行统计：只记次数/耗时/错误，不记识别文本。

        private static int _recognizeCount = 0;

        private static long _lastRecognizeMs = 0;

        private static string _lastRecognizeError = "";

        private static int _lastRecognizeBlocks = 0;

        // 合并并延迟执行内存整理：避免每次 OCR 都强制 GC，也避免在调用方还持有 bitmap 时做整理。

        private static int _trimScheduled = 0;

        /// <summary>

        /// 后台精修后的更准确识别结果。

        /// 多语言自动路由（语系模型重赛）成功后通过该事件回传给结果窗口，窗口就地更新，不阻塞弹出。

        /// </summary>

        public static event Action<string>? RefinedTextReady;

        private static int _ortResolverRegistered;
        private static int _systemVcPreloaded;

        static OcrHelper()
        {
            EnsureNativeResolvers();
            EnsureRapidNativeDirectory(ResolveRapidLibsDir());
        }

        /// <summary>
        /// 为共享的 Microsoft.ML.OnnxRuntime 程序集注册原生库解析器，
        /// 防止 PaddleOCR 切换 SetDllDirectory 后误加载系统或 PATH 中的旧版 onnxruntime.dll。
        /// </summary>
        public static void EnsureNativeResolvers()
        {
            if (Interlocked.Exchange(ref _ortResolverRegistered, 1) != 0)
            {
                return;
            }

            try
            {
                NativeLibrary.SetDllImportResolver(
                    typeof(Microsoft.ML.OnnxRuntime.SessionOptions).Assembly,
                    ResolveOnnxRuntimeLibrary);
            }
            catch (InvalidOperationException)
            {
                // 同一程序集已被其他路径注册过解析器时保持幂等。
            }
        }

        private static IntPtr ResolveOnnxRuntimeLibrary(
            string libraryName,
            System.Reflection.Assembly assembly,
            DllImportSearchPath? searchPath)
        {
            string normalized = libraryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? libraryName[..^4]
                : libraryName;

            if (!string.Equals(normalized, "onnxruntime", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(normalized, "onnxruntime_providers_shared", StringComparison.OrdinalIgnoreCase))
            {
                return IntPtr.Zero;
            }

            string candidate = Path.Combine(ResolveRapidLibsDir(), normalized + ".dll");
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out IntPtr handle))
            {
                return handle;
            }

            return IntPtr.Zero;
        }

        /// <summary>
        /// 在将 SetDllDirectory 切到 libs\paddle 前优先锁定系统目录的 VC++ 运行库，
        /// 避免 libs\paddle 自带的旧版 msvcp140.dll 反向覆盖系统版本导致 OnnxRuntime ABI 冲突。
        /// </summary>
        internal static void SetPaddleNativeDirectory(string runtimeDirectory)
        {
            PreloadSystemVcRuntime();
            SetDllDirectory(runtimeDirectory);
        }

        private static void PreloadSystemVcRuntime()
        {
            if (Interlocked.Exchange(ref _systemVcPreloaded, 1) != 0)
            {
                return;
            }

            // 仅从 System32 尝试加载：若系统未安装则静默跳过，让 PaddleOCR 回落自带副本。
            string[] vcRuntimeDlls =
            {
                "vcruntime140.dll",
                "vcruntime140_1.dll",
                "msvcp140.dll",
                "concrt140.dll"
            };

            foreach (string dll in vcRuntimeDlls)
            {
                NativeLibrary.TryLoad(dll, typeof(OcrHelper).Assembly, DllImportSearchPath.System32, out _);
            }
        }

        /// <summary>
        /// 只有当 libs\rapid 里真的带了原生库时才切 DLL 搜索目录。
        /// 便携包把原生库内嵌在单文件里时，那个目录只有模型；这时调 SetDllDirectory
        /// 会把默认探测路径挤掉，反而加载失败。
        /// </summary>
        private static void EnsureRapidNativeDirectory(string directory)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(directory)
                    && Directory.Exists(directory)
                    && File.Exists(Path.Combine(directory, "onnxruntime.dll")))
                {
                    SetDllDirectory(directory);
                }
            }
            catch { }
        }


        // Start initialization asynchronously in the background using the user-selected model

        public static void Warmup() => StartInitialize();

        public static void StartInitialize()
        {
            string engineKind = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);
            string modelToLoad = ConfigManager.Current.OcrModel;

            // 插件 OCR 引擎不加载本地 Rapid/Paddle，识别时路由到插件。
            if (IsPluginEngine(engineKind))
            {
                object? oldEngine = null;
                lock (_lock)
                {
                    oldEngine = _engine;
                    _engine = null;
                    _currentEngineKind = engineKind;
                    _currentModel = "";
                    _initializingEngineKind = "";
                    _initializingModel = "";
                    _initTask = null;
                    _initError = "";
                }

                if (oldEngine != null) DisposeEngineWhenIdle(oldEngine);
                return;
            }

            object? engineToDispose;
            lock (_lock)
            {
                engineToDispose = EnsureEngineStartLocked(engineKind, modelToLoad);
            }

            if (engineToDispose != null)
            {
                DisposeEngineWhenIdle(engineToDispose);
            }
        }

        private static bool IsPluginEngine(string engineKind)
        {
            return !string.IsNullOrWhiteSpace(engineKind) &&
                   engineKind.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>

        /// 确保目标模型的引擎"已就绪"或"正在初始化"。

        /// 关键点：同一个模型已有初始化任务在跑时直接复用，绝不重复创建引擎。

        /// 旧逻辑只看 _engine == null，而引擎在初始化完成前一直是 null，

        /// 于是每次截图都会再起一个 PaddleOCREngine 构造（native 侧重复加载模型 + 争抢加载锁），

        /// 这正是"快捷键截图后要卡好几秒才弹出结果窗口"的主要来源。

        /// 调用方必须持有 _lock。

        /// </summary>

        private static object? EnsureEngineStartLocked(string engineKind, string modelToLoad)
        {
            if (_engine != null &&
                string.Equals(_currentEngineKind, engineKind, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_currentModel, modelToLoad, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            bool sameInitialization = string.Equals(_initializingEngineKind, engineKind, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_initializingModel, modelToLoad, StringComparison.OrdinalIgnoreCase);
            if (_initTask != null && !_initTask.IsCompleted && sameInitialization)
            {
                return null;
            }

            if (_initTask != null && _initTask.IsCompleted && sameInitialization
                && _engine == null && !string.IsNullOrEmpty(_initError))
            {
                return null;
            }

            object? engineToDispose = _engine;
            _engine = null;
            _currentEngineKind = engineKind;
            _currentModel = modelToLoad;
            _initializingEngineKind = engineKind;
            _initializingModel = modelToLoad;
            _initError = "";
            _initTask = Task.Run(() => InitializeInternal(engineKind, modelToLoad));
            try { DiagLog.Info("OCR", $"Initializing engine={engineKind} model={modelToLoad}"); } catch { }
            return engineToDispose;
        }

        // Wait for the background initialization task to complete

        public static Task EnsureInitializedAsync()

        {

            string engineKind = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);
            string modelToLoad = ConfigManager.Current.OcrModel;
            return EnsureInitializedForAsync(engineKind, modelToLoad);

        }

        /// <summary>按指定引擎/档位初始化；表格强制内置 OCR 时用这个入口，不再读配置。</summary>
        internal static async Task EnsureInitializedForAsync(string engineKind, string modelToLoad)

        {

            Task task;
            object? engineToDispose;
            lock (_lock)
            {
                engineToDispose = EnsureEngineStartLocked(engineKind, modelToLoad);

                task = _initTask ?? Task.CompletedTask;

            }

            if (engineToDispose != null)

            {

                DisposeEngineWhenIdle(engineToDispose);

            }

            if (task.IsCompleted)

            {

                // 引擎已就绪：直接返回，不做任何等待（这条路径是"秒出"的关键）

                await task.ConfigureAwait(false);

                EnsureEngineAvailable();

                return;

            }

            // 引擎尚未就绪：在后台等待初始化完成，绝不在 UI 线程上 Wait()/GetResult() 同步阻塞。

            Task finished = await Task.WhenAny(task, Task.Delay(InitTimeoutMs)).ConfigureAwait(false);

            if (finished != task)

            {

                throw new TimeoutException(Localization.IsEnglish

                    ? $"OCR model initialization timed out after {InitTimeoutMs / 1000}s"

                    : $"OCR 模型初始化超时（{InitTimeoutMs / 1000} 秒）");

            }

            await task.ConfigureAwait(false);

            EnsureEngineAvailable();

        }

        /// <summary>

        /// 初始化结束后检查引擎是否真的可用，失败时抛出带原因的异常（由调用方优雅降级）。

        /// </summary>

        private static void EnsureEngineAvailable()

        {

            bool ready;

            string error;

            lock (_lock)

            {

                ready = _engine != null;

                error = _initError;

            }

            if (!ready)

            {

                throw new InvalidOperationException(string.IsNullOrEmpty(error)

                    ? (Localization.IsEnglish ? "OCR engine is not available" : "OCR 引擎不可用")

                    : error);

            }

        }

        private static string FileStatus(string path) => $"{(File.Exists(path) ? "OK" : "MISSING")} {path}";

        private static string DirStatus(string path) => $"{(Directory.Exists(path) ? "OK" : "MISSING")} {path}";

        /// <summary>OCR 主引擎的生命周期状态：由引擎实例 / 初始化任务 / 错误推导的单一权威标签。</summary>
        public enum OcrEngineState
        {
            NotInitialized,
            Initializing,
            Ready,
            Failed
        }

        private static void InitializeInternal(string engineKind, string model)
        {
            try
            {
                if (string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase))
                {
                    string libsRapidDir = ResolveRapidLibsDir();
                    EnsureRapidNativeDirectory(libsRapidDir);
                    string modelsDir = ResolveRapidModelsDir()
                        ?? throw new DirectoryNotFoundException("libs\\rapid\\rapid_models");

                    // 随包只带默认档（tiny）；配置里残留 small 且文件不在时回落 tiny。
                    string rapidModel = RapidModelSetAvailable(model, modelsDir) ? model : "PP-OCRv6_tiny";
                    var modelFiles = RapidModelFiles(rapidModel);
                    string det = Path.Combine(modelsDir, modelFiles.Det);
                    string cls = Path.Combine(modelsDir, RapidClsModelFile);
                    string rec = Path.Combine(modelsDir, modelFiles.Rec);
                    string keys = Path.Combine(modelsDir, modelFiles.Dict);
                    foreach (string required in new[] { det, cls, rec, keys })
                    {
                        if (!File.Exists(required))
                        {
                            throw new FileNotFoundException("RapidOCR model file is missing.", required);
                        }
                    }

                    EnsureRapidNativeDirectory(ResolveRapidLibsDir());
                    var rapidEngine = new RapidOcr();
                    using var sessionOptions = RapidOcr.GetDefaultSessionOptions(Math.Min(4, Environment.ProcessorCount));
                    sessionOptions.EnableCpuMemArena = false;
                    sessionOptions.EnableMemoryPattern = false;
                    sessionOptions.InterOpNumThreads = 1;
                    sessionOptions.ExecutionMode = Microsoft.ML.OnnxRuntime.ExecutionMode.ORT_SEQUENTIAL;
                    rapidEngine.InitModels(CreateRapidModelSet(rapidModel, det, cls, rec, keys), sessionOptions);

                    lock (_lock)
                    {
                        _engine = rapidEngine;
                        _initError = "";
                    }
                    return;
                }

                Environment.SetEnvironmentVariable("GLOG_minloglevel", "3");
                string runtimeDirectory = PaddleRuntimeManager.RuntimeDirectory;
                if (!PaddleRuntimeManager.IsInstalledFor(model))
                {
                    throw new InvalidOperationException(Localization.IsEnglish
                        ? "PaddleOCR runtime is not installed. Install it from Settings > OCR & Language."
                        : "PaddleOCR 运行库尚未安装，请在“设置 > OCR 与语言”中下载。 ");
                }

                SetPaddleNativeDirectory(runtimeDirectory);
                object paddleEngine = PaddleOcrBridge.CreateEngine(runtimeDirectory, model);
                lock (_lock)
                {
                    _engine = paddleEngine;
                    _initError = "";
                }
            }
            catch (Exception ex)
            {
                lock (_lock)
                {
                    _initError = ex.Message;
                }
                try { DiagLog.Error("OCR", "Engine initialization failed", ex); } catch { }
            }
            finally
            {
                RequestMemoryTrim(1500);
            }
        }

        private static string ResolveRapidLibsDir()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "libs", "rapid"),
                Path.Combine(baseDir, "..", "..", "..", "libs", "rapid"),
                Path.Combine(baseDir, "..", "..", "..", "..", "libs", "rapid")
            };
            return candidates.Select(Path.GetFullPath).FirstOrDefault(Directory.Exists)
                ?? Path.Combine(baseDir, "libs", "rapid");
        }

        private static string ResolvePaddleLibsDir()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "libs", "paddle"),
                Path.Combine(baseDir, "..", "..", "..", "libs", "paddle"),
                Path.Combine(baseDir, "..", "..", "..", "..", "libs", "paddle")
            };
            return candidates.Select(Path.GetFullPath).FirstOrDefault(Directory.Exists)
                ?? PaddleRuntimeManager.RuntimeDirectory;
        }

        /// <summary>程序目录中的 Rapid 语系包目录（内置/旧版包与主模型所在）；用户存储根由 ModelPacks.GetStorageRoot 决定。</summary>
        public static string GetRapidModelsDirectory()
        {
            return Path.Combine(ResolveRapidLibsDir(), "rapid_models");
        }

        /// <summary>程序目录中的 Paddle 语系包目录（内置/旧版包与主模型所在）；用户存储根由 ModelPacks.GetStorageRoot 决定。</summary>
        public static string GetPaddleInferenceDirectory()
        {
            return Path.Combine(ResolvePaddleLibsDir(), "inference");
        }

        /// <summary>PaddleOCR 运行库是否可用（下载/运行 Paddle 语系包的前置条件）。</summary>
        public static bool IsPaddleRuntimeAvailable()
        {
            try
            {
                if (PaddleRuntimeManager.IsInstalledFor(ConfigManager.Current.OcrModel)) return true;

                // 开发态：仓库 libs/paddle 可能只有运行库与主模型，未写入 bin 输出目录。
                string runtimeDirectory = ResolvePaddleLibsDir();
                if (!File.Exists(Path.Combine(runtimeDirectory, "PaddleOCRSharp.dll"))) return false;
                if (!File.Exists(Path.Combine(runtimeDirectory, "PaddleOCR.dll"))) return false;

                string size = string.Equals(ConfigManager.Current.OcrModel, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase)
                    ? "tiny"
                    : "small";
                return Directory.Exists(Path.Combine(runtimeDirectory, "inference", $"PP-OCRv6_{size}_det_infer"))
                    && Directory.Exists(Path.Combine(runtimeDirectory, "inference", $"PP-OCRv6_{size}_rec_infer"));
            }
            catch
            {
                return false;
            }
        }

        // 触发：主模型（PP-OCRv6）输出的文本块"可疑"（识别置信度低 / 空文本 / 只剩标点），

        // 或整图零文本块（v6 字典外文字会被整体丢弃，如韩语、阿拉伯语）。

        // 处理：后台按优先级用语系模型重赛，胜者结果经 RefinedTextReady 就地回填，不阻塞主链路。

        /// <summary>

        /// 找出主模型结果里"可疑"的文本块索引。

        /// v6 遇到字典外文字时的典型表现：俄语块只剩 ", ! ?"、生僻乱码置信度塌掉、或直接丢行。

        /// </summary>

    }

}

