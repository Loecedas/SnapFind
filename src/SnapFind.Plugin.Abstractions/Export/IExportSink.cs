using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 批量导出扩展点：把多段识别结果一次性交给插件（笔记应用、Webhook、CSV…）。
/// 与 <see cref="IResultAction"/> 的分工：单条结果用 IResultAction；多段/暂存抽屉用 IExportSink。
/// </summary>
public interface IExportSink
{
    string Id { get; }
    string DisplayName { get; }
    string? Description => null;
    bool IsEnabled => true;

    /// <summary>返回 false 表示导出失败（宿主会提示）。</summary>
    Task<bool> ExportAsync(IReadOnlyList<string> blocks, ExportContext context);
}

/// <summary>一个插件可以提供多个导出目标。</summary>
public interface IExportSinkProvider
{
    IEnumerable<IExportSink> GetExportSinks();
}

/// <summary>导出上下文。</summary>
public sealed class ExportContext
{
    /// <summary>来源：staged（暂存抽屉）/ result（结果窗口）。</summary>
    public string Source { get; init; } = "staged";

    /// <summary>可用于弹窗的宿主窗口。</summary>
    public Window? Owner { get; init; }
}
