using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 全局命令扩展点：出现在托盘菜单的「插件」子菜单里。
/// 线程：在 UI 线程调用；长任务请自行 await/异步。
/// </summary>
public interface IPluginCommand
{
    string Id { get; }
    string DisplayName { get; }
    string? Description => null;
    bool IsEnabled => true;
    Task ExecuteAsync(PluginCommandContext context);
}

/// <summary>一个插件可以提供多个命令。</summary>
public interface IPluginCommandProvider
{
    IEnumerable<IPluginCommand> GetCommands();
}

/// <summary>命令执行上下文（当前没有选中文本时 <see cref="SelectedText"/> 为 null）。</summary>
public sealed class PluginCommandContext
{
    public string? SelectedText { get; init; }
    public Window? Owner { get; init; }
}
