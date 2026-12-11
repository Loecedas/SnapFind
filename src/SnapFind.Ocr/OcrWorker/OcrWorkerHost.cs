using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Threading;

namespace SnapFind.OcrWorker
{
    internal static class OcrWorkerHost
    {
        internal static int Run()
        {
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
                    else if (request.Warmup || (string.IsNullOrWhiteSpace(request.MemoryMapName) && string.IsNullOrWhiteSpace(request.ImagePath)))
                    {
                        OcrHelper.StartInitialize();
                        bool ready = OcrHelper.WaitForWorkerReady(TimeSpan.FromSeconds(30));
                        response = new WorkerResponse { Ok = ready, Error = ready ? null : "engine not ready" };
                    }
                    else
                    {
                        response = Recognize(request);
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

        private static WorkerResponse Recognize(WorkerRequest request)
        {
            var watch = Stopwatch.StartNew();
            OcrHelper.StartInitialize();
            if (!OcrHelper.WaitForWorkerReady(TimeSpan.FromSeconds(30)))
            {
                return new WorkerResponse { Ok = false, Error = "engine not ready" };
            }

            using Bitmap bitmap = !string.IsNullOrWhiteSpace(request.MemoryMapName)
                ? ReadBitmapFromMemoryMap(request)
                : new Bitmap(request.ImagePath!);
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

        private static unsafe Bitmap ReadBitmapFromMemoryMap(WorkerRequest request)
        {
            if (request.Width <= 0 || request.Height <= 0 || request.Stride <= 0 || request.ByteLength <= 0)
            {
                throw new ArgumentException("invalid shared memory image dimensions");
            }

            using var mmf = MemoryMappedFile.OpenExisting(request.MemoryMapName!, MemoryMappedFileRights.Read);
            using var accessor = mmf.CreateViewAccessor(0, request.ByteLength, MemoryMappedFileAccess.Read);

            var bitmap = new Bitmap(request.Width, request.Height, PixelFormat.Format32bppArgb);
            BitmapData? data = null;
            byte* srcPtr = null;
            bool pointerAcquired = false;

            try
            {
                accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref srcPtr);
                pointerAcquired = true;

                data = bitmap.LockBits(
                    new Rectangle(0, 0, request.Width, request.Height),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppArgb);

                byte* dstPtr = (byte*)data.Scan0;
                int copyRowBytes = Math.Min(request.Stride, Math.Abs(data.Stride));
                if (data.Stride == request.Stride && data.Stride > 0)
                {
                    long totalBytes = Math.Min(request.ByteLength, (long)data.Stride * request.Height);
                    Buffer.MemoryCopy(srcPtr, dstPtr, totalBytes, totalBytes);
                }
                else
                {
                    for (int y = 0; y < request.Height; y++)
                    {
                        Buffer.MemoryCopy(
                            srcPtr + (long)y * request.Stride,
                            dstPtr + (long)y * data.Stride,
                            copyRowBytes,
                            copyRowBytes);
                    }
                }

                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
            finally
            {
                if (data != null)
                {
                    bitmap.UnlockBits(data);
                }
                if (pointerAcquired)
                {
                    accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                }
            }
        }
    }
}
