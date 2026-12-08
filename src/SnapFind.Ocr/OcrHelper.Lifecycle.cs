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
        // 内存整理节流状态（性能：避免每次识别后都强制全堆 GC）。
        private static int _forceTrim;
        private static long _lastTrimTicks;

        public static void FreeMklBuffers()

        {

            try

            {

                MKL_Free_Buffers();

            }

            catch

            {

                try

                {

                    mkl_free_buffers();

                }

                catch { }

            }

        }



        /// <summary>

        /// 把 System.Drawing.Bitmap 的像素直接拷贝到 SKBitmap，避免 PNG 编解码带来的

        /// 额外全图缓冲。截图层固定使用 32bppArgb，其它来源在这里统一归一化。

        /// 返回的 SKBitmap 所有权归调用方（Recognize 侧 using 释放）；归一化中间位图与

        /// BitmapData 在本方法内释放，任何失败路径下都不遗留整图副本。

        /// </summary>

        private static SKBitmap ToSkBitmap(Bitmap bitmap)

        {

            var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);

            var destination = new SKBitmap(info);


            Bitmap source = bitmap;

            Bitmap? normalized = null;


            BitmapData? data = null;

            try

            {

                if (bitmap.PixelFormat != PixelFormat.Format32bppArgb)

                {

                    normalized = bitmap.Clone(new Rectangle(0, 0, bitmap.Width, bitmap.Height), PixelFormat.Format32bppArgb);

                    source = normalized;

                }


                data = source.LockBits(new Rectangle(0, 0, source.Width, source.Height),

                                       ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);


                int copyBytes = Math.Min(data.Stride, destination.RowBytes);

                var row = new byte[copyBytes];

                IntPtr destinationPixels = destination.GetPixels();


                for (int y = 0; y < source.Height; y++)

                {

                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, copyBytes);

                    Marshal.Copy(row, 0, IntPtr.Add(destinationPixels, y * destination.RowBytes), copyBytes);

                }

                return destination;

            }

            catch

            {

                destination.Dispose();

                throw;

            }

            finally

            {

                if (data != null)

                {

                    source.UnlockBits(data);

                }

                normalized?.Dispose();

            }

        }



        /// <summary>

        /// 只裁剪工作集（任务管理器里显示的“内存”），不触发 GC。

        /// 识别刚结束时调用，可立刻把任务管理器数字压回去。

        /// </summary>

        public static void TrimWorkingSet()

        {

            try

            {

                using var process = System.Diagnostics.Process.GetCurrentProcess();

                EmptyWorkingSet(process.Handle);

            }

            catch { }

        }



        /// <summary>

        /// 请求一次内存整理。多次调用会合并；延迟执行可以确保调用方的 bitmap / 结果窗口

        /// 已经完成分配和释放，避免在最需要回收的对象还活着的时候做 GC。

        /// </summary>

        public static void RequestMemoryTrim(int delayMs = 500)

        {

            if (Interlocked.Exchange(ref _trimScheduled, 1) == 1)

            {

                return;

            }



            Task.Run(async () =>

            {

                try

                {

                    if (delayMs > 0)

                    {

                        await Task.Delay(delayMs).ConfigureAwait(false);

                    }



                    // 有推理在跑时不要做 GC / MKL 释放，等它结束后再整理。

                    int waited = 0;

                    while (Volatile.Read(ref _inFlightCount) > 0 && waited < 10000)

                    {

                        await Task.Delay(100).ConfigureAwait(false);

                        waited += 100;

                    }

                    if (Volatile.Read(ref _inFlightCount) > 0)

                    {

                        return;

                    }



                    // 性能优化：节流后只做一次回收，避免高频截图时每次识别都全局停顿。
                    const long TrimIntervalMs = 5000;
                    long _nowTicks = Environment.TickCount64;
                    bool _force = Interlocked.Exchange(ref _forceTrim, 0) == 1;
                    long sinceLast = _nowTicks - Interlocked.Read(ref _lastTrimTicks);
                    if (!_force && sinceLast < TrimIntervalMs)
                    {
                        // 刚整理过：不重复回收，但要保证"这一轮识别结束后"总会回收一次，
                        // 否则连续截图后内存数字会一直停在峰值。
                        long remaining = Math.Max(50, TrimIntervalMs - sinceLast);
                        Volatile.Write(ref _trimScheduled, 0);
                        // 显式丢弃：这里就是要"安排一次稍后的回收"，不等它完成。
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay((int)remaining).ConfigureAwait(false);
                                RequestMemoryTrim(0);
                            }
                            catch { }
                        });
                        return;
                    }
                    Interlocked.Exchange(ref _lastTrimTicks, _nowTicks);
                    CompactAndTrimCore();
                }

                catch { }

                finally

                {

                    Volatile.Write(ref _trimScheduled, 0);

                }

            });

        }

        /// <summary>
        /// 立即执行一次完整回收（跳过节流），仅在确认无进程内推理时执行。
        /// 适合在覆盖层关闭释放整屏帧后于后台线程立即调用。
        /// </summary>
        public static void TrimNow()
        {
            if (Volatile.Read(ref _inFlightCount) > 0) return;
            try
            {
                Interlocked.Exchange(ref _lastTrimTicks, Environment.TickCount64);
                CompactAndTrimCore();
            }
            catch { }
        }

        /// <summary>
        /// 窗口首次渲染完成后的轻量托管堆整理（不阻塞 UI，不受 5s 节流限制）。
        /// 清理 XAML 解析、主题初始化与排版产生的临时对象；重型窗口可按需附加工作集归还。
        /// </summary>
        public static void TrimAfterUiRender(int delayMs = 150, bool trimWorkingSet = false)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    if (delayMs > 0) await Task.Delay(delayMs).ConfigureAwait(false);
                    if (Volatile.Read(ref _inFlightCount) > 0) return;
                    GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
                    if (trimWorkingSet) TrimWorkingSet();
                }
                catch { }
            });
        }

        private static void CompactAndTrimCore()
        {
            if (IsPaddleEngineActive())
            {
                lock (_syncLock)
                {
                    FreeMklBuffers();
                }
            }

            // LOH 只有 Gen2 压缩回收才会真正交还；WPF 位图/HwndTarget 存在终结器链，
            // 等待终结器后再补一次回收可更快释放非托管缓冲。
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

            TrimWorkingSet();
        }



        public static void OptimizeMemory()
        {
            Interlocked.Exchange(ref _forceTrim, 1);
            RequestMemoryTrim(50);
        }



        public static void Dispose()
        {
            object? engineToDispose = null;
            List<object> scriptEnginesToDispose;
            lock (_lock)
            {
                if (_disposeTimer != null)
                {
                    _disposeTimer.Dispose();
                    _disposeTimer = null;
                }

                engineToDispose = _engine;
                _engine = null;
                _initTask = null;
                _initializingEngineKind = "";
                _initializingModel = "";
                _initError = "";
            }

            lock (_fallbackLock)
            {
                scriptEnginesToDispose = _scriptEngines.Values.ToList();
                _scriptEngines.Clear();
                _lastWinningScript = null;
            }

            if (engineToDispose != null)
            {
                DisposeEngineWhenIdle(engineToDispose);
            }
            foreach (object scriptEngine in scriptEnginesToDispose)
            {
                DisposeEngineWhenIdle(scriptEngine);
            }

            OptimizeMemory();
        }

        /// <summary>
        /// 只保留指定语系的识别引擎，其余立即释放。
        /// 多语系重赛会逐个加载 rec 模型（每个 10–20MB 权重 + workspace），
        /// 不回收的话一次识别就可能让 3–5 个模型常驻，这是单次识别内存飙升的主因之一。
        /// keepScriptId 传 null 表示全部释放。
        /// </summary>
        internal static void TrimScriptEngines(string engineKind, string? keepScriptId)
        {
            var enginesToDispose = new List<object>();
            lock (_fallbackLock)
            {
                // 重赛进行中：可能有引擎正在被使用，跳过本轮回收，交给重赛结束时的那次调用。
                if (_fallbackBusy) return;

                foreach (string key in _scriptEngines.Keys.ToList())
                {
                    if (!key.StartsWith(engineKind + "|", StringComparison.OrdinalIgnoreCase)) continue;
                    if (keepScriptId != null && KeyMatchesScript(key, engineKind, keepScriptId)) continue;

                    enginesToDispose.Add(_scriptEngines[key]);
                    _scriptEngines.Remove(key);
                }
            }

            foreach (object engine in enginesToDispose)
            {
                // 走“空闲即释放”路径：内部会拿 _syncLock，避免打断正在进行的推理。
                DisposeEngineWhenIdle(engine);
            }

            if (enginesToDispose.Count > 0) RequestMemoryTrim(0);
        }

        public static Task WaitForInferenceIdleAsync()
        {
            return Task.Run(() =>
            {
                lock (_syncLock)
                {
                }
            });
        }

        /// <summary>
        /// 语系包下载/删除开始时调用：标记该语系“暂停使用”，卸载并释放缓存的识别引擎，同时等待当前推理结束，
        /// 避免 Windows 上模型文件仍被占用；处理完成后必须调用 <see cref="EndScriptPackUpdateAsync"/>。
        /// engineKind 取 "RapidOCR" / "PaddleOCR"。
        /// </summary>
        internal static Task StartScriptPackUpdateAsync(string engineKind, string scriptId)
        {
            return Task.Run(() =>
            {
                var engines = new List<object>();
                lock (_fallbackLock)
                {
                    _scriptPackUpdating.Add(engineKind + "|" + scriptId);
                    foreach (string key in _scriptEngines.Keys
                        .Where(key => KeyMatchesScript(key, engineKind, scriptId))
                        .ToList())
                    {
                        engines.Add(_scriptEngines[key]);
                        _scriptEngines.Remove(key);
                    }

                    if (string.Equals(_lastWinningScript, scriptId, StringComparison.OrdinalIgnoreCase))
                    {
                        _lastWinningScript = null;
                    }

                    // 安装/删除后让多语言重赛立即重新尝试，而不是等 60 秒失败冷却结束。
                    _lastRefineFailAt = DateTime.MinValue;
                }

                // 与识别共用 _syncLock：等当前推理结束后再释放引擎，避免释放正在使用的模型。
                lock (_syncLock)
                {
                    foreach (object engine in engines)
                    {
                        try { DisposeEngineNow(engine); } catch { }
                    }
                }
            });
        }

        /// <summary>语系包下载/删除结束后调用：解除“暂停使用”标记，允许路由重新加载该语系。</summary>
        internal static Task EndScriptPackUpdateAsync(string engineKind, string scriptId)
        {
            return Task.Run(() =>
            {
                lock (_fallbackLock)
                {
                    _scriptPackUpdating.Remove(engineKind + "|" + scriptId);
                }
            });
        }

        internal static bool IsScriptPackUpdating(string engineKind, string scriptId)
        {
            lock (_fallbackLock)
            {
                return _scriptPackUpdating.Contains(engineKind + "|" + scriptId);
            }
        }

        private static bool KeyMatchesScript(string key, string engineKind, string scriptId)
        {
            // 语系引擎缓存键格式：{engineKind}|{model}|{scriptId}
            return key.StartsWith(engineKind + "|", StringComparison.OrdinalIgnoreCase)
                && key.EndsWith("|" + scriptId, StringComparison.OrdinalIgnoreCase);
        }

        public static Task UnloadPaddleAsync()
        {
            return Task.Run(() =>
            {
                object? engineToDispose = null;
                List<object> scriptEnginesToDispose = new List<object>();
                lock (_syncLock)
                {
                    lock (_lock)
                    {
                        if (string.Equals(_currentEngineKind, "PaddleOCR", StringComparison.OrdinalIgnoreCase))
                        {
                            engineToDispose = _engine;
                            _engine = null;
                            _currentEngineKind = "";
                            _currentModel = "";
                            _initTask = null;
                            _initializingEngineKind = "";
                            _initializingModel = "";
                            _initError = "";
                        }
                    }

                    lock (_fallbackLock)
                    {
                        foreach (string key in _scriptEngines.Keys
                            .Where(key => key.StartsWith("PaddleOCR|", StringComparison.OrdinalIgnoreCase))
                            .ToList())
                        {
                            scriptEnginesToDispose.Add(_scriptEngines[key]);
                            _scriptEngines.Remove(key);
                        }
                        _lastWinningScript = null;
                    }

                    if (engineToDispose != null) DisposeEngineNow(engineToDispose);
                    foreach (object engine in scriptEnginesToDispose) DisposeEngineNow(engine);
                }
                RequestMemoryTrim(0);
            });
        }

        private static bool IsPaddleEngineActive()
        {
            lock (_lock)
            {
                return string.Equals(_currentEngineKind, "PaddleOCR", StringComparison.OrdinalIgnoreCase);
            }
        }

        private static void DisposeEngineNow(object engine)
        {
            if (engine is RapidOcr)
            {
                if (engine is IDisposable disposable) disposable.Dispose();
                return;
            }

            PaddleOcrBridge.DisposeEngine(engine);
        }




        // Wait until no inference is in flight (or a short timeout elapses) and then dispose

        // the supplied engine. This avoids ObjectDisposedException when a model swap or the

        // 5-minute timer fires while a screenshot's OCR is still running.

        private static void DisposeEngineWhenIdle(object engine)
        {
            if (engine == null) return;

            Task.Run(() =>
            {
                try
                {
                    lock (_syncLock)
                    {
                        DisposeEngineNow(engine);
                    }
                }
                catch { }
            });
        }




        private static void ResetDisposeTimer()

        {

            lock (_lock)

            {

                if (_disposeTimer == null)

                {

                    _disposeTimer = new System.Threading.Timer(OnDisposeTimerFired, null, IdleTimeoutMs, System.Threading.Timeout.Infinite);

                }

                else

                {

                    _disposeTimer.Change(IdleTimeoutMs, System.Threading.Timeout.Infinite);

                }

            }

        }



        private static void OnDisposeTimerFired(object? state)

        {

            // 低内存优先：空闲超过 IdleTimeoutMs 就把主引擎与语系引擎全部释放，并把工作集还给系统。
            // 下次识别由 EnsureInitializedAsync 自动重建（会有几百毫秒的重载成本，属有意取舍）。

            try

            {

                if (_fallbackBusy) return;          // 多语系重赛进行中，跳过本轮

                // 真正的推理互斥由 DisposeEngineWhenIdle 里的 _syncLock 保证，
                // 这里只挡"重赛"这类批量加载场景。

                ReleaseEnginesForIdle();

            }

            catch { }

        }



        /// <summary>空闲释放：清空主引擎与语系引擎缓存，随后做一次工作集整理。</summary>

        private static void ReleaseEnginesForIdle()

        {

            object? engineToDispose;

            List<object> scriptEnginesToDispose;

            lock (_lock)

            {

                engineToDispose = _engine;

                _engine = null;

                _initTask = null;

                _initializingEngineKind = "";

                _initializingModel = "";

                _initError = "";

            }

            lock (_fallbackLock)

            {

                scriptEnginesToDispose = _scriptEngines.Values.ToList();

                _scriptEngines.Clear();

                _lastWinningScript = null;

            }

            if (engineToDispose != null) DisposeEngineWhenIdle(engineToDispose);

            foreach (object scriptEngine in scriptEnginesToDispose)

            {

                DisposeEngineWhenIdle(scriptEngine);

            }

            OptimizeMemory();

            TrimWorkingSet();

        }



        // Dispatch an error dialog to the WPF UI thread. Calling MessageBox.Show from a

        // background thread (e.g. when OCR init/recognition fails inside Task.Run) throws

        // InvalidOperationException because there is no interactive user on that thread.

        private static void ShowErrorOnUiThread(string message, string title)

        {

            try

            {

                var app = System.Windows.Application.Current;

                if (app == null)

                {

                    ModernDialog.Show(message, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);

                    return;

                }

                if (app.Dispatcher.CheckAccess())

                {

                    ModernDialog.Show(message, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);

                }

                else

                {

                    app.Dispatcher.BeginInvoke(new Action(() =>

                    {

                        ModernDialog.Show(message, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);

                    }));

                }

            }

            catch

            {

                // Never let notification failures crash the OCR pipeline.

            }

        }

    }
}