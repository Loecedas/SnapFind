using SnapFind.Core.Services;

namespace SnapFind
{
    public partial class SettingsWindow
    {
        /// <summary>
        /// 剪贴板服务。默认委托 ClipboardHelper（行为与原来完全一致）；
        /// 组合根（App）会在创建窗口后注入共享实现，便于后续替换与测试。
        /// </summary>
        public IClipboardService ClipboardService { get; set; } = new SnapFind.ClipboardService();
    }
}
