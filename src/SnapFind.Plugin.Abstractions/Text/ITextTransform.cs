using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// OCR 文本后处理扩展点。宿主在“识别完成”后按 <see cref="Order"/> 依次调用，
/// 每次输入是上一次的输出；抛异常或超时会被隔离（保留原文并记录故障）。
///
/// 线程：在后台线程执行，禁止直接触碰 UI；需要 UI 时用 <see cref="IHostServices.RunOnUiThread"/>。
/// </summary>
public interface ITextTransform
{
    /// <summary>插件内唯一标识（用于诊断与去重）。</summary>
    string Id { get; }

    /// <summary>人类可读名称（权限/诊断/设置页展示）。</summary>
    string DisplayName { get; }

    /// <summary>执行顺序，越小越先执行。默认 100。</summary>
    int Order => 100;

    /// <summary>是否启用（插件可按自身配置返回 false）。默认启用。</summary>
    bool IsEnabled => true;

    /// <summary>返回处理后的文本；返回 null 视为“不修改”。</summary>
    Task<string> TransformAsync(string text, TextTransformContext context);
}

/// <summary>一个插件可以提供多个文本变换。</summary>
public interface ITextTransformProvider
{
    IEnumerable<ITextTransform> GetTextTransforms();
}

/// <summary>文本变换的执行上下文。</summary>
public sealed class TextTransformContext
{
    /// <summary>来源：single（单次截图）、multi（多选区）、clipboard（暂存复制）、refined（后台精修）。</summary>
    public string Source { get; init; } = "single";

    /// <summary>可选语言提示（当前通常为空）。</summary>
    public string? Language { get; init; }

    /// <summary>宿主取消信号（超时会触发）。插件应尽量响应。</summary>
    public CancellationToken CancellationToken { get; init; }
}
