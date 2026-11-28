using System;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>插件可订阅的宿主事件类型。新增事件是向后兼容的（旧插件不认识的枚举值直接忽略即可）。</summary>
public enum PluginEventKind
{
    AppStarted,
    CaptureStarted,
    CaptureCompleted,
    OcrCompleted,
    TextCopied,
    ResultWindowOpened,
    SettingsSaved
}

/// <summary>宿主事件快照（不可变，可安全跨线程）。</summary>
public sealed class PluginEvent
{
    public PluginEventKind Kind { get; init; }
    public DateTimeOffset AtUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>OCR/复制事件携带的文本（其他事件为 null）。</summary>
    public string? Text { get; init; }

    /// <summary>来源（single / multi / clipboard / refined / settings …）。</summary>
    public string? Source { get; init; }

    /// <summary>多选区数量等附加信息。</summary>
    public int? Count { get; init; }
}

/// <summary>
/// 事件订阅扩展点：插件可以监听生命周期/识别/复制等事件，做自动化、统计、联动。
/// 宿主逐个调用，单个插件 1 秒超时；抛异常只隔离该插件。
///
/// 线程：在后台线程调用，不要在实现里直接操作 UI；用 <see cref="IHostServices.RunOnUiThread"/>。
/// </summary>
public interface IPluginEventSink
{
    Task OnPluginEventAsync(PluginEvent pluginEvent);
}
