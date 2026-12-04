using System;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind
{
    /// <summary>
    /// 宿主侧插件 OCR 路由接口。Ocr 层只依赖这个接口（Infrastructure），
    /// 不直接引用 Plugins 程序集，避免分层反转。
    /// </summary>
    public interface IPluginOcrDispatcher
    {
        bool CanHandle(string engineTag);
        Task<(string Text, string Error)> RecognizeAsync(string engineTag, byte[] pngImage, CancellationToken cancellationToken);
        bool HasPreProcessors() => false;
        Task<(bool Handled, string Text, string? PrefixText)> TryPreProcessAsync(byte[] pngImage, CancellationToken cancellationToken)
            => Task.FromResult<(bool, string, string?)>((false, string.Empty, null));
    }

    /// <summary>由 Plugins 在初始化时注入。</summary>
    public static class PluginOcrRouting
    {
        public static IPluginOcrDispatcher? Current;
    }
}
