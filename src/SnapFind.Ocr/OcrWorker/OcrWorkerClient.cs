using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind.OcrWorker
{
    /// <summary>
    /// 父进程侧的 OCR 子进程客户端。
    ///
    /// - 首次调用/预热时拉起 <c>SnapFind.exe --ocr-worker</c>，之后复用同一进程；
    /// - 空闲 5 分钟自动结束，避免长期占内存；
    /// - 任何一步失败都返回 false，调用方回落到进程内识别，不会让截图功能不可用。
    /// </summary>
    internal static class OcrWorkerClient
    {
        private static readonly object Sync = new();
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);
        // 45 秒空闲即释放 worker，兼顾连续截图热复用与闲时内存归零
        private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(45);

        private static Process? _process;
        private static StreamWriter? _stdin;
        private static StreamReader? _stdout;
        private static System.Threading.Timer? _idleTimer;
        private static int _failures;
        private static bool _disabled;

        /// <summary>当前是否可用（被多次失败禁用后为 false）。</summary>
        internal static bool Available
        {
            get { lock (Sync) return !_disabled; }
        }

        /// <summary>后台预热：提前拉起子进程并加载模型，避免第一次截图多等几百毫秒。</summary>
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
            lock (Sync)
            {
                try
                {
                    if (!EnsureStartedLocked()) return false;

                    tempPath = Path.Combine(Path.GetTempPath(), "snapfind-ocr-" + Guid.NewGuid().ToString("N") + ".png");
                    bitmap.Save(tempPath, System.Drawing.Imaging.ImageFormat.Png);

                    SendLocked(new WorkerRequest { ImagePath = tempPath });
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
                    if (tempPath != null)
                    {
                        try { File.Delete(tempPath); } catch { }
                    }
                }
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
