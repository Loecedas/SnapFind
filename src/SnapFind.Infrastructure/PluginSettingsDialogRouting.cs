using System;

namespace SnapFind
{
    /// <summary>
    /// 宿主统一设置弹窗的出口（由 UI 注册，Plugins 调用）。
    ///
    /// 分层原因：<c>SnapFind.Ui</c> 引用 <c>SnapFind.Plugins</c>，反过来不行。
    /// <see cref="PluginManager.ShowPluginSettingsDialog"/> 需要在「插件自绘内容 / plugin.json schema」
    /// 有内容时优先打开统一外壳，因此把弹窗实现挂在 UI 程序集加载时注入的委托上，
    /// 与 <see cref="RuntimeStatus"/> 的 Provider 注入方式一致。
    /// 没有 UI（测试/无头调用）时保持 null，调用方回落到插件旧的 <c>ShowSettingsDialog</c>。
    /// </summary>
    public static class PluginSettingsDialogRouting
    {
        /// <summary>返回 true 表示统一弹窗已经接管；false 表示没有可展示的内容。</summary>
        public static Func<string, bool>? Show;
    }
}
