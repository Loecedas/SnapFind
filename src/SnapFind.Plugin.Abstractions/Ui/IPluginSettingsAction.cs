namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 设置页里的「动作按钮」回调（schema 中 <c>type: "action"</c>）。
///
/// 宿主只在插件实现了本接口时才渲染 action 行；按钮点击后按
/// <see cref="PluginSettingDescriptor.ActionId"/> 回调插件，
/// 具体做什么（测试连接、清空缓存等）完全由插件决定。
/// </summary>
public interface IPluginSettingsAction
{
    /// <summary>设置页里 type=action 的按钮被点击时调用。</summary>
    void ExecuteSettingsAction(string actionId);
}
