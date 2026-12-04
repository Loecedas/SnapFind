namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 宿主实现的插件 API 版本。
/// 兼容策略：只增不改——新增能力 = 新接口；已有接口成员不删除、不改签名。
/// </summary>
public static class PluginApi
{
    /// <summary>当前宿主实现的插件 API 版本。旧插件（ApiVersion=1）仍可加载。</summary>
    /// <remarks>
    /// v3：表格能力总线 <c>IHostTableCommands</c>。
    /// v4：截图前置识别 <c>IOcrPreProcessor</c>（需声明 screenshot 权限，与引擎选择无关）。
    /// 声明 apiVersion=4 的插件在旧宿主上会被直接拒绝加载——这是有意的：
    /// 让它“导入成功但从不生效”比直接报不支持更难排查。
    /// </remarks>
    public const int Current = 4;
}
