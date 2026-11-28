using System;

namespace SnapFind
{
    /// <summary>
    /// 托盘通知的抽象出口：插件/基础设施通过它发通知，App 在启动时注入真正的托盘实现。
    /// 这样 Plugins/Infrastructure 不需要反向引用 App。
    /// </summary>
    public static class AppNotifications
    {
        /// <summary>由 App 注入：参数为 (title, message)。</summary>
        public static Action<string, string>? Sink;

        public static void Show(string title, string message)
        {
            try { Sink?.Invoke(title ?? "", message ?? ""); } catch { }
        }
    }
}
