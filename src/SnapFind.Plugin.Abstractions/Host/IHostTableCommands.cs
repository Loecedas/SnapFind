using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>一次「表格截图 + 识别」的结果。取消时 <see cref="Canceled"/> 为 true，其余为空。</summary>
public sealed class TableCaptureResult
{
    /// <summary>用户取消（Esc / 右键 / 关闭覆盖层）。</summary>
    public bool Canceled { get; init; }

    /// <summary>识别出的原始文本，<b>不经过</b> ITextTransform；表格请以 <see cref="Blocks"/> 为准。</summary>
    public string Text { get; init; } = "";

    /// <summary>原始截图 PNG（仅单选区提供；多选区请读取 <see cref="Regions"/>）。</summary>
    public byte[]? PngImage { get; init; }

    /// <summary>
    /// 文本块坐标，单位是 <see cref="PngImage"/> 的像素，左上原点；
    /// 已按送引擎前的缩放比例映射回原图。多选区请读取 <see cref="Regions"/>。
    /// </summary>
    public IReadOnlyList<OcrTextBlock> Blocks { get; init; } = Array.Empty<OcrTextBlock>();

    /// <summary>
    /// 本次是否真的拿到了宿主内置引擎（RapidOCR / PaddleOCR）的块结果。
    /// 内置引擎不可用、初始化失败时为 false；空表格也可能是 true。
    /// </summary>
    public bool BlocksAvailable { get; init; }

    /// <summary>多选区表格截图时的各选区独立结果（按框选顺序）；单选区时为空。</summary>
    public IReadOnlyList<TableRegionResult> Regions { get; init; } = Array.Empty<TableRegionResult>();
}

/// <summary>多选区表格截图中的单个选区结果。</summary>
public sealed class TableRegionResult
{
    public string Text { get; init; } = "";
    public byte[]? PngImage { get; init; }
    public IReadOnlyList<OcrTextBlock> Blocks { get; init; } = Array.Empty<OcrTextBlock>();
    public bool BlocksAvailable { get; init; }
}

/// <summary>
/// 表格相关宿主能力（API v3）。
///
/// 与 <see cref="IHostCommands.CaptureAsync"/> 的区别：
/// <list type="bullet">
/// <item>强制走宿主内置 OCR（RapidOCR / PaddleOCR），不受「插件 OCR 引擎」配置影响，保证返回块坐标；</item>
/// <item>返回的 <see cref="TableCaptureResult.Text"/> 不经过 ITextTransform，避免文本与块坐标不一致。</item>
/// </list>
///
/// 线程：都可以从任意线程 await；宿主会自行切回 UI 线程。
/// 权限：<see cref="CaptureTableAsync"/> 需要 <c>capture</c> + <c>screenshot</c>；
/// <see cref="RecognizeBlocksAsync"/> 需要 <c>ocr</c>；<see cref="SetClipboardTableAsync"/> 需要 <c>clipboard</c>。
/// </summary>
public interface IHostTableCommands
{
    /// <summary>唤起宿主截图（用户框选一个表格），返回原始 PNG 与文本块坐标。</summary>
    Task<TableCaptureResult> CaptureTableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 识别插件自己提供的图片（剪贴板图片、文件、截图历史等），返回文本与块坐标。
    /// 强制走宿主内置 OCR；权限：<c>ocr</c>。
    /// </summary>
    Task<OcrBlockResult> RecognizeBlocksAsync(byte[] pngImage, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把表格写入剪贴板：<paramref name="tsv"/> 写 <c>CF_UNICODETEXT</c>，
    /// <paramref name="html"/> 不为 null 时同时写 <c>CF_HTML</c>（只传表格片段，不要整份文档）。
    /// <paramref name="html"/> 为 null = 无格式复制（粘 Excel/WPS 只填数据）。
    /// 复用宿主的 Win32 重试通道；权限：<c>clipboard</c>。
    /// </summary>
    Task<bool> SetClipboardTableAsync(string tsv, string? html, CancellationToken cancellationToken = default);
}

/// <summary>一次「PNG → 文本 + 块坐标」的识别结果。</summary>
public sealed class OcrBlockResult
{
    public string Text { get; init; } = "";

    /// <summary>坐标单位是传入 PNG 的像素，左上原点。</summary>
    public IReadOnlyList<OcrTextBlock> Blocks { get; init; } = Array.Empty<OcrTextBlock>();

    /// <summary>false 表示内置引擎不可用/初始化失败；空图片也可能是 true。</summary>
    public bool BlocksAvailable { get; init; }
}
