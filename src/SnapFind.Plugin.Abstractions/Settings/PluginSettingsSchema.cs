using System;
using System.Collections.Generic;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 一个插件声明的整套设置 schema。由 <see cref="PluginManifest.Settings"/> 包装而来，
/// 交给宿主的统一设置外壳渲染；插件本身仍然可以继续用 <c>CreateSettingsDialogContent</c> 自绘。
/// </summary>
public sealed class PluginSettingsSchema
{
    private List<PluginSettingDescriptor> _items = new();

    public PluginSettingsSchema()
    {
    }

    public PluginSettingsSchema(string pluginId, IEnumerable<PluginSettingDescriptor>? items)
    {
        PluginId = pluginId ?? "";
        if (items == null) return;

        foreach (PluginSettingDescriptor item in items)
        {
            if (item != null) Items.Add(item);
        }
    }

    /// <summary>所属插件 id（诊断与存储定位用）。</summary>
    public string PluginId { get; set; } = "";

    /// <summary>顶层设置项（group 内部还有 <see cref="PluginSettingDescriptor.Items"/>）。</summary>
    public List<PluginSettingDescriptor> Items
    {
        get => _items;
        set => _items = value == null ? new List<PluginSettingDescriptor>() : value;
    }

    /// <summary>是否没有任何设置项。</summary>
    public bool IsEmpty => _items.Count == 0;

    /// <summary>
    /// 从清单构造 schema；未声明设置时返回 null（宿主持有该返回值即可判断“要不要画设置页”）。
    /// </summary>
    public static PluginSettingsSchema? FromManifest(PluginManifest? manifest)
    {
        if (manifest?.Settings == null || manifest.Settings.Count == 0) return null;

        var schema = new PluginSettingsSchema(manifest.Id, manifest.Settings);
        return schema.IsEmpty ? null : schema;
    }

    /// <summary>
    /// 深度优先展开所有设置项（group 本身也会返回，便于渲染容器；子项紧跟其后）。
    /// 跳过 Key 为空的项——没有 Key 就没法存值/读值。
    /// </summary>
    public IEnumerable<PluginSettingDescriptor> EnumerateAll()
    {
        foreach (PluginSettingDescriptor item in Items)
        {
            foreach (PluginSettingDescriptor current in EnumerateOne(item))
            {
                yield return current;
            }
        }
    }

    /// <summary>按 Key 查找（递归 group，大小写不敏感）。</summary>
    public PluginSettingDescriptor? Find(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;

        foreach (PluginSettingDescriptor item in EnumerateAll())
        {
            if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)) return item;
        }

        return null;
    }

    private static IEnumerable<PluginSettingDescriptor> EnumerateOne(PluginSettingDescriptor? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Key)) yield break;

        yield return item;

        foreach (PluginSettingDescriptor child in item.Items)
        {
            foreach (PluginSettingDescriptor current in EnumerateOne(child))
            {
                yield return current;
            }
        }
    }
}
