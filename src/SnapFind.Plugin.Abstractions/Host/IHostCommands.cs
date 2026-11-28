using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>一次宿主截图 + 识别的结果。</summary>
public sealed class CaptureResult
{
    /// <summary>用户取消（Esc / 右键 / 关闭覆盖层）。</summary>
    public bool Canceled { get; init; }

    /// <summary>识别出的文本（取消时为空）。</summary>
    public string Text { get; init; } = "";

    /// <summary>原始截图 PNG（单选区时提供；多选区可能为 null）。</summary>
    public byte[]? PngImage { get; init; }
}

/// <summary>
/// 宿主能力总线：插件直接调用 SnapFind 已有的截图、OCR、结果窗口、设置页、搜索、暂存片段等能力，
/// 不需要自己重写一遍。
///
/// 权限：每个方法要求 manifest 声明对应权限，未声明会抛 UnauthorizedAccessException。
/// 线程：所有方法都可以从任意线程 await；宿主会自行切回 UI 线程。
/// </summary>
public interface IHostCommands
{
    /// <summary>唤起宿主截图（用户框选），返回识别文本与 PNG。需要 capture + screenshot 权限。</summary>
    Task<CaptureResult> CaptureAsync(CancellationToken cancellationToken = default);

    /// <summary>用当前 OCR 引擎识别一张 PNG。需要 ocr 权限。</summary>
    Task<string> RecognizeAsync(byte[] pngImage, CancellationToken cancellationToken = default);

    /// <summary>用宿主结果窗口展示文本。需要 ui 权限。</summary>
    Task ShowResultAsync(string text);

    /// <summary>打开设置页（tab：general/hotkeys/capture/ocr/plugins/about）。需要 ui 权限。</summary>
    Task OpenSettingsAsync(string tab = "general");

    /// <summary>用当前默认搜索引擎打开查询。需要 search 权限。</summary>
    Task<bool> OpenSearchAsync(string query);

    /// <summary>读取暂存抽屉里各片段的识别文本。需要 capture 权限。</summary>
    Task<IReadOnlyList<string>> GetStagedTextsAsync();

    /// <summary>读取系统剪贴板文本。需要 clipboard 权限。</summary>
    Task<string?> GetClipboardTextAsync();

    /// <summary>写入系统剪贴板。需要 clipboard 权限。</summary>
    Task<bool> SetClipboardTextAsync(string text);

    /// <summary>显示托盘通知。需要 notifications 权限。</summary>
    Task ShowNotificationAsync(string title, string message);
}
