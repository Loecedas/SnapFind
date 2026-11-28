using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 一次插件 OCR 请求。图片以 PNG 字节传入，插件自行解码；
/// 宿主不传 Bitmap，避免插件持有 GDI 句柄。
/// </summary>
public sealed class OcrEngineRequest
{
    public byte[] PngImage { get; init; } = Array.Empty<byte>();
    public string Language { get; init; } = "auto";
    public CancellationToken CancellationToken { get; init; }
}

/// <summary>识别出的文本块（坐标相对图片像素，可选）。</summary>
public sealed class OcrTextBlock
{
    public string Text { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public float Confidence { get; init; }
}

/// <summary>插件 OCR 结果。</summary>
public sealed class OcrEngineResult
{
    public string Text { get; init; } = "";
    public IReadOnlyList<OcrTextBlock> Blocks { get; init; } = Array.Empty<OcrTextBlock>();
}

/// <summary>
/// OCR 引擎扩展点。**隐私约束**：实现此能力的插件必须在 plugin.json 的 permissions 里
/// 声明 "screenshot"；宿主只会向声明过的插件暴露引擎。插件若联网上传截图，需自行在描述中说明。
///
/// 线程：宿主在后台线程调用，60 秒超时；请响应 CancellationToken。
/// </summary>
public interface IOcrEngineProvider
{
    string Id { get; }
    string DisplayName { get; }
    bool IsEnabled => true;
    Task<OcrEngineResult> RecognizeAsync(OcrEngineRequest request);
}

/// <summary>一个插件可以提供多个 OCR 引擎。</summary>
public interface IOcrEngineProviderProvider
{
    IEnumerable<IOcrEngineProvider> GetOcrEngineProviders();
}
