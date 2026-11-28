using System;
using System.Collections.Generic;

namespace SnapFind.Plugin.Abstractions;

/// <summary>plugin.json 里的一个热键声明。</summary>
public sealed class PluginHotkeyDeclaration
{
    /// <summary>插件内唯一 id（重绑时用它定位）。</summary>
    public string Id { get; set; } = "";

    /// <summary>默认手势，如 "Control,Shift+Y"。</summary>
    public string Default { get; set; } = "";

    public string? Description { get; set; }
    public string? DescriptionEn { get; set; }
}

/// <summary>插件当前生效的一个热键（用于设置页展示/诊断）。</summary>
public sealed class PluginHotkeyBinding
{
    public string Id { get; init; } = "";
    public string Gesture { get; init; } = "";
    public string? Description { get; init; }
    public bool IsRegistered { get; init; }
}

/// <summary>
/// 一个已注册热键的句柄：支持重绑与释放。
/// 由 <see cref="IHostServices.RegisterHotkeyEx"/> 返回。
/// </summary>
public interface IHotkeyHandle : IDisposable
{
    string Id { get; }
    string Gesture { get; }
    bool IsRegistered { get; }

    /// <summary>重绑到新手势；失败时保留原手势并返回 false。</summary>
    bool TryRebind(string gesture);
}
