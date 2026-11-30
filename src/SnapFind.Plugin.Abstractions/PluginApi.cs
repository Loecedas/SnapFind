namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 宿主实现的插件 API 版本。
/// 兼容策略：只增不改——新增能力 = 新接口；已有接口成员不删除、不改签名。
/// </summary>
public static class PluginApi
{
    /// <summary>当前宿主实现的插件 API 版本。旧插件（ApiVersion=1）仍可加载。</summary>
    public const int Current = 3;
}
