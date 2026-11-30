using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>
    /// 绑定到单个插件的宿主能力总线：先检查 manifest 权限，再转发给 App 注入的实现。
    /// 未声明权限时抛 UnauthorizedAccessException（插件可捕获并提示用户）。
    /// </summary>
    internal sealed class PluginHostCommands : IHostCommands, IHostTableCommands
    {
        private readonly string _pluginId;
        private readonly IReadOnlyList<string> _permissions;

        public PluginHostCommands(string pluginId, IReadOnlyList<string>? permissions)
        {
            _pluginId = pluginId;
            _permissions = permissions ?? Array.Empty<string>();
        }

        private static IHostCommands Dispatcher =>
            HostCommandRouting.Current ?? throw new InvalidOperationException("Host commands are not available.");

        private static IHostTableCommands DispatcherTables =>
            HostCommandRouting.Tables ?? throw new InvalidOperationException("Host table commands are not available.");

        private void Require(string permission)
        {
            if (!_permissions.Any(p => string.Equals(p, permission, StringComparison.OrdinalIgnoreCase)))
            {
                throw new UnauthorizedAccessException(
                    $"Plugin '{_pluginId}' must declare the '{permission}' permission in plugin.json.");
            }
        }

        public Task<CaptureResult> CaptureAsync(CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Capture);
            Require(PluginPermissions.Screenshot);
            return Dispatcher.CaptureAsync(cancellationToken);
        }

        public Task<TableCaptureResult> CaptureTableAsync(CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Capture);
            Require(PluginPermissions.Screenshot);
            return DispatcherTables.CaptureTableAsync(cancellationToken);
        }

        public Task<OcrBlockResult> RecognizeBlocksAsync(byte[] pngImage, CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Ocr);
            return DispatcherTables.RecognizeBlocksAsync(pngImage, cancellationToken);
        }

        public Task<bool> SetClipboardTableAsync(string tsv, string? html, CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Clipboard);
            return DispatcherTables.SetClipboardTableAsync(tsv, html, cancellationToken);
        }

        public Task<string> RecognizeAsync(byte[] pngImage, CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Ocr);
            return Dispatcher.RecognizeAsync(pngImage, cancellationToken);
        }

        public Task ShowResultAsync(string text)
        {
            Require(PluginPermissions.Ui);
            return Dispatcher.ShowResultAsync(text);
        }

        public Task OpenSettingsAsync(string tab = "general")
        {
            Require(PluginPermissions.Ui);
            return Dispatcher.OpenSettingsAsync(tab);
        }

        public Task<bool> OpenSearchAsync(string query)
        {
            Require(PluginPermissions.Search);
            return Dispatcher.OpenSearchAsync(query);
        }

        public Task<IReadOnlyList<string>> GetStagedTextsAsync()
        {
            Require(PluginPermissions.Capture);
            return Dispatcher.GetStagedTextsAsync();
        }

        public Task<string?> GetClipboardTextAsync()
        {
            Require(PluginPermissions.Clipboard);
            return Dispatcher.GetClipboardTextAsync();
        }

        public Task<bool> SetClipboardTextAsync(string text)
        {
            Require(PluginPermissions.Clipboard);
            return Dispatcher.SetClipboardTextAsync(text);
        }

        public Task ShowNotificationAsync(string title, string message)
        {
            Require(PluginPermissions.Notifications);
            return Dispatcher.ShowNotificationAsync(title, message);
        }
    }
}
