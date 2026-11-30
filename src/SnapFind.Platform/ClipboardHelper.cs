using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;

namespace SnapFind
{
    /// <summary>
    /// 高可用工业级剪贴板安全操作辅助类
    /// 具备：Win32 原生高性能极速通道（首选）、微秒/毫秒级智能退避重试、原生假失败校验、STA 线程安全调度
    /// 彻底消除 WPF Clipboard.SetDataObject 在多剪贴板监听软件（如 ropy、zsclip）并发抢占下的 3~4 秒阻塞卡顿
    /// </summary>
    public static class ClipboardHelper
    {
        private const uint CF_UNICODETEXT = 13;
        private const uint GMEM_MOVEABLE = 0x0002;
        private const string CfHtmlFormatName = "HTML Format";

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalFree(IntPtr hMem);

        // 智能毫秒级退避序列，总耗时极短（<220ms），在争用释放瞬间即可精准写入
        private static readonly int[] RetryBackoffs = { 3, 6, 12, 20, 30, 40, 50, 60 };

        /// <summary>
        /// 安全将文本复制到系统剪贴板（首选 Win32 原生极速通道，毫秒级响应）
        /// </summary>
        /// <param name="text">待复制的文本</param>
        /// <returns>是否成功复制</returns>
        public static string? GetText()
        {
            try { return GetTextNative(); }
            catch { return null; }
        }

        public static bool SetText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return Clear();
            }

            // 1. 首选通道：Win32 原生 P/Invoke 写入
            // 直接操作操作系统剪贴板共享内存，绕过繁重的 WPF COM/OLE 层与 OleFlushClipboard，
            // 避免触发 WPF 内部写死的 10*100ms 同步阻塞重试，在高并发剪贴板监听器（如 ropy, zsclip）下通常 0~1ms 完成
            if (SetTextNative(text))
            {
                return true;
            }

            // 2. 次选校验：Win32 原生假失败校验
            // 若在收尾阶段有监听工具抢先读取，但目标文本实际上已写入成功，直接判定为成功
            try
            {
                if (GetTextNative() == text)
                {
                    return true;
                }
            }
            catch
            {
                // 静默忽略
            }

            // 3. 最终兜底：托管环境极简写入（仅在 STA 线程单次尝试，不加耗时循环）
            try
            {
                if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
                {
                    return Application.Current.Dispatcher.Invoke(() => SetTextManagedFallback(text));
                }
                return SetTextManagedFallback(text);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 使用原生 Win32 API 写入 Unicode 文本（首选核心引擎）
        /// </summary>
        private static bool SetTextNative(string text)
        {
            if (text == null) return false;

            byte[] bytes = System.Text.Encoding.Unicode.GetBytes(text + "\0");
            UIntPtr size = new UIntPtr((uint)bytes.Length);

            for (int i = 0; i < RetryBackoffs.Length; i++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    IntPtr hGlobal = IntPtr.Zero;
                    try
                    {
                        EmptyClipboard();

                        hGlobal = GlobalAlloc(GMEM_MOVEABLE, size);
                        if (hGlobal == IntPtr.Zero)
                        {
                            return false;
                        }

                        IntPtr target = GlobalLock(hGlobal);
                        if (target == IntPtr.Zero)
                        {
                            GlobalFree(hGlobal);
                            return false;
                        }

                        Marshal.Copy(bytes, 0, target, bytes.Length);
                        GlobalUnlock(hGlobal);

                        if (SetClipboardData(CF_UNICODETEXT, hGlobal) != IntPtr.Zero)
                        {
                            // 成功将所有权移交给剪贴板系统，不调用 GlobalFree
                            hGlobal = IntPtr.Zero;
                            return true;
                        }
                    }
                    finally
                    {
                        if (hGlobal != IntPtr.Zero)
                        {
                            GlobalFree(hGlobal);
                        }
                        CloseClipboard();
                    }
                }

                Thread.Sleep(RetryBackoffs[i]);
            }

            return false;
        }

