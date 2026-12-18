using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SnapFind
{
    public enum DiagLevel
    {
        Info,
        Warn,
        Error
    }

    /// <summary>
    /// 一条诊断日志。时间戳统一按 UTC 存储，展示时再转本地时间，
    /// 这样跨时区复现问题时不会因为"用户机器时区不同"而误读顺序。
    /// </summary>
    public sealed class DiagEntry
    {
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
        public DiagLevel Level { get; init; } = DiagLevel.Info;
        public string Category { get; init; } = "";
        public string Message { get; init; } = "";

        public string LevelName => Level switch
        {
            DiagLevel.Error => "ERROR",
            DiagLevel.Warn => "WARN",
            _ => "INFO"
        };

        /// <summary>写入磁盘的格式（带完整日期，便于事后追溯）。</summary>
        public string ToLogLine()
        {
            string ts = TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            string cat = string.IsNullOrWhiteSpace(Category) ? "General" : Category;
            return $"{ts} [{LevelName}] [{cat}] {Message}";
        }

        /// <summary>复制进诊断报告的短格式（同一天内只显示时刻，节省篇幅）。</summary>
        public string ToReportLine()
        {
            string ts = TimestampUtc.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            string cat = string.IsNullOrWhiteSpace(Category) ? "General" : Category;
            return $"{ts} [{LevelName,-5}] [{cat}] {Message}";
        }
    }

    /// <summary>
    /// 轻量级诊断日志：
    /// <list type="bullet">
    /// <item>写入 <c>cache/logs/snapfind.log</c>，超过 1 MB 自动轮转为 <c>snapfind.1.log</c>；</item>
    /// <item>同时在内存里保留最近若干条，供"复制诊断报告"直接附带；</item>
    /// <item>任何异常都被吞掉（日志自身绝不允许拖垮主程序）。</item>
    /// </list>
    /// 注意：宿主自身不记录 OCR 识别出来的文字；插件日志可能含任意文本，
    /// 写入前做路径/URL 脱敏，诊断报告默认省略插件日志原文。
    /// </summary>
    public static class DiagLog
    {
        public static readonly DateTime SessionStartUtc = DateTime.UtcNow;
        private static bool _started;

        public static void MarkStarted()
        {
            lock (Sync) { if (_started) return; _started = true; }
            Info("Lifecycle", $"Start pid={System.Diagnostics.Process.GetCurrentProcess().Id}");
        }

        private const int RingCapacity = 200;
        private const long MaxFileBytes = 1024L * 1024L;
        private const int SizeCheckInterval = 128;

        private static readonly object Sync = new object();
        private static readonly Queue<DiagEntry> Ring = new Queue<DiagEntry>(RingCapacity);

        private static StreamWriter? _writer;
        private static bool _writerUnavailable;
        private static int _writesSinceSizeCheck;
        private static int _errorCount;
        private static int _warnCount;

        public static string LogDirectory =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache", "logs");

        public static string LogFilePath => Path.Combine(LogDirectory, "snapfind.log");

        public static string ArchivedLogFilePath => Path.Combine(LogDirectory, "snapfind.1.log");

        public static TimeSpan SessionUptime => DateTime.UtcNow - SessionStartUtc;

        public static int ErrorCount
        {
            get { lock (Sync) { return _errorCount; } }
        }

        public static int WarnCount
        {
            get { lock (Sync) { return _warnCount; } }
        }

        public static void Info(string category, string message)
        {
            Write(DiagLevel.Info, category, message);
        }

        public static void Warn(string category, string message)
        {
            Write(DiagLevel.Warn, category, message);
        }

        public static void Error(string category, string message, Exception? exception = null)
        {
            Write(DiagLevel.Error, category, ComposeMessage(message, exception));
        }

        public static void Exception(string category, Exception exception, string? context = null)
        {
            string message = string.IsNullOrWhiteSpace(context)
                ? $"{exception.GetType().Name}: {exception.Message}"
                : $"{context} -> {exception.GetType().Name}: {exception.Message}";
            Write(DiagLevel.Error, category, ComposeMessage(message, exception));
        }

        /// <summary>最近若干条日志（按时间正序），供诊断报告使用。</summary>
        public static IReadOnlyList<DiagEntry> RecentEntries(int maxEntries = 100)
        {
            lock (Sync)
            {
                var list = new List<DiagEntry>(Ring);
                if (maxEntries > 0 && list.Count > maxEntries)
                {
                    list.RemoveRange(0, list.Count - maxEntries);
                }
                return list;
            }
        }

        public static int RecentCount
        {
            get { lock (Sync) { return Ring.Count; } }
        }

        /// <summary>
        /// 读取日志文件末尾若干行（用于本会话开始前的历史记录，例如上次崩溃前的线索）。
        /// </summary>
        public static IReadOnlyList<string> ReadFileTail(int maxLines = 40)
        {
            var lines = new List<string>();
            try
            {
                if (maxLines <= 0 || !File.Exists(LogFilePath)) return lines;

                using var stream = new FileStream(LogFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Encoding.UTF8);

                var buffer = new Queue<string>(maxLines);
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    buffer.Enqueue(line);
                    while (buffer.Count > maxLines) buffer.Dequeue();
                }
                lines.AddRange(buffer);
            }
            catch
            {
                // 读不到就算了：报告本身不能因为日志文件被占用而失败。
            }
            return lines;
        }

        public static long LogFileSize
        {
            get
            {
                try
                {
                    var info = new FileInfo(LogFilePath);
                    return info.Exists ? info.Length : 0L;
                }
                catch
                {
                    return 0L;
                }
            }
        }

        /// <summary>进程退出/致命异常前调用，确保缓冲内容落盘。</summary>
        public static void Flush()
        {
            lock (Sync)
            {
                try
                {
                    _writer?.Flush();
                }
                catch
                {
                    // ignore
                }
            }
        }

        /// <summary>清空当前日志、轮转归档与内存缓冲；返回是否全部删除成功。</summary>
        public static bool Clear()
        {
            lock (Sync)
            {
                try
                {
                    try { _writer?.Dispose(); } catch { }
                    _writer = null;
                    _writerUnavailable = false;
                    _writesSinceSizeCheck = 0;
                    Ring.Clear();
                    _errorCount = 0;
                    _warnCount = 0;

                    bool ok = true;
                    try { if (File.Exists(LogFilePath)) File.Delete(LogFilePath); } catch { ok = false; }
                    try { if (File.Exists(ArchivedLogFilePath)) File.Delete(ArchivedLogFilePath); } catch { ok = false; }
                    return ok;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>仅用于单元测试：清空内存环形缓冲与计数器，不触碰磁盘日志。</summary>
        public static void ResetInMemoryForTests()
        {
            lock (Sync)
            {
                Ring.Clear();
                _errorCount = 0;
                _warnCount = 0;
            }
        }

        private static string ComposeMessage(string message, Exception? exception)
        {
            if (exception == null) return message;

            string detail = exception.ToString();
            if (detail.Length > 3000)
            {
                detail = detail.Substring(0, 3000) + " …(truncated)";
            }
            // 多行堆栈缩进后拼接，保证一条日志仍是一行开头的可读记录
            return message + Environment.NewLine + "    " + detail.Replace("\r\n", "\n").Replace("\n", Environment.NewLine + "    ");
        }

        private static void Write(DiagLevel level, string category, string message)
        {
            try
            {
                var entry = new DiagEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Level = level,
                    Category = category ?? "",
                    Message = DiagRedactor.Redact(message)
                };

                lock (Sync)
                {
                    Ring.Enqueue(entry);
                    while (Ring.Count > RingCapacity) Ring.Dequeue();

                    if (level == DiagLevel.Error) _errorCount++;
                    else if (level == DiagLevel.Warn) _warnCount++;

                    var writer = EnsureWriterLocked();
                    if (writer == null) return;

                    writer.WriteLine(entry.ToLogLine());
                    writer.Flush();

                    _writesSinceSizeCheck++;
                    if (_writesSinceSizeCheck >= SizeCheckInterval)
                    {
                        _writesSinceSizeCheck = 0;
                        RotateIfNeededLocked();
                    }
                }
            }
            catch
            {
                // 日志不能反过来影响主流程
            }
        }

        private static StreamWriter? EnsureWriterLocked()
        {
            if (_writer != null) return _writer;
            if (_writerUnavailable) return null;

            try
            {
                string dir = LogDirectory;
                Directory.CreateDirectory(dir);

                // 启动时先做一次轮转判断，避免日志无限增长
                TryRotateOnOpenLocked();

                var stream = new FileStream(LogFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 4096, false);
                _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
                return _writer;
            }
            catch
            {
                // cache 目录不可写（例如只读介质、权限不足）：降级为纯内存日志
                _writerUnavailable = true;
                _writer = null;
                return null;
            }
        }

        private static void TryRotateOnOpenLocked()
        {
            try
            {
                var info = new FileInfo(LogFilePath);
                if (!info.Exists || info.Length < MaxFileBytes) return;

                string archived = ArchivedLogFilePath;
                if (File.Exists(archived)) File.Delete(archived);
                File.Move(LogFilePath, archived);
            }
            catch
            {
                // 轮转失败不影响继续追加
            }
        }

        private static void RotateIfNeededLocked()
        {
            if (_writer == null) return;

            try
            {
                var info = new FileInfo(LogFilePath);
                if (!info.Exists || info.Length < MaxFileBytes) return;

                // 先关掉句柄再移动，否则 Windows 上文件被占用
                try
                {
                    _writer.Flush();
                    _writer.Dispose();
                }
                catch
                {
                    // ignore
                }
                _writer = null;

                string archived = ArchivedLogFilePath;
                if (File.Exists(archived)) File.Delete(archived);
                File.Move(LogFilePath, archived);

                // 下一条日志会重新以 Append 模式打开新文件
            }
            catch
            {
                // 出错时保持降级状态，下一条日志会尝试重新打开
            }
        }
    }
}
