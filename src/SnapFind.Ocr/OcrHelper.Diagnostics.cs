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
using RapidOcrNet;
using SkiaSharp;


namespace SnapFind
{
    public static partial class OcrHelper
    {
        public sealed class OcrDiagnosticSnapshot
        {
            public OcrEngineState State { get; init; }
            public string ConfiguredModel { get; init; } = "";
            public string CurrentModel { get; init; } = "";
            public string InitializingModel { get; init; } = "";
            public bool EngineReady { get; init; }
            public string InitError { get; init; } = "";
            public string InitTaskStatus { get; init; } = "None";
            public int InFlightCount { get; init; }
            public int InitTimeoutMs { get; init; }
            public string ModelsDir { get; init; } = "";
            public string FallbackBusy { get; init; } = "unknown";
            public string LastWinningScript { get; init; } = "";
            public string LastRefineFailAt { get; init; } = "";
            public IReadOnlyList<string> ScriptEngines { get; init; } = new List<string>();
            public IReadOnlyList<string> ModelFiles { get; init; } = new List<string>();
            public int RecognizeCount { get; init; }
            public long LastRecognizeMs { get; init; }
            public int LastRecognizeBlocks { get; init; }
            public string LastRecognizeError { get; init; } = "";
        }

        public static OcrDiagnosticSnapshot GetDiagnosticSnapshot()
        {
            bool ready;
            string initError;
            string current;
            string initializing;
            string initStatus;
            string engineKind;
            bool initRunning;
            lock (_lock)
            {
                ready = _engine != null;
                initError = _initError ?? "";
                current = _currentModel ?? "";
                initializing = _initializingModel ?? "";
                initStatus = _initTask == null ? "None" : (_initTask.IsCompleted ? "Completed" : "Running");
                initRunning = _initTask != null && !_initTask.IsCompleted;
                engineKind = string.IsNullOrEmpty(_currentEngineKind)
                    ? ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine)
                    : _currentEngineKind;
            }

            OcrEngineState engineState = ready
                ? OcrEngineState.Ready
                : initRunning
                    ? OcrEngineState.Initializing
                    : (initError.Length > 0 || initStatus == "Completed")
                        ? OcrEngineState.Failed
                        : OcrEngineState.NotInitialized;