        /// <summary>
        /// 使用原生 Win32 API 读取当前剪贴板 Unicode 文本（零 OLE 开销）
        /// </summary>
        public static string? GetTextNative()
        {
            for (int i = 0; i < 3; i++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    try
                    {
                        IntPtr hData = GetClipboardData(CF_UNICODETEXT);
                        if (hData != IntPtr.Zero)
                        {
                            IntPtr pText = GlobalLock(hData);
                            if (pText != IntPtr.Zero)
                            {
                                try
                                {
                                    return Marshal.PtrToStringUni(pText);
                                }
                                finally
                                {
                                    GlobalUnlock(hData);
                                }
                            }
                        }
                    }
                    finally
                    {
                        CloseClipboard();
                    }
                }
                Thread.Sleep(5);
            }
            return null;
        }

        /// <summary>
        /// 安全清空剪贴板（优先原生 Win32，零延迟）
        /// </summary>
        public static bool Clear()
        {
            // 优先原生 Win32 清空
            for (int i = 0; i < RetryBackoffs.Length; i++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    try
                    {
                        if (EmptyClipboard())
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        CloseClipboard();
                    }
                }
                Thread.Sleep(RetryBackoffs[i]);
            }

            // 托管轻量兜底
            try
            {
                if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
                {
                    return Application.Current.Dispatcher.Invoke(() =>
                    {
                        Clipboard.Clear();
                        return true;
                    });
                }
                Clipboard.Clear();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 把表格写入剪贴板：TSV 写 CF_UNICODETEXT，HTML 片段写 CF_HTML。
        /// <paramref name="html"/> 为 null 时只写文本（无格式复制）。
        /// 两种格式在同一个 OpenClipboard 会话里写入；任一格式写入失败时保留另一种成功的格式。
        /// </summary>
        public static bool SetTable(string tsv, string? html)
        {
            bool hasText = !string.IsNullOrEmpty(tsv);
            bool hasHtml = !string.IsNullOrEmpty(html);
            if (!hasText && !hasHtml) return Clear();

            try
            {
                if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
                {
                    return Application.Current.Dispatcher.Invoke(() => SetTable(tsv, html));
                }
            }
            catch
            {
                // 调度失败就继续走当前线程的原生通道
            }

            byte[]? textBytes = hasText ? System.Text.Encoding.Unicode.GetBytes(tsv + "\0") : null;
            byte[]? htmlBytes = hasHtml ? System.Text.Encoding.UTF8.GetBytes(BuildCfHtml(html!)) : null;
            uint htmlFormat = htmlBytes != null ? RegisterClipboardFormat(CfHtmlFormatName) : 0;
            if (htmlFormat == 0) htmlBytes = null;

            for (int i = 0; i < RetryBackoffs.Length; i++)
            {
                if (!OpenClipboard(IntPtr.Zero)) { Thread.Sleep(RetryBackoffs[i]); continue; }

                bool wroteText = false;
                bool wroteHtml = false;
                IntPtr textHandle = IntPtr.Zero;
                IntPtr htmlHandle = IntPtr.Zero;
                try
                {
                    EmptyClipboard();

                    if (textBytes != null)
                    {
                        textHandle = AllocGlobal(textBytes);
                        if (textHandle != IntPtr.Zero &&
                            SetClipboardData(CF_UNICODETEXT, textHandle) != IntPtr.Zero)
                        {
                            textHandle = IntPtr.Zero; // 所有权已交给剪贴板
                            wroteText = true;
                        }
                    }

                    if (htmlBytes != null)
                    {
                        htmlHandle = AllocGlobal(htmlBytes);
                        if (htmlHandle != IntPtr.Zero &&
                            SetClipboardData(htmlFormat, htmlHandle) != IntPtr.Zero)
                        {
                            htmlHandle = IntPtr.Zero;
                            wroteHtml = true;
                        }
                    }
                }
                finally
                {
                    if (textHandle != IntPtr.Zero) GlobalFree(textHandle);
                    if (htmlHandle != IntPtr.Zero) GlobalFree(htmlHandle);
                    CloseClipboard();
                }

                if (wroteText || wroteHtml) return true;
                Thread.Sleep(RetryBackoffs[i]);
            }

            // 托管兜底：整体写一个 DataObject，避免只写成功一半
            try
            {
                if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
                {
                    return Application.Current.Dispatcher.Invoke(() => SetTableManagedFallback(tsv, html));
                }
                return SetTableManagedFallback(tsv, html);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 构造 CF_HTML 片段。偏移量按 UTF-8 字节计算，头部字段必须固定 10 位。
        /// 传入的 <paramref name="fragment"/> 应是表格片段（如 &lt;table&gt;…&lt;/table&gt;），不要整份 HTML 文档。
        /// </summary>
        internal static string BuildCfHtml(string fragment)
        {
            fragment ??= string.Empty;
            const string prefix = "<html><body>\r\n<!--StartFragment-->";
            const string suffix = "<!--EndFragment-->\r\n</body></html>";
            const string headerFormat =
                "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";

            string zeroHeader = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                headerFormat, 0, 0, 0, 0);
            int headerLength = System.Text.Encoding.UTF8.GetByteCount(zeroHeader);

            int startHtml = headerLength;
            int startFragment = startHtml + System.Text.Encoding.UTF8.GetByteCount(prefix);
            int endFragment = startFragment + System.Text.Encoding.UTF8.GetByteCount(fragment);
            int endHtml = endFragment + System.Text.Encoding.UTF8.GetByteCount(suffix);

            string header = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                headerFormat, startHtml, endHtml, startFragment, endFragment);

            return header + prefix + fragment + suffix;
        }

        private static IntPtr AllocGlobal(byte[] bytes)
        {
            UIntPtr size = new UIntPtr((uint)bytes.Length);
            IntPtr handle = GlobalAlloc(GMEM_MOVEABLE, size);
            if (handle == IntPtr.Zero) return IntPtr.Zero;

            IntPtr target = GlobalLock(handle);
            if (target == IntPtr.Zero)
            {
                GlobalFree(handle);
                return IntPtr.Zero;
            }

            try
            {
                Marshal.Copy(bytes, 0, target, bytes.Length);
            }
            finally
            {
                GlobalUnlock(handle);
            }
            return handle;
        }

        private static bool SetTableManagedFallback(string tsv, string? html)
        {
            try
            {
                var data = new DataObject();
                if (!string.IsNullOrEmpty(tsv)) data.SetData(DataFormats.UnicodeText, tsv);
                if (!string.IsNullOrEmpty(html)) data.SetData(DataFormats.Html, BuildCfHtml(html));
                Clipboard.SetDataObject(data, false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 托管兜底单次写入（不使用 copy=true 强制 OleFlushClipboard，避免争夺死锁）
        /// </summary>
        private static bool SetTextManagedFallback(string text)
        {
            try
            {
                // copy=false 仅注册数据对象，不触发耗时的 OleFlushClipboard
                Clipboard.SetDataObject(text, false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
