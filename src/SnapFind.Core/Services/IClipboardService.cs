namespace SnapFind.Core.Services;

/// <summary>剪贴板服务抽象。UI 应依赖此接口；默认实现见 SnapFind.Platform.ClipboardService。</summary>
public interface IClipboardService
{
    string? GetText();
    bool SetText(string text);
    bool Clear();
}
