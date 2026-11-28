using SnapFind.Core.Services;

namespace SnapFind
{
    /// <summary>IClipboardService 的默认实现：委托现有 ClipboardHelper，零行为变化。</summary>
    public sealed class ClipboardService : IClipboardService
    {
        public string? GetText() => ClipboardHelper.GetText();
        public bool SetText(string text) => ClipboardHelper.SetText(text);
        public bool Clear() => ClipboardHelper.Clear();
    }
}
