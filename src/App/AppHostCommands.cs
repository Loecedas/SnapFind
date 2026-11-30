using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>App 侧的宿主能力总线实现：把插件调用转成 SnapFind 已有功能。</summary>
    internal sealed class AppHostCommands : IHostCommands, IHostTableCommands
    {
        private readonly App _app;

        public AppHostCommands(App app)
        {
            _app = app;
        }

        public Task<CaptureResult> CaptureAsync(CancellationToken cancellationToken = default)
        {
            return _app.CaptureForPluginAsync(cancellationToken);
        }

        public Task<TableCaptureResult> CaptureTableAsync(CancellationToken cancellationToken = default)
        {
            return _app.CaptureForPluginTableAsync(cancellationToken);
        }

        public async Task<OcrBlockResult> RecognizeBlocksAsync(byte[] pngImage, CancellationToken cancellationToken = default)
        {
            if (pngImage == null || pngImage.Length == 0) return new OcrBlockResult();

            try
            {
                using var stream = new MemoryStream(pngImage);
                using var bitmap = new Bitmap(stream);
                OcrRecognition recognition = await OcrHelper
                    .RecognizeWithBlocksAsync(bitmap, forceBuiltIn: true)
                    .ConfigureAwait(false);

                return new OcrBlockResult
                {
                    Text = recognition.Text,
                    Blocks = App.ToContractBlocks(recognition.Blocks),
                    BlocksAvailable = recognition.BlocksAvailable
                };
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Plugin", "RecognizeBlocksAsync failed", ex); } catch { }
                return new OcrBlockResult();
            }
        }

        public Task<bool> SetClipboardTableAsync(string tsv, string? html, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ClipboardHelper.SetTable(tsv, html));
        }

        public async Task<string> RecognizeAsync(byte[] pngImage, CancellationToken cancellationToken = default)
        {
            if (pngImage == null || pngImage.Length == 0) return string.Empty;

            using var stream = new MemoryStream(pngImage);
            using var bitmap = new Bitmap(stream);
            return await OcrHelper.RecognizeTextAsync(bitmap).ConfigureAwait(false);
        }

        public Task ShowResultAsync(string text)
        {
            _app.Dispatcher.Invoke(() =>
            {
                var window = new ResultWindow(text ?? "", Rect.Empty);
                window.Show();
                window.Activate();
            });
            return Task.CompletedTask;
        }

        public Task OpenSettingsAsync(string tab = "general")
        {
            _app.Dispatcher.Invoke(() => _app.OpenSettings(tab));
            return Task.CompletedTask;
        }

        public Task<bool> OpenSearchAsync(string query)
        {
            string clean = (query ?? "").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");
            string url = ConfigManager.Current.SearchEngineUrl + Uri.EscapeDataString(clean);
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        public Task<IReadOnlyList<string>> GetStagedTextsAsync()
        {
            return _app.Dispatcher.InvokeAsync(() => _app.GetStagedTextsAsync()).Task.Unwrap();
        }

        public Task<string?> GetClipboardTextAsync()
        {
            return Task.FromResult(ClipboardHelper.GetText());
        }

        public Task<bool> SetClipboardTextAsync(string text)
        {
            return Task.FromResult(ClipboardHelper.SetText(text));
        }

        public Task ShowNotificationAsync(string title, string message)
        {
            AppNotifications.Show(title, message);
            return Task.CompletedTask;
        }
    }
}