            string modelsDir = "";
            var files = new List<string>();
            try
            {
                if (string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase))
                {
                    string? rapidDir = ResolveRapidModelsDir();
                    modelsDir = rapidDir ?? "";
                    if (rapidDir != null)
                    {
                        var modelFiles = RapidModelFiles(ConfigManager.Current.OcrModel);
                        string[] main = { modelFiles.Det, RapidClsModelFile, modelFiles.Rec, modelFiles.Dict };
                        foreach (string file in main) files.Add(FileStatus(Path.Combine(rapidDir, file)));
                        foreach (ScriptModelInfo script in ScriptModels)
                        {
                            files.Add(FileStatus(Path.Combine(rapidDir, script.RapidRecFile)));
                            files.Add(FileStatus(Path.Combine(rapidDir, script.RapidDictFile)));
                        }
                    }
                    else
                    {
                        files.Add("rapid_models dir: MISSING");
                    }
                }
                else if (engineKind.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase))
                {
                    modelsDir = "plugin engine";
                    files.Add("OCR engine: " + engineKind);
                }
                else
                {
                    string paddleDir = ResolvePaddleLibsDir();
                    modelsDir = Path.Combine(paddleDir, "inference");
                    files.Add(FileStatus(Path.Combine(paddleDir, "PaddleOCRSharp.dll")));
                    files.Add(FileStatus(Path.Combine(paddleDir, "PaddleOCR.dll")));
                    files.Add(FileStatus(Path.Combine(paddleDir, "paddle_inference.dll")));
                    files.Add(DirStatus(Path.Combine(modelsDir, "PP-OCRv5_mobile_cls_infer")));
                    foreach (ScriptModelInfo script in ScriptModels)
                    {
                        files.Add(DirStatus(Path.Combine(modelsDir, script.PaddleRecDir)));
                        files.Add(FileStatus(Path.Combine(modelsDir, script.PaddleDictFile)));
                    }
                }
            }
            catch { }

            List<string> scripts;
            bool busy;
            string winner;
            DateTime refineFail;
            lock (_fallbackLock)
            {
                scripts = new List<string>(_scriptEngines.Keys);
                busy = _fallbackBusy;
                winner = _lastWinningScript ?? "";
                refineFail = _lastRefineFailAt;
            }

            return new OcrDiagnosticSnapshot
            {
                State = engineState,
                ConfiguredModel = ConfigManager.Current.OcrModel ?? "",
                CurrentModel = current,
                InitializingModel = initializing,
                EngineReady = ready,
                InitError = initError,
                InitTaskStatus = initStatus,
                InFlightCount = System.Threading.Volatile.Read(ref _inFlightCount),
                InitTimeoutMs = InitTimeoutMs,
                ModelsDir = modelsDir,
                FallbackBusy = busy ? "true" : "false",
                LastWinningScript = winner,
                LastRefineFailAt = refineFail == DateTime.MinValue ? "" : refineFail.ToString("yyyy-MM-dd HH:mm:ss"),
                ScriptEngines = scripts,
                ModelFiles = files,
                RecognizeCount = Volatile.Read(ref _recognizeCount),
                LastRecognizeMs = Interlocked.Read(ref _lastRecognizeMs),
                LastRecognizeBlocks = _lastRecognizeBlocks,
                LastRecognizeError = _lastRecognizeError ?? ""
            };
        }


        /// <summary>模型包来源常量：设置页据此区分“随包内置 / 来自运行库 / 需下载运行库 / 不支持”。</summary>
        public static class ModelPackSource
        {
            /// <summary>随安装包内置，或当前安装目录中已存在（RapidOCR 语系包）。</summary>
            public const string Bundled = "bundled";

            /// <summary>由 PaddleOCR 运行库 / 按需下载提供（PaddleOCR 主模型与语系包）。</summary>
            public const string Runtime = "runtime";

            /// <summary>需要 PaddleOCR 运行库但当前缺失（尚未下载 / 安装不完整）。</summary>
            public const string RuntimeMissing = "runtime-missing";

            /// <summary>历史值：PaddleOCR 语系包现已支持按需下载，不再产生该值；保留常量以兼容旧调用方。</summary>
            public const string Unsupported = "unsupported";
        }

        public sealed class ScriptPackStatus
        {
            public string Id { get; init; } = "";
            public string RecFile { get; init; } = "";
            public string DictFile { get; init; } = "";
            public long Bytes { get; init; }
            public int DictEntries { get; init; }
            public bool Ready { get; init; }
            public string MissingFile { get; init; } = "";

            /// <summary>产生该状态的引擎：RapidOCR / PaddleOCR。</summary>
            public string Engine { get; init; } = "";

            /// <summary>语系包来源：bundled（RapidOCR）/ runtime（PaddleOCR 运行库已就绪）/ runtime-missing（PaddleOCR 运行库缺失）。</summary>
            public string Source { get; init; } = "";

            /// <summary>磁盘状态：Installed 已安装且大小与官方清单一致；Missing 未安装（可下载）；Corrupt 文件不完整或大小异常（需重新下载）。</summary>
            public ModelPackState State { get; init; }

            /// <summary>是否来自程序目录的内置/离线包（bundled 包不可在设置页删除）。</summary>
            public bool Bundled { get; init; }
        }

        public sealed class BaseModelStatus
        {
            public string Title { get; init; } = "";
            public int DictEntries { get; init; }
            public long Bytes { get; init; }
            public bool Ready { get; init; }
            public string Detail { get; init; } = "";

            /// <summary>检测时使用的引擎：RapidOCR / PaddleOCR。</summary>
            public string Engine { get; init; } = "";

            /// <summary>主模型来源：bundled（Rapid）/ runtime（Paddle 已下载）/ runtime-missing（Paddle 未下载或不完整）。</summary>
            public string Source { get; init; } = "";
        }

        /// <summary>
        /// 按当前 OCR 引擎返回 7 个语系包状态（只读探测，任何异常都降级为未安装）。
        /// 路径解析统一走 ModelPacks：用户存储根（自定义目录/LOCALAPPDATA）优先，其次程序目录内置包；
        /// RapidOCR 使用 onnx + 词典文件，PaddleOCR 使用 rec 目录 + 词典文件。
        /// </summary>
        public static IReadOnlyList<ScriptPackStatus> GetScriptPacks()
        {
            string engineKind = "RapidOCR";
            try { engineKind = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine); } catch { }
            bool rapid = string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase);
            ModelPackEngine packEngine = rapid ? ModelPackEngine.Rapid : ModelPackEngine.Paddle;
            string engineLabel = rapid ? "RapidOCR" : "PaddleOCR";
            bool paddleRuntimeReady = !rapid && IsPaddleRuntimeAvailable();

            var list = new List<ScriptPackStatus>(ScriptModels.Length);
            foreach (ScriptModelInfo script in ScriptModels)
            {
                string rec = rapid ? script.RapidRecFile : script.PaddleRecDir;
                string dict = rapid ? script.RapidDictFile : script.PaddleDictFile;

                ModelPackState state = ModelPackState.Missing;
                try { state = ModelPacks.GetState(packEngine, script.Id); } catch { }
                bool ready = state == ModelPackState.Installed;

                bool bundled = false;
                long bytes = 0;
                int dictEntries = 0;
                if (ready)
                {
                    try
                    {
                        if (ModelPacks.TryResolvePackFiles(packEngine, script.Id, out string recPath, out string dictPath, out bundled))
                        {
                            dictEntries = CountDictEntries(dictPath);
                            bytes = rapid
                                ? (File.Exists(recPath) ? new FileInfo(recPath).Length : 0)
                                    + (File.Exists(dictPath) ? new FileInfo(dictPath).Length : 0)
                                : GetDirectoryBytes(recPath); // 保持旧语义：Paddle 只统计 rec 目录
                        }
                    }
                    catch { }
                }

                // Rapid 的包属于 RapidOCR 自带能力；Paddle 的包由运行库/按需下载提供，运行库缺失时优先提示下载。
                string source = rapid
                    ? ModelPackSource.Bundled
                    : (ready || paddleRuntimeReady ? ModelPackSource.Runtime : ModelPackSource.RuntimeMissing);

                list.Add(new ScriptPackStatus
                {
                    Id = script.Id,
                    RecFile = rec,
                    DictFile = dict,
                    Bytes = ready ? bytes : 0,
                    DictEntries = ready ? dictEntries : 0,
                    Ready = ready,
                    MissingFile = ready ? "" : FindMissingPackFile(packEngine, script),
                    Engine = engineLabel,
                    Source = source,
                    State = state,
                    Bundled = bundled
                });
            }
            return list;
        }

        /// <summary>按状态生成“OCR 与语言”页可用的状态文案（中英文随界面语言）；UI 也可自行映射 ModelPackState。</summary>
        public static string ResolvePackStatusText(ScriptPackStatus pack)
        {
            bool en = Localization.IsEnglish;
            if (pack.State == ModelPackState.Installed)
            {
                return pack.Bundled ? (en ? "Bundled" : "随包内置") : (en ? "Installed" : "已安装");
            }
            if (pack.Source == ModelPackSource.Unsupported) return en ? "Not supported" : "当前引擎不支持";
            if (pack.State == ModelPackState.Corrupt) return en ? "Corrupt · download again" : "文件损坏 · 需重新下载";
            if (pack.Source == ModelPackSource.RuntimeMissing) return en ? "Download runtime first" : "需先下载运行库";
            return en ? "Not installed · download" : "未安装 · 可下载";
        }

        /// <summary>报告缺失文件名：先看用户存储根，再看程序目录（两处结构一致：语言文件/rec 目录与词典都在根下）。</summary>
        private static string FindMissingPackFile(ModelPackEngine engine, ScriptModelInfo script)
        {
            try
            {
                bool rapid = engine == ModelPackEngine.Rapid;
                string userRoot = ModelPacks.GetStorageRoot(engine);
                string programRoot = rapid ? GetRapidModelsDirectory() : GetPaddleInferenceDirectory();
                var roots = new List<string> { userRoot };
                if (!string.Equals(
                        Path.GetFullPath(userRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        Path.GetFullPath(programRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
                {
                    roots.Add(programRoot);
                }

                foreach (string root in roots)
                {
                    if (rapid)
                    {
                        if (!File.Exists(Path.Combine(root, script.RapidRecFile))) return script.RapidRecFile;
                        if (!File.Exists(Path.Combine(root, script.RapidDictFile))) return script.RapidDictFile;
                    }
                    else
                    {
                        if (!Directory.Exists(Path.Combine(root, script.PaddleRecDir))) return script.PaddleRecDir;
                        if (!File.Exists(Path.Combine(root, script.PaddleDictFile))) return script.PaddleDictFile;
                    }
                }
            }
            catch { }
            return engine == ModelPackEngine.Rapid ? script.RapidRecFile : script.PaddleRecDir;
        }

        /// <summary>主模型的磁盘状态（Rapid 四文件 / Paddle det+rec 目录）。
        /// <paramref name="engineOverride"/> 可用于“设置页刚切了引擎但还没保存”的场景：
        /// 不传就读当前配置，传了就以它为准（否则卡片会继续说旧引擎的话）。</summary>
        public static BaseModelStatus GetBaseModelStatus(string? engineOverride = null)
        {
            string engineKind = "RapidOCR";
            try { engineKind = ConfigManager.NormalizeOcrEngine(engineOverride ?? ConfigManager.Current.OcrEngine); } catch { }
            bool rapid = string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase);
            string engineLabel = rapid ? "RapidOCR" : "PaddleOCR";

            try
            {
                if (rapid)
                {
                    string tier = IsTinyModel(ConfigManager.Current.OcrModel) ? "tiny" : "small";
                    string title = $"PP-OCRv6 {tier} · det+rec {tier}";
                    string? modelsDir = ResolveRapidModelsDir();
                    if (modelsDir == null)
                    {
                        return new BaseModelStatus
                        {
                            Title = title,
                            Engine = engineLabel,
                            Source = ModelPackSource.Bundled,
                            Detail = "找不到 rapid_models 目录"
                        };
                    }

                    var modelFiles = RapidModelFiles(ConfigManager.Current.OcrModel);
                    string[] files = { modelFiles.Det, RapidClsModelFile, modelFiles.Rec, modelFiles.Dict };
                    long bytes = 0;
                    foreach (string file in files)
                    {
                        string path = Path.Combine(modelsDir, file);
                        if (!File.Exists(path))
                        {
                            return new BaseModelStatus
                            {
                                Title = title,
                                Engine = engineLabel,
                                Source = ModelPackSource.Bundled,
                                Detail = "缺少 " + file
                            };
                        }
                        bytes += new FileInfo(path).Length;
                    }
                    return new BaseModelStatus
                    {
                        Title = title,
                        Bytes = bytes,
                        DictEntries = CountDictEntries(Path.Combine(modelsDir, "ppocrv6_dict.txt")),
                        Ready = true,
                        Engine = engineLabel,
                        Source = ModelPackSource.Bundled
                    };
                }

                // Paddle：主模型由下载的运行库提供，缺失属于“需下载/需修复”，与语系包的“不支持”不同。
                // 模型目录按 PaddleOcrBridge 的命名规则（tiny/small）推导，与运行时保持一致。
                string model = ConfigManager.Current.OcrModel ?? "";
                if (string.IsNullOrWhiteSpace(model)) return new BaseModelStatus { Engine = engineLabel, Detail = "未配置 OCR 模型" };
                string size = string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase) ? "tiny" : "small";
                string inferenceDir = Path.Combine(ResolvePaddleLibsDir(), "inference");
                string detDir = Path.Combine(inferenceDir, $"PP-OCRv6_{size}_det_infer");
                string recDir = Path.Combine(inferenceDir, $"PP-OCRv6_{size}_rec_infer");
                string dictPath = Path.Combine(inferenceDir, size == "tiny" ? "ppocrv6_tiny_dict.txt" : "ppocrv6_dict.txt");

                if (!Directory.Exists(detDir)) return new BaseModelStatus { Title = model, Engine = engineLabel, Source = ModelPackSource.RuntimeMissing, Detail = "缺少 " + Path.GetFileName(detDir) };
                if (!Directory.Exists(recDir)) return new BaseModelStatus { Title = model, Engine = engineLabel, Source = ModelPackSource.RuntimeMissing, Detail = "缺少 " + Path.GetFileName(recDir) };
                if (!File.Exists(dictPath)) return new BaseModelStatus { Title = model, Engine = engineLabel, Source = ModelPackSource.RuntimeMissing, Detail = "缺少 " + Path.GetFileName(dictPath) };

                return new BaseModelStatus
                {
                    Title = model,
                    Bytes = GetDirectoryBytes(detDir) + GetDirectoryBytes(recDir),
                    DictEntries = CountDictEntries(dictPath),
                    Ready = true,
                    Engine = engineLabel,
                    Source = ModelPackSource.Runtime
                };
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "GetBaseModelStatus failed", ex); } catch { }
                return new BaseModelStatus
                {
                    Ready = false,
                    Engine = engineLabel,
                    Source = rapid ? ModelPackSource.Bundled : ModelPackSource.RuntimeMissing,
                    Detail = ex.Message
                };
            }
        }

        // 字典行数：读取失败按 0 处理，设置页只展示不校验。
        private static int CountDictEntries(string path)
        {
            try
            {
                if (!File.Exists(path)) return 0;
                int count = 0;
                foreach (string _ in File.ReadLines(path)) count++;
                return count;
            }
            catch { return 0; }
        }

        // 目录递归字节数（目录不存在记 0）。
        private static long GetDirectoryBytes(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return 0;
                long total = 0;
                foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(file).Length; } catch { }
                }
                return total;
            }
            catch { return 0; }
        }

    }
}
