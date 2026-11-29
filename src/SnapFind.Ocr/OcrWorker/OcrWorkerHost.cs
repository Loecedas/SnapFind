using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

namespace SnapFind.OcrWorker
{
    /// <summary>
    /// 子进程侧的常驻循环：从 stdin 逐行读请求，识别后把文本与块坐标写回 stdout。
    ///
    /// 目的：把 OCR 的推理峰值（引擎 + 激活张量 + 位图副本，约 45 MB）挪到独立进程，
    /// 主进程只保留 WPF 基线（约 45–58 MB）。子进程闲置一段时间会被父进程结束。
    /// </summary>
    internal static class OcrWorkerHost
    {
        internal static int Run()
        {
            // 子进程内部禁止再走 worker 路径，否则会自己拉起自己。
            OcrHelper.MarkWorkerProcess();

            var output = new StreamWriter(Console.OpenStandardOutput(), System.Text.Encoding.UTF8) { AutoFlush = true };
            var input = new StreamReader(Console.OpenStandardInput(), System.Text.Encoding.UTF8);

            string? line;
            while ((line = input.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                WorkerResponse response;
                try
                {
                    WorkerRequest? request = WorkerJson.Deserialize<WorkerRequest>(line);
                    if (request == null)
                    {
                        response = new WorkerResponse { Ok = false, Error = "bad request" };
                    }
                    else if (request.Warmup || string.IsNullOrWhiteSpace(request.ImagePath))
                    {
                        OcrHelper.StartInitialize();
                        bool ready = OcrHelper.WaitForWorkerReady(TimeSpan.FromSeconds(30));
                        response = new WorkerResponse { Ok = ready, Error = ready ? null : "engine not ready" };
                    }
                    else
                    {
                        response = Recognize(request.ImagePath!);
                    }
                }
                catch (Exception ex)
                {
                    response = new WorkerResponse { Ok = false, Error = ex.GetType().Name + ": " + ex.Message };
                }

                output.WriteLine(WorkerJson.Serialize(response));
            }

            return 0;
        }

        private static WorkerResponse Recognize(string imagePath)
        {
            var watch = Stopwatch.StartNew();
            OcrHelper.StartInitialize();
            if (!OcrHelper.WaitForWorkerReady(TimeSpan.FromSeconds(30)))
            {
                return new WorkerResponse { Ok = false, Error = "engine not ready" };
            }

            using var bitmap = new Bitmap(imagePath);
            string text = OcrHelper.WorkerRecognize(bitmap, out List<(OcrBlockInfo Block, float Score)> blocks);
            watch.Stop();

            return new WorkerResponse
            {
                Ok = true,
                Text = text,
                ElapsedMs = watch.ElapsedMilliseconds,
                Blocks = blocks.Select(item => new WorkerBlockDto
                {
                    Text = item.Block.Text,
                    X = item.Block.X,
                    Y = item.Block.Y,
                    Width = item.Block.Width,
                    Height = item.Block.Height,
                    Score = item.Score
                }).ToList()
            };
        }
    }
}
