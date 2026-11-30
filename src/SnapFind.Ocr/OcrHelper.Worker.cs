using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace SnapFind
{
    public static partial class OcrHelper
    {
        private static volatile bool _isWorkerProcess;

        /// <summary>子进程标记：worker 内不允许再把自己当父进程去拉起子进程。</summary>
        internal static void MarkWorkerProcess() => _isWorkerProcess = true;

        internal static bool IsWorkerProcess => _isWorkerProcess;

        /// <summary>等待引擎就绪（worker 首帧用）。</summary>
        internal static bool WaitForWorkerReady(TimeSpan timeout)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < timeout)
            {
                lock (_lock)
                {
                    if (_engine != null) return true;
                }
                Thread.Sleep(50);
            }
            return false;
        }

        /// <summary>子进程内的识别入口：直接走进程内推理，不再触发 worker 分流。</summary>
        internal static string WorkerRecognize(Bitmap bitmap, out List<(OcrBlockInfo Block, float Score)> blocks)
        {
            try
            {
                return RunOcrInference(bitmap, out blocks, out _);
            }
            finally
            {
                // worker 是短命进程：每次识别完立即把工作集还给系统，
                // 否则它会以「识别完仍然 80 MB+」的形态长期驻留。
                try { OptimizeMemory(); } catch { }
            }
        }
    }
}
