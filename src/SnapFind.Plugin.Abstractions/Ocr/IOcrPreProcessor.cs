using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>前置图像识别处理结果。</summary>
public sealed class OcrPreProcessResult
{
    /// <summary>
    /// true 表示已完整处理本次截图，宿主直接采用 Text 并跳过后续 RapidOCR / PaddleOCR；
    /// false 表示继续执行常规 OCR，若 PrefixText 非空则在 OCR 结果前自动拼接。
    /// </summary>
    public bool Handled { get; init; }

    /// <summary>短路返回时的最终文本（Handled = true 时生效）。</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>混排模式下的前置拼接文本（Handled = false 时生效）。</summary>
    public string? PrefixText { get; init; }

    /// <summary>可选的结构化文本块坐标。</summary>
    public IReadOnlyList<OcrTextBlock> Blocks { get; init; } = Array.Empty<OcrTextBlock>();
}

/// <summary>
/// 图像前置识别扩展点（如二维码/条形码、公式等）。
/// 隐私约束：实现此能力的插件必须在 plugin.json 的 permissions 中声明 "screenshot"。
/// </summary>
public interface IOcrPreProcessor
{
    string Id { get; }
    string DisplayName { get; }
    int Priority => 100;
    bool IsEnabled => true;
    Task<OcrPreProcessResult?> TryProcessAsync(OcrEngineRequest request);
}

public interface IOcrPreProcessorProvider
{
    IEnumerable<IOcrPreProcessor> GetOcrPreProcessors();
}
