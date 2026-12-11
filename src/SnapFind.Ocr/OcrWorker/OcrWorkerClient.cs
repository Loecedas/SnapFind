using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind.OcrWorker
{
    internal static class OcrWorkerClient
    {
        private static readonly object Sync = new();
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(45);

        private static Process? _process;
        private static StreamWriter? _stdin;
        private static StreamReader? _stdout;
        private static System.Threading.Timer? _idleTimer;
        private static int _failures;
        private static bool _disabled;

        internal static bool Available
        {
            get { lock (Sync) return !_disabled; }
        }

        internal static void Warmup()
        {
            if (!Available) return;
            Task.Run(() =>
            {
                lock (Sync)
                {
                    try
                    {
                        if (!EnsureStartedLocked()) return;
                        SendLocked(new WorkerRequest { Warmup = true });
                        ReadResponseLocked();
                        TouchIdleLocked();
                    }
                    catch
                    {
                        ShutdownLocked();
                    }
                }
            });
        }

        internal static bool TryRecognize(Bitmap bitmap, out string text, out List<(OcrBlockInfo Block, float Score)> blocks)
        {
            text = string.Empty;
            blocks = new List<(OcrBlockInfo Block, float Score)>();
            if (!Available) return false;

            string? tempPath = null;
            MemoryMappedFile? mmf = null;
            MemoryMappedViewAccessor? accessor = null;
            lock (Sync)
            {
                try
                {
                    if (!EnsureStartedLocked()) return false;

                    WorkerRequest request;
                    if (TryCreateSharedImage(bitmap, out mmf, out accessor, out WorkerRequest? shmRequest))
                    {
                        request = shmRequest!;
                    }
                    else
                    {
                        tempPath = Path.Combine(Path.GetTempPath(), "snapfind-ocr-" + Guid.NewGuid().ToString("N") + ".png");
                        bitmap.Save(tempPath, ImageFormat.Png);
                        request = new WorkerRequest { ImagePath = tempPath };
                    }

                    SendLocked(request);
                    WorkerResponse? response = ReadResponseLocked();
                    TouchIdleLocked();

                    if (response == null || !response.Ok || response.Text == null)
                    {
                        RegisterFailureLocked(response?.Error);
                        return false;
                    }

                    _failures = 0;
                    text = response.Text;
                    blocks = (response.Blocks ?? new List<WorkerBlockDto>()).Select(dto => (
                        new OcrBlockInfo
                        {
                            Text = dto.Text,
                            X = dto.X,
                            Y = dto.Y,
                            Width = dto.Width,
                            Height = dto.Height
                        },
                        dto.Score)).ToList();
                    return true;
                }
                catch (Exception ex)
                {
                    RegisterFailureLocked(ex.Message);
                    return false;
                }
                finally
                {
                    accessor?.Dispose();
                    mmf?.Dispose();
                    if (tempPath != null)
                    {
                        try { File.Delete(tempPath); } catch { }
                    }
                }
            }
        }

        private static unsafe bool TryCreateSharedImage(
            Bitmap bitmap,
            out MemoryMappedFile? mmf,
            out MemoryMappedViewAccessor? accessor,
            out WorkerRequest? request)
        {
            mmf = null;
            accessor = null;
            request = null;

            Bitmap source = bitmap;
            Bitmap? normalized = null;
            BitmapData? data = null;
            bool pointerAcquired = false;

            try
            {
                if (bitmap.PixelFormat != PixelFormat.Format32bppArgb)
                {
                    normalized = bitmap.Clone(new Rectangle(0, 0, bitmap.Width, bitmap.Height), PixelFormat.Format32bppArgb);
                    source = normalized;
                }

                data = source.LockBits(
                    new Rectangle(0, 0, source.Width, source.Height),
                    ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppArgb);

                int width = source.Width;
                int height = source.Height;
                int rowBytes = width * 4;
                int targetStride = data.Stride == rowBytes && data.Stride > 0 ? data.Stride : rowBytes;
                long byteLength = (long)targetStride * height;
                if (byteLength <= 0) return false;

                string mapName = "Local\\SnapFindOcr_" + Guid.NewGuid().ToString("N");
                mmf = MemoryMappedFile.CreateNew(mapName, byteLength, MemoryMappedFileAccess.ReadWrite);
                accessor = mmf.CreateViewAccessor(0, byteLength, MemoryMappedFileAccess.Write);

                byte* dstPtr = null;
                accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref dstPtr);
                pointerAcquired = true;

                byte* srcPtr = (byte*)data.Scan0;
                if (data.Stride == targetStride && data.Stride > 0)
                {
                    Buffer.MemoryCopy(srcPtr, dstPtr, byteLength, byteLength);
                }
                else
                {
                    for (int y = 0; y < height; y++)
                    {
                        Buffer.MemoryCopy(srcPtr + (long)y * data.Stride, dstPtr + (long)y * targetStride, targetStride, rowBytes);
                    }
                }

                request = new WorkerRequest
                {
                    MemoryMapName = mapName,
                    Width = width,
                    Height = height,
                    Stride = targetStride,
                    ByteLength = byteLength
                };
                return true;
            }
            catch
            {
                accessor?.Dispose();
                mmf?.Dispose();
                accessor = null;
                mmf = null;
                request = null;
                return false;
            }
            finally
            {
                if (pointerAcquired && accessor != null)
                {
                    accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                }
                if (data != null)
                {
                    source.UnlockBits(data);
                }
                normalized?.Dispose();
            }
        }

        internal static void Shutdown()
        {
            lock (Sync) ShutdownLocked();
        }

        private static bool EnsureStartedLocked()
        {
            if (_process != null && !_process.HasExited) return true;
            ShutdownLocked();

            string exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SnapFind.exe");
            if (!File.Exists(exe))
            {
                _disabled = true;
                return false;
            }

            var startInfo = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardInputEncoding = System.Text.Encoding.UTF8
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                string entryDll = Path.Combine(AppContext.BaseDirectory, "SnapFind.dll");
                if (File.Exists(entryDll))
                {
                    startInfo.ArgumentList.Add("exec");
                    startInfo.ArgumentList.Add(entryDll);
                }
            }
            startInfo.ArgumentList.Add("--ocr-worker");

            var process = Process.Start(startInfo);
            if (process == null)
            {
                _disabled = true;
                return false;
            }

            _process = process;
            _stdin = process.StandardInput;
            _stdout = process.StandardOutput;
            return true;
        }

        private static void SendLocked(WorkerRequest request)
        {
            if (_stdin == null) throw new InvalidOperationException("worker stdin unavailable");
            _stdin.WriteLine(WorkerJson.Serialize(request));
            _stdin.Flush();
        }

        private static WorkerResponse? ReadResponseLocked()
        {
            if (_stdout == null) throw new InvalidOperationException("worker stdout unavailable");

            var readTask = _stdout.ReadLineAsync();
            if (!readTask.Wait(ReadTimeout))
            {
                throw new TimeoutException("worker response timeout");
            }

            string? line = readTask.Result;
            return string.IsNullOrWhiteSpace(line) ? null : WorkerJson.Deserialize<WorkerResponse>(line);
        }

        private static void TouchIdleLocked()
        {
            _idleTimer?.Dispose();
            _idleTimer = new System.Threading.Timer(_ =>
            {
                lock (Sync) ShutdownLocked();
            }, null, IdleTimeout, Timeout.InfiniteTimeSpan);
        }

        private static void RegisterFailureLocked(string? message)
        {
            _failures++;
            OcrWorkerLog(message);
            ShutdownLocked();
            if (_failures >= 2)
            {
                _disabled = true;
            }
        }

        private static void ShutdownLocked()
        {
            _idleTimer?.Dispose();
            _idleTimer = null;

            try { _stdin?.Dispose(); } catch { }
            try { _stdout?.Dispose(); } catch { }

            try
            {
                if (_process != null && !_process.HasExited) _process.Kill(entireProcessTree: true);
            }
            catch { }

            _process?.Dispose();
            _process = null;
            _stdin = null;
            _stdout = null;
        }

        private static void OcrWorkerLog(string? message)
        {
            try { DiagLog.Warn("OcrWorker", message ?? "unknown failure"); } catch { }
        }
    }
}
