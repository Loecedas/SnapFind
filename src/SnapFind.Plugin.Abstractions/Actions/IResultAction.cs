using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 结果窗口动作扩展点：在 OCR 结果窗口里增加一个按钮/菜单项。
/// 这是最通用的“对识别结果做点什么”的能力：发送到外部服务、写文件、格式转换、
/// 调用脚本、二次 OCR、翻译……宿主不限定具体用途。
///
/// 线程：在 UI 线程调用；耗时工作请 await 异步进行，不要阻塞。
/// </summary>
public interface IResultAction
{
    string Id { get; }

    /// <summary>按钮/菜单文案（建议 ≤ 6 个汉字或 12 个英文字符）。</summary>
    string DisplayName { get; }

    string? Tooltip => null;

    /// <summary>是否直接显示为按钮；false 会收进「插件」菜单（默认 false，避免工具栏被插件塞满）。</summary>
    bool IsPrimary => false;

    bool IsEnabled => true;

    /// <summary>返回 false 表示失败（宿主会提示，不影响窗口）。</summary>
    Task<bool> ExecuteAsync(ResultActionContext context);
}

/// <summary>一个插件可以提供多个结果动作。</summary>
public interface IResultActionProvider
{
    IEnumerable<IResultAction> GetResultActions();
}

/// <summary>结果动作上下文：当前文本、原始分块、来源。</summary>
public sealed class ResultActionContext
{
    public string Text { get; init; } = "";

    /// <summary>多选区时的分块文本（单选区时只有一个元素；没有则为空数组）。</summary>
    public IReadOnlyList<string> Blocks { get; init; } = Array.Empty<string>();

    /// <summary>来源：single / multi / refined。</summary>
    public string Source { get; init; } = "single";

    /// <summary>可用于弹窗的宿主窗口（可为 null）。</summary>
    public Window? Owner { get; init; }
}
