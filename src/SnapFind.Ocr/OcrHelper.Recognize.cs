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
        private static List<int> FindSuspiciousBlocks(List<(OcrBlockInfo Block, float Score)>? blocks)

        {

            var result = new List<int>();

            if (blocks == null) return result;

            for (int i = 0; i < blocks.Count; i++)

            {

                string trimmed = (blocks[i].Block.Text ?? string.Empty).Trim();

                bool empty = trimmed.Length == 0;

                bool punctOnly = trimmed.Length > 0 && trimmed.All(c => char.IsPunctuation(c) || char.IsSymbol(c));

                if (empty || punctOnly || blocks[i].Score < 0.6f)

                {

                    result.Add(i);

                }

            }

            return result;

        }



        /// <summary>检测文本中是否包含西里尔字母（用于多语言模型选择与回退验证）。</summary>

        private static bool ContainsCyrillic(string? text)

        {

            if (string.IsNullOrEmpty(text)) return false;

            foreach (char c in text)

            {

                if ((c >= 0x0400 && c <= 0x04FF) || (c >= 0x0500 && c <= 0x052F))

                    return true;

            }

            return false;

        }



        /// <summary>检查某语系的模型文件是否齐备（仅使用按官方清单安装的包；缺文件时该语系直接跳过，不影响主流程）。</summary>

        private static bool IsScriptAvailable(ScriptModelInfo s, string engineKind)
        {
            try
            {
                if (IsScriptPackUpdating(engineKind, s.Id)) return false;

                if (string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase))
                {
                    return ModelPacks.IsInstalled(ModelPackEngine.Rapid, s.Id);
                }

                return IsPaddleRuntimeAvailable() && ModelPacks.IsInstalled(ModelPackEngine.Paddle, s.Id);
            }
            catch
            {
                return false;
            }
        }



        /// <summary>可用语系按优先级排序：上次重赛胜者排最前（连续截同一语言时几乎一次命中）。</summary>

        private static List<ScriptModelInfo> GetOrderedScripts(string engineKind)
        {
            var list = ScriptModels.Where(script => IsScriptAvailable(script, engineKind)).ToList();
            string? winner = _lastWinningScript;
            if (winner != null)
            {
                list.Sort((a, b) => (a.Id == winner ? 0 : 1).CompareTo(b.Id == winner ? 0 : 1));
            }
            return list;
        }



        /// <summary>惰性获取某语系的识别引擎（同步入口，线程安全）。</summary>

        private static object? GetScriptEngine(ScriptModelInfo script, string engineKind)
        {
            string cacheKey = GetScriptCacheKey(engineKind, script);
            lock (_fallbackLock)
            {
                if (_scriptEngines.TryGetValue(cacheKey, out object? cached))
                {
                    return cached;
                }

                // 语系包正在下载/删除（文件即将被替换）：此期间不允许重新加载该语系，避免文件占用。
                if (_scriptPackUpdating.Contains(engineKind + "|" + script.Id))
                {
                    return null;
                }

                try
                {
                    object engine;
                    if (string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase))
                    {
                        // det/cls 与主模型固定在程序目录；语系 rec/词典可由用户存储根提供（overlay）。
                        string? modelsDir = ResolveRapidModelsDir();
                        if (modelsDir == null) return null;
                        if (!ModelPacks.TryResolvePackFiles(
                                ModelPackEngine.Rapid, script.Id, out string rapidRecPath, out string rapidDictPath, out _))
                        {
                            return null;
                        }

                        string? rapidModel = RapidModelSetAvailable(ConfigManager.Current.OcrModel, modelsDir) ? ConfigManager.Current.OcrModel : "PP-OCRv6_tiny";
                        var modelFiles = RapidModelFiles(rapidModel);
                        var rapid = new RapidOcr();
                        using var sessionOptions = RapidOcr.GetDefaultSessionOptions(Math.Min(4, Environment.ProcessorCount));
                        sessionOptions.EnableCpuMemArena = false;
                        sessionOptions.EnableMemoryPattern = false;
                        rapid.InitModels(
                            CreateRapidModelSet(
                                rapidModel,
                                Path.Combine(modelsDir, modelFiles.Det),
                                Path.Combine(modelsDir, RapidClsModelFile),
                                rapidRecPath,
                                rapidDictPath),
                            sessionOptions);
                        engine = rapid;
                    }
                    else
                    {
                        string currentModel = ConfigManager.Current.OcrModel;
                        string runtimeDirectory = ResolvePaddleLibsDir();
                        if (!PaddleRuntimeManager.IsInstalledFor(currentModel)) return null;
                        if (!ModelPacks.TryResolvePackFiles(
                                ModelPackEngine.Paddle, script.Id, out string paddleRecPath, out string paddleDictPath, out _))
                        {
                            return null;
                        }

                        SetDllDirectory(runtimeDirectory);
                        // PaddleOcrBridge 内部是 Path.Combine(inferenceDir, 传入值)：传绝对路径时 Path.Combine 直接返回该绝对路径，
                        // 因此运行库/main 模型在程序目录时，语系包仍可从用户存储根 overlay。
                        engine = PaddleOcrBridge.CreateEngine(runtimeDirectory, currentModel, paddleRecPath, paddleDictPath);
                    }

                    _scriptEngines[cacheKey] = engine;
                    return engine;
                }
                catch
                {
                    return null;
                }
            }
        }

        private static string GetScriptCacheKey(string engineKind, ScriptModelInfo script)
        {
            string model = string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase)
                ? (IsTinyModel(ConfigManager.Current.OcrModel) ? "PP-OCRv6_tiny" : "PP-OCRv6_small")
                : ConfigManager.Current.OcrModel;
            return $"{engineKind}|{model}|{script.Id}";
        }



        private static Task<object?> GetScriptEngineAsync(ScriptModelInfo script, string engineKind)
        {
            return Task.FromResult(GetScriptEngine(script, engineKind));
        }



        /// <summary>

        /// 后台多语言重赛：按优先级逐个语系尝试，第一个"明显更好"的引擎胜出并回填结果。

        /// 全程不阻塞主链路；同一时刻只允许一个重赛任务；失败冷却 60 秒避免空白图白跑。

        /// </summary>

        private static void StartMultiscriptRefine(Bitmap bitmapCopy,
            List<(OcrBlockInfo Block, float Score)>? blocks, List<int> suspicious, bool wholeImage, string engineKind)
        {
            lock (_fallbackLock)
            {
                if (_fallbackBusy || (DateTime.UtcNow - _lastRefineFailAt).TotalSeconds < 60)
                {
                    try { bitmapCopy.Dispose(); } catch { }
                    return;
                }
                _fallbackBusy = true;
            }

            Task.Run(async () =>
            {
                bool won = false;
                try
                {
                    foreach (var script in GetOrderedScripts(engineKind))
                    {
                        object? engine = await GetScriptEngineAsync(script, engineKind).ConfigureAwait(false);
                        if (engine == null) continue;

                        string? refined = wholeImage
                            ? TryRefineWholeImage(engine, bitmapCopy)
                            : TryRefineBlocks(engine, bitmapCopy, blocks!, suspicious);

                        if (string.IsNullOrWhiteSpace(refined)) continue;

                        _lastWinningScript = script.Id;
                        won = true;
                        DispatchRefinedText(refined);
                        break;
                    }
                }
                catch { }
                finally
                {
                    if (!won) _lastRefineFailAt = DateTime.UtcNow;
                    try { bitmapCopy.Dispose(); } catch { }
                    lock (_fallbackLock) { _fallbackBusy = false; }

                    // 重赛结束后只留胜者语系：多语系 rec 模型同时常驻是单次识别内存飙升的主因。
                    TrimScriptEngines(engineKind, won ? _lastWinningScript : null);
                }
            });
        }



        /// <summary>整图重赛：用于主模型"零文本块"的情况（韩语/阿拉伯语等被整段丢弃时）。</summary>

        private static string? TryRefineWholeImage(object engine, Bitmap bitmap)

        {

            var (text, blocks) = RunEngineOnBitmap(engine, bitmap);

            if (blocks.Count == 0) return null;

            return blocks.Average(b => b.Score) >= 0.7 ? text : null;

        }



        /// <summary>逐块重赛：只裁剪可疑块小图重识别，健康块原样保留，混排截图各行其是。</summary>

        private static string? TryRefineBlocks(object engine, Bitmap bitmap,

            List<(OcrBlockInfo Block, float Score)> blocks, List<int> suspicious)

        {

            var merged = blocks.Select(b => b.Block).ToList();

            int replaced = 0;

            foreach (int idx in suspicious)

            {

                var original = blocks[idx].Block;

                using Bitmap? crop = CropBlock(bitmap, original, 4);

                if (crop == null) continue;



                var (text, cropBlocks) = RunEngineOnBitmap(engine, crop);

                if (cropBlocks.Count == 0 || string.IsNullOrWhiteSpace(text)) continue;

                if (cropBlocks.Average(b => b.Score) < 0.65) continue;



                merged[idx] = new OcrBlockInfo

                {

                    Text = text.Trim(),

                    X = original.X,

                    Y = original.Y,

                    Width = original.Width,

                    Height = original.Height

                };

                replaced++;

            }

            if (replaced == 0) return null;

            return OcrLayoutEngine.FormatBlocks(merged);

        }



        private static Bitmap? CropBlock(Bitmap src, OcrBlockInfo b, int pad)

        {

            try

            {

                int x = Math.Max(0, (int)Math.Floor(b.X) - pad);

                int y = Math.Max(0, (int)Math.Floor(b.Y) - pad);

                int right = Math.Min(src.Width, (int)Math.Ceiling(b.Right) + pad);

                int bottom = Math.Min(src.Height, (int)Math.Ceiling(b.Bottom) + pad);

                int w = right - x, h = bottom - y;

                if (w < 6 || h < 6) return null;

                return src.Clone(new Rectangle(x, y, w, h), PixelFormat.Format32bppArgb);

            }

            catch { return null; }

        }



        /// <summary>用指定引擎识别一张图，返回排版后文本与带识别置信度的块列表（两版共用）。</summary>
        private static (string Text, List<(OcrBlockInfo Block, float Score)> Blocks) RunEngineOnBitmap(
            object engine, Bitmap bitmap, RapidOcrOptions? rapidOptions = null)
        {
            // 两个引擎都先缩到 MaxInferenceSide：
            // 引擎内部本来就会缩到 1600/1280，提前缩不改变最终喂给模型的像素尺寸（坐标按比例映射回原图），
            // 但能省掉一份 4K 的 SKBitmap（约 33 MB）与相应处理时间。
            Bitmap? scaled = null;
            double invScale = 1.0;
            try
            {
                int maxSide = Math.Max(bitmap.Width, bitmap.Height);
                if (maxSide > MaxInferenceSide)
                {
                    double scale = MaxInferenceSide / (double)maxSide;
                    int w = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
                    int h = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
                    scaled = BitmapPool.Rent(w, h);
                    using (var g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.DrawImage(bitmap, new Rectangle(0, 0, w, h));
                    }
                    invScale = 1.0 / scale;
                }

                var (text, blocks) = RunEngineCore(engine, scaled ?? bitmap, rapidOptions);
                if (invScale == 1.0) return (text, blocks);

                var mapped = new List<(OcrBlockInfo Block, float Score)>(blocks.Count);
                foreach (var (block, score) in blocks)
                {
                    mapped.Add((new OcrBlockInfo
                    {
                        Text = block.Text,
                        X = block.X * invScale,
                        Y = block.Y * invScale,
                        Width = block.Width * invScale,
                        Height = block.Height * invScale
                    }, score));
                }
                return (text, mapped);
            }
            finally
            {
                BitmapPool.Return(scaled);
            }
        }

        /// <summary>真正送进引擎的那一步（已缩放到推理边长）。</summary>
        private static (string Text, List<(OcrBlockInfo Block, float Score)> Blocks) RunEngineCore(
            object engine, Bitmap bitmap, RapidOcrOptions? rapidOptions)
        {
            if (engine is RapidOcr rapid)
            {
                var blocks = new List<(OcrBlockInfo Block, float Score)>();
                using var sk = ToSkBitmap(bitmap);
                var result = rapid.Detect(sk, rapidOptions ?? RefineOptions, CancellationToken.None);
                if (result?.TextBlocks != null)
                {
                    foreach (var block in result.TextBlocks)
                    {
                        double minX = 0, maxX = 0, minY = 0, maxY = 0;
                        if (block.BoxPoints != null && block.BoxPoints.Length > 0)
                        {
                            minX = block.BoxPoints.Min(point => point.X);
                            maxX = block.BoxPoints.Max(point => point.X);
                            minY = block.BoxPoints.Min(point => point.Y);
                            maxY = block.BoxPoints.Max(point => point.Y);
                        }
                        float score = block.CharScores != null && block.CharScores.Length > 0
                            ? block.CharScores.Average()
                            : block.BoxScore;
                        blocks.Add((new OcrBlockInfo
                        {
                            Text = block.Text ?? string.Empty,
                            X = minX,
                            Y = minY,
                            Width = Math.Max(0, maxX - minX),
                            Height = Math.Max(0, maxY - minY)
                        }, score));
                    }
                }

                RemoveIsolatedIconNoise(blocks);

                string rapidText = blocks.Count > 0
                    ? OcrLayoutEngine.FormatBlocks(blocks.Select(item => item.Block).ToList())
                    : result?.StrRes?.Trim() ?? string.Empty;
                return (rapidText, blocks);
            }

            PaddleRecognitionResult paddleResult = PaddleOcrBridge.Recognize(engine, bitmap);
            return (paddleResult.Text, paddleResult.Blocks);
        }

        /// <summary>过滤孤立的单字符低置信度图标误检（如 SVG 书本图标被识别为单个字母 B）。</summary>
        private static void RemoveIsolatedIconNoise(List<(OcrBlockInfo Block, float Score)> blocks)
        {
            if (blocks.Count <= 1) return;

            blocks.RemoveAll(item =>
            {
                string trimmed = item.Block.Text.Trim();
                if (trimmed.Length != 1) return false;

                char ch = trimmed[0];
                if (!char.IsAsciiLetter(ch) && !char.IsPunctuation(ch)) return false;
                if (item.Score >= 0.88f) return false;

                bool hasSameLineNeighbor = blocks.Any(other =>
                    !ReferenceEquals(other.Block, item.Block)
                    && Math.Abs(other.Block.CenterY - item.Block.CenterY) < Math.Min(other.Block.Height, item.Block.Height) * 0.6);
                return !hasSameLineNeighbor;
            });
        }

        /// <summary>送进 OCR 引擎前的最大边长；超过就等比缩小（坐标会按比例映射回原图）。</summary>
        private const int MaxInferenceSide = 1600;



        /// <summary>把精修结果回传给结果窗口（就地更新）。</summary>

        private static void DispatchRefinedText(string refined)

        {

            try

            {

                var handler = RefinedTextReady;

                if (handler == null) return;



                var app = System.Windows.Application.Current;

                if (app != null)

                {

                    _ = app.Dispatcher.BeginInvoke(new Action(() =>

                    {

                        try { handler(refined); } catch { }

                    }));

                }

                else

                {

                    handler(refined);

                }

            }

            catch { }

        }



        private static readonly RapidOcrOptions RefineOptions =
            RapidOcrOptions.Default with { DoAngle = false, MaxSideLen = 1600, ImgResize = 1200, RecMaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) };

        private static string? ResolveRapidModelsDir()
        {
            string modelsDir = Path.Combine(ResolveRapidLibsDir(), "rapid_models");
            return Directory.Exists(modelsDir) ? modelsDir : null;
        }



        private static async Task<string> RecognizeWithPluginEngineAsync(System.Drawing.Bitmap bitmap, string engineTag)
        {
            try
            {
                IPluginOcrDispatcher? dispatcher = PluginOcrRouting.Current;
                if (dispatcher == null || !dispatcher.CanHandle(engineTag))
                {
                    return string.Empty;
                }

                byte[] png;
                using (var stream = new System.IO.MemoryStream())
                {
                    bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                    png = stream.ToArray();
                }

                (string text, string error) = await dispatcher
                    .RecognizeAsync(engineTag, png, System.Threading.CancellationToken.None)
                    .ConfigureAwait(false);

                if (!string.IsNullOrEmpty(error))
                {
                    try { DiagLog.Error("OCR", "plugin engine failed: " + error); } catch { }
                    return string.Empty;
                }

                return text ?? string.Empty;
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "plugin engine threw", ex); } catch { }
                return string.Empty;
            }
        }

        /// <summary>
        /// 识别一张图，返回文本（兼容旧调用方）。内部与 <see cref="RecognizeWithBlocksAsync"/> 共用同一次推理，
        /// 不会为了拿块坐标多跑一遍。
        /// </summary>
        public static async Task<string> RecognizeTextAsync(System.Drawing.Bitmap bitmap)

        {

            OcrRecognition recognition = await RecognizeWithBlocksAsync(bitmap).ConfigureAwait(false);

            return recognition.Text;

        }

        /// <summary>表格/结构化路径：配置的是插件引擎时回退到内置 RapidOCR，保证能拿到坐标。</summary>
        internal static string ResolveBlocksEngine(string configuredEngine, bool forceBuiltIn)
        {
            return forceBuiltIn && IsPluginEngine(configuredEngine) ? "RapidOCR" : configuredEngine;
        }

        /// <summary>
        /// 识别一张图，同时返回带置信度的文本块（坐标已映射回原图像素）。
        /// 表格/结构化能力走这里；插件 OCR 引擎或初始化失败时 BlocksAvailable=false。
        /// </summary>
        public static Task<OcrRecognition> RecognizeWithBlocksAsync(System.Drawing.Bitmap bitmap)
        {
            return RecognizeWithBlocksAsync(bitmap, forceBuiltIn: false);
        }

        /// <summary>
        /// forceBuiltIn=true 时忽略已配置的插件 OCR 引擎，强制用内置引擎（RapidOCR / PaddleOCR）。
        /// 表格插件需要块坐标，走这条；普通截图保持原行为。
        /// </summary>
        public static async Task<OcrRecognition> RecognizeWithBlocksAsync(System.Drawing.Bitmap bitmap, bool forceBuiltIn)

        {

            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)

            {

                return new OcrRecognition();

            }

            string configuredEngine = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);
            string engineKind = ResolveBlocksEngine(configuredEngine, forceBuiltIn);

            string? preProcessPrefix = null;
            if (!forceBuiltIn && PluginOcrRouting.Current != null && PluginOcrRouting.Current.HasPreProcessors())
            {
                try
                {
                    byte[] prePng;
                    using (var ms = new System.IO.MemoryStream())
                    {
                        bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        prePng = ms.ToArray();
                    }

                    var (handled, preText, prefixText) = await PluginOcrRouting.Current
                        .TryPreProcessAsync(prePng, System.Threading.CancellationToken.None)
                        .ConfigureAwait(false);

                    if (handled)
                    {
                        return new OcrRecognition { Text = preText ?? string.Empty, BlocksAvailable = false };
                    }
                    if (!string.IsNullOrWhiteSpace(prefixText))
                    {
                        preProcessPrefix = prefixText;
                    }
                }
                catch (Exception ex)
                {
                    try { DiagLog.Error("OCR", "pre-processor threw", ex); } catch { }
                }
            }

            // 未强制内置时，插件 OCR 引擎不加载本地模型，直接把 PNG 交给插件路由。
            if (IsPluginEngine(engineKind))
            {
                string pluginText = await RecognizeWithPluginEngineAsync(bitmap, engineKind).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(preProcessPrefix))
                {
                    pluginText = string.IsNullOrWhiteSpace(pluginText)
                        ? preProcessPrefix
                        : preProcessPrefix + Environment.NewLine + Environment.NewLine + pluginText;
                }
                return new OcrRecognition { Text = pluginText, BlocksAvailable = false };
            }

            var recognizeTimer = System.Diagnostics.Stopwatch.StartNew();

            Interlocked.Increment(ref _recognizeCount);



            // Reset the inactivity timer when a screenshot is captured

            ResetDisposeTimer();



            // Ensure the selected model engine has loaded in the background

            try

            {

                await EnsureInitializedForAsync(engineKind, ConfigManager.Current.OcrModel);

            }

            catch (Exception ex)

            {

                // 初始化失败或超时：给出明确提示并返回空结果。

                // 这里必须吞掉异常——调用方（App.xaml.cs 的 async void 回调）一旦收到异常会直接导致进程崩溃。

                _lastRecognizeError = "init: " + ex.Message;

                try { DiagLog.Error("OCR", "Recognize init failed", ex); } catch { }

                ShowErrorOnUiThread(Localization.MsgOcrInitFailed(ex.Message), Localization.TitleOcrError);

                recognizeTimer.Stop();

                return new OcrRecognition();

            }



            List<(OcrBlockInfo Block, float Score)>? scoredBlocks = null;
            bool blocksAvailable = false;

            string result = await Task.Run(() =>

            {

                try

                {

                    lock (_syncLock)

                    {

                        Interlocked.Increment(ref _inFlightCount);

                        try

                        {

                            string text = RunOcrInference(bitmap, out var sb, out bool engineRan);

                            scoredBlocks = sb;

                            blocksAvailable = engineRan;

                            return text;

                        }

                        finally

                        {

                            Interlocked.Decrement(ref _inFlightCount);

                        }

                    }

                }

                catch (Exception ex)

                {

                    _lastRecognizeError = $"{ex.GetType().Name}: {ex.Message}";

                    scoredBlocks = null;

                    blocksAvailable = false;

                    try { DiagLog.Error("OCR", "Recognize inference failed", ex); } catch { }

                    ShowErrorOnUiThread(Localization.MsgOcrRecognitionFailed(ex.Message), Localization.TitleOcrError);

                }

                finally

                {

                    ResetDisposeTimer();

                }

                return string.Empty;

            });



            // Immediately drop the working set so Task Manager does not keep showing the

            // inference peak. This is cheap and does not touch committed memory.

            TrimWorkingSet();



            // Then schedule the heavier, debounced cleanup (GC + MKL free) for after the

            // caller has disposed the source bitmap and the result window has been created.

            RequestMemoryTrim(1000);




            // v6 字典覆盖中/英/日+拉丁系；遇到字典外文字（俄/韩/阿拉伯/天城/泰…）时，

            // 输出会只剩标点、空块、低置信度乱码，甚至整图零文本块。

            // 命中任一信号就在后台用语系模型重赛，胜者经 RefinedTextReady 就地回填，

            // 全程不阻塞"截图 → 弹出结果窗口"这条主链路。

            var suspiciousBlocks = FindSuspiciousBlocks(scoredBlocks);

            bool wholeImageSuspicious = scoredBlocks == null || scoredBlocks.Count == 0;

            // 主结果整体平均置信度：空列表不参与均值（避免除零），整图无块时记 0。

            double averageScore = wholeImageSuspicious ? 0.0 : scoredBlocks!.Average(block => block.Score);

            // 回退前置守卫（0.2），三条触发路径：

            // 1) 整图零文本块：主模型把文字整段丢弃（字典外文字的典型表现），无条件重赛；

            // 2) 可疑块数达到 RefineSuspiciousBlockThresholdCount：多个分散坏块更像语系不匹配；

            // 3) 块数未达阈值但整体平均分低于 RefineLowAverageScoreThreshold：坏块虽少、其余块也普遍低置信，仍兜底重赛。

            bool shouldRefine = wholeImageSuspicious
                || suspiciousBlocks.Count >= RefineSuspiciousBlockThresholdCount
                || averageScore < RefineLowAverageScoreThreshold;

            try { DiagLog.Info("OCR", $"refine guard: suspicious={suspiciousBlocks.Count}, avgScore={averageScore:0.000}, refine={shouldRefine}"); } catch { }

            if (shouldRefine)

            {

                Bitmap? copy = null;

                try

                {

                    // 这份副本是后台异步重赛专用：RecognizeTextAsync 返回后调用方会立刻 Dispose 原图，

                    // 而 StartMultiscriptRefine 在后台 Task 里继续读像素；原图不能复用，这份副本也不能删除。

                    copy = new Bitmap(bitmap);

                }

                catch { }


                if (copy != null)

                {

                    StartMultiscriptRefine(copy, scoredBlocks, suspiciousBlocks, wholeImageSuspicious, engineKind);

                }

            }



            recognizeTimer.Stop();

            _lastRecognizeMs = recognizeTimer.ElapsedMilliseconds;

            _lastRecognizeBlocks = scoredBlocks?.Count ?? 0;

            try { DiagLog.Info("OCR", $"Recognized in {recognizeTimer.ElapsedMilliseconds} ms, blocks={_lastRecognizeBlocks}, suspicious={suspiciousBlocks.Count}"); } catch { }
            // 识别结束后主动回收：峰值不变，但任务管理器里的数字能在几秒内回落到基线，
            // 而不是等到 30 秒空闲卸载才降。内部有 5 秒节流 + 延后补一次，不会拖慢连续截图。
            RequestMemoryTrim(400);

            IReadOnlyList<OcrRecognizedBlock> recognizedBlocks = Array.Empty<OcrRecognizedBlock>();
            if (blocksAvailable && scoredBlocks != null && scoredBlocks.Count > 0)
            {
                recognizedBlocks = scoredBlocks
                    .Select(item => new OcrRecognizedBlock { Block = item.Block, Score = item.Score })
                    .ToList();
            }

            string mergedPreText = result;
            if (!string.IsNullOrWhiteSpace(preProcessPrefix))
            {
                mergedPreText = string.IsNullOrWhiteSpace(result)
                    ? preProcessPrefix
                    : preProcessPrefix + Environment.NewLine + Environment.NewLine + result;
            }

            return new OcrRecognition
            {
                Text = mergedPreText,
                Blocks = recognizedBlocks,
                BlocksAvailable = blocksAvailable
            };

        }



        private static string BlockKey(OcrBlockInfo block) =>
            $"{(int)Math.Round(block.X)},{(int)Math.Round(block.Y)},{block.Text}";

        /// <summary>代码截图的补充扫描用 2x 位图：小字号先放大再送模型，识别质量明显更好。</summary>
        private static Bitmap? UpscaleForCode(Bitmap source, int factor)
        {
            try
            {
                int width = source.Width * factor;
                int height = source.Height * factor;
                // 放大后的位图是 4 字节/像素：上限 800 万像素 ≈ 32 MB，
                // 再大就只徒增内存和耗时（4K 全屏选区放大后能到 130 MB+）。
                if ((long)width * height > 8_000_000) return null;

                var scaled = BitmapPool.Rent(width, height);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, width, height));
                }
                return scaled;
            }
            catch
            {
                return null;
            }
        }

        private static OcrBlockInfo ScaleBlock(OcrBlockInfo block, double factor) => new()
        {
            Text = block.Text,
            X = block.X * factor,
            Y = block.Y * factor,
            Width = block.Width * factor,
            Height = block.Height * factor
        };

        // Runs the actual OCR inference against the engine currently held by _engine.

        // MUST be called from inside a lock (_syncLock) block so that the engine is not

        // disposed or replaced mid-call.

        private static string RunOcrInference(System.Drawing.Bitmap bitmap, out List<(OcrBlockInfo Block, float Score)> scoredBlocks, out bool blocksAvailable)
        {
            scoredBlocks = new List<(OcrBlockInfo Block, float Score)>();
            blocksAvailable = false;
            object? engine;
            string engineKind;
            lock (_lock)
            {
                engine = _engine;
                engineKind = string.IsNullOrEmpty(_currentEngineKind)
                    ? ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine)
                    : _currentEngineKind;
            }

            if (engine == null)
            {
                return string.Empty;
            }

            blocksAvailable = true;

            // 子进程分流：RapidOCR 主链路的推理峰值放到独立进程里，主进程维持 WPF 基线。
            // 任何失败（拉起失败/超时/模型缺失）都静默回落进程内，不影响截图。
            if (!IsWorkerProcess
                && string.Equals(engineKind, "RapidOCR", StringComparison.OrdinalIgnoreCase)
                && ConfigManager.Current.OcrWorkerEnabled
                && OcrWorker.OcrWorkerClient.Available
                && OcrWorker.OcrWorkerClient.TryRecognize(bitmap, out string workerText, out var workerBlocks))
            {
                scoredBlocks = workerBlocks;
                return workerText;
            }

            (string text, scoredBlocks) = RunEngineOnBitmap(engine, bitmap);

            // 代码/符号补充扫描：默认阈值会丢掉独占一行的 { } ;，这里只在结果像代码时补一轮，
            // 且只并入第一轮完全没覆盖到的块，不动已有文本。
            if (engine is RapidOcr)
            {
                var primaryBlocks = scoredBlocks.Select(item => item.Block).ToList();
                if (LooksLikeCode(primaryBlocks))
                {
                    // 小字号代码直接识别会丢空格/大小写，2x 后识别质量明显更好（实测）。
                    Bitmap? upscaled = UpscaleForCode(bitmap, 2);
                    try
                    {
                        if (upscaled != null)
                        {
                            var (_, rescue) = RunEngineOnBitmap(engine, upscaled, CodeOptions);
                            var rescueBlocks = rescue.Select(item => ScaleBlock(item.Block, 1.0 / 2)).ToList();

                            // 1x 宽松再跑一遍：孤立括号在放大后不一定能检出，两次结果取并集能明显提高召回。
                            var (_, rescue1x) = RunEngineOnBitmap(engine, bitmap, CodeOptions);
                            rescueBlocks.AddRange(rescue1x.Select(item => item.Block));

                            var contextBlocks = primaryBlocks.Concat(rescueBlocks).ToList();
                            InferBraces(rescueBlocks, contextBlocks);
                            var mergedBlocks = MergeRescueBlocks(primaryBlocks, rescueBlocks);
                            if (mergedBlocks.Count > primaryBlocks.Count)
                            {
                                var scores = new Dictionary<string, float>();
                                foreach (var item in scoredBlocks.Concat(rescue).Concat(rescue1x))
                                {
                                    string key = BlockKey(item.Block);
                                    scores[key] = scores.TryGetValue(key, out float known) ? Math.Max(known, item.Score) : item.Score;
                                }

                                text = OcrLayoutEngine.FormatBlocks(mergedBlocks);
                                scoredBlocks = mergedBlocks
                                    .Select(block => (Block: block, Score: scores.TryGetValue(BlockKey(block), out float score) ? score : 0.9f))
                                    .ToList();
                            }
                        }
                    }
                    finally
                    {
                        BitmapPool.Return(upscaled);
                    }
                }
            }

            bool isMainResultSuspicious = string.IsNullOrWhiteSpace(text)
                || (scoredBlocks.Count > 0 && scoredBlocks.All(block =>
                    string.IsNullOrWhiteSpace(block.Block.Text)
                    || block.Block.Text.All(c => char.IsPunctuation(c) || char.IsWhiteSpace(c))
                    || block.Score < 0.6f));

            if (!isMainResultSuspicious)
            {
                return text;
            }

            foreach (ScriptModelInfo script in GetOrderedScripts(engineKind))
            {
                object? scriptEngine = GetScriptEngine(script, engineKind);
                if (scriptEngine == null) continue;

                (string scriptText, List<(OcrBlockInfo Block, float Score)> scriptBlocks) =
                    RunEngineOnBitmap(scriptEngine, bitmap);
                var validBlocks = scriptBlocks.Where(block => !string.IsNullOrWhiteSpace(block.Block.Text)).ToList();
                if (validBlocks.Count == 0 || validBlocks.Average(block => block.Score) < 0.5f) continue;

                _lastWinningScript = script.Id;
                scoredBlocks = scriptBlocks;
                text = scriptText;
                break;
            }

            // 主链路的重赛同样收口，避免切换过语系后旧模型一直挂在缓存里。
            TrimScriptEngines(engineKind, _lastWinningScript);

            return text;
        }



    }
}