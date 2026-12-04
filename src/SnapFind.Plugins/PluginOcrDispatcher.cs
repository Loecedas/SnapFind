using System;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    /// <summary>
    /// 把 Ocr 层的插件引擎标签（plugin:pluginId:providerId）路由到 PluginManager。
    /// 由 PluginManager 在启动/导入插件时注入到 PluginOcrRouting。
    /// </summary>
    public sealed class PluginOcrDispatcher : IPluginOcrDispatcher
    {
        public bool CanHandle(string engineTag)
        {
            return !string.IsNullOrWhiteSpace(engineTag) &&
                   engineTag.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<(string Text, string Error)> RecognizeAsync(
            string engineTag,
            byte[] pngImage,
            CancellationToken cancellationToken)
        {
            string[] parts = engineTag.Split(':');
            if (parts.Length != 3)
            {
                return ("", "Invalid plugin OCR engine tag.");
            }

            return await PluginManager
                .ExecuteOcrAsync(parts[1], parts[2], pngImage, cancellationToken)
                .ConfigureAwait(false);
        }

        public bool HasPreProcessors() => PluginManager.GetOcrPreProcessors().Count > 0;

        public Task<(bool Handled, string Text, string? PrefixText)> TryPreProcessAsync(
            byte[] pngImage,
            CancellationToken cancellationToken)
        {
            return PluginManager.TryPreProcessOcrAsync(pngImage, cancellationToken);
        }
    }
}
