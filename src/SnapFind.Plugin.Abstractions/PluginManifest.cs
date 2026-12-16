using System.Collections.Generic;

namespace SnapFind.Plugin.Abstractions;

/// <summary>plugin.json 的反序列化模型。新增字段一律可选，保证旧清单继续可用。</summary>
public sealed class PluginManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? NameEn { get; set; }
    public string Version { get; set; } = "1.0.0";
    public string? Description { get; set; }
    public string? DescriptionEn { get; set; }

    /// <summary>
    /// 插件卡片图标（可选）：支持宿主内置 <c>Geo*</c> 资源键名（如 <c>GeoLanguages</c>），
    /// 或 Lucide 24x24 规范的 SVG Path Data 字符串；缺省或解析失败时回退默认图标。
    /// </summary>
    public string? Icon { get; set; }

    public string Author { get; set; } = "Third Party";
    public int ApiVersion { get; set; } = 1;
    public string Entry { get; set; } = "";
    public string? EntryType { get; set; }
    public string? Sha256 { get; set; }
    public bool HasHotkey { get; set; }

    /// <summary>
    /// 热键行是否交给插件自己的设置弹窗管理（插件卡片只显示一行摘要）。
    /// 适合热键较多、或卡片已经很挤的插件。
    /// </summary>
    public bool HotkeysInSettings { get; set; }
    public string? DefaultHotkey { get; set; }

    /// <summary>多热键声明（API v2）。为空时兼容旧的 HasHotkey/DefaultHotkey。</summary>
    public List<PluginHotkeyDeclaration> Hotkeys { get; set; } = new();

    /// <summary>要求的最低宿主版本（如 "2.9.0"）；低于该版本时拒绝加载并给出原因。</summary>
    public string? MinAppVersion { get; set; }

    /// <summary>声明式权限（hotkey / clipboard / config / notifications / network），用于导入前展示与诊断。</summary>
    public List<string> Permissions { get; set; } = new();

    public List<string> Features { get; set; } = new();
    public List<string> FeaturesEn { get; set; } = new();

    /// <summary>
    /// 声明式设置项（宿主统一外壳渲染）。为空时沿用旧行为：
    /// 插件可以用 <see cref="IUiContribution.CreateSettingsSection"/> / <c>ShowSettingsDialog</c> 自绘。
    /// </summary>
    public List<PluginSettingDescriptor> Settings { get; set; } = new();
}
