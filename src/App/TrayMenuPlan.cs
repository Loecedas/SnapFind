using System;
using System.Collections.Generic;
using System.Linq;

namespace SnapFind
{
    /// <summary>
    /// 托盘右键菜单里插件命令的结构：纯逻辑，不碰 Win32，便于单测。
    ///
    /// 规则：同一插件只有一条命令就直接作为根菜单项，多条则收进以插件名为标题的子菜单；
    /// 标签只用命令的 <see cref="SnapFind.Plugin.Abstractions.IPluginCommand.DisplayName"/>，
    /// 为空回退插件名，取标签抛异常的命令跳过（不能让一个坏插件毁掉整份菜单）。
    /// </summary>
    internal static class TrayMenuPlan
    {
        internal abstract record Item;

        /// <summary>直接挂在根菜单上的命令。</summary>
        internal sealed record Single(PluginManager.PluginCommandEntry Entry, string Label) : Item;

        /// <summary>以插件名为标题的子菜单。</summary>
        internal sealed record Group(string Title, IReadOnlyList<Single> Commands) : Item;

        internal static List<Item> Build(IEnumerable<PluginManager.PluginCommandEntry> commands)
        {
            var plan = new List<Item>();

            foreach (IGrouping<string, PluginManager.PluginCommandEntry> group in
                     commands.GroupBy(c => c.PluginId, StringComparer.OrdinalIgnoreCase))
            {
                var items = new List<Single>(group.Count());
                foreach (PluginManager.PluginCommandEntry entry in group)
                {
                    string? label = TryGetLabel(entry);
                    if (label != null) items.Add(new Single(entry, label));
                }

                if (items.Count == 0) continue;
                if (items.Count == 1) plan.Add(items[0]);
                else plan.Add(new Group(group.First().PluginName, items));
            }

            return plan;
        }

        /// <summary>取命令的显示名；插件代码抛异常时返回 null，由调用方跳过该命令。</summary>
        internal static string? TryGetLabel(PluginManager.PluginCommandEntry entry)
        {
            try
            {
                string label = entry.Command.DisplayName;
                return string.IsNullOrWhiteSpace(label) ? entry.PluginName : label;
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", "command label failed: " + ex.Message); } catch { }
                return null;
            }
        }
    }
}
