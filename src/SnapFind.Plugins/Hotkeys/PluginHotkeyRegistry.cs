using System;

namespace SnapFind
{
    /// <summary>
    /// 插件热键的宿主侧注册表：把插件热键挂到主窗口的 Win32 消息钩子上。
    /// App 在创建 <see cref="HotkeyHelper"/> 后调用 <see cref="Attach"/>；
    /// 未就绪时注册返回 false + 明确原因（插件据此提示用户，而不是假装成功）。
    /// </summary>
    public static class PluginHotkeyRegistry
    {
        private static readonly object Gate = new object();
        private static HotkeyHelper? _helper;

        /// <summary>插件热键或命令执行结束后的宿主钩子（用于触发平滑内存回收）。</summary>
        public static Action? OnExecuted { get; set; }

        public static void NotifyExecuted()
        {
            try { OnExecuted?.Invoke(); } catch { }
        }

        public static bool IsReady
        {
            get { lock (Gate) { return _helper != null; } }
        }

        public static void Attach(HotkeyHelper? helper)
        {
            lock (Gate) { _helper = helper; }
        }

        public static bool TryRegister(string gesture, Action callback, out int id, out string error)
        {
            id = 0;
            error = "";

            HotkeyHelper? helper;
            lock (Gate) { helper = _helper; }

            if (helper == null)
            {
                error = "Hotkey host is not ready yet; register after activation.";
                return false;
            }

            return helper.TryRegisterExtra(gesture, () =>
            {
                try { callback(); }
                finally { NotifyExecuted(); }
            }, out id, out error);
        }

        public static void Unregister(int id)
        {
            HotkeyHelper? helper;
            lock (Gate) { helper = _helper; }
            helper?.UnregisterExtra(id);
        }

        public static bool IsRegistered(int id)
        {
            HotkeyHelper? helper;
            lock (Gate) { helper = _helper; }
            return helper?.IsExtraRegistered(id) ?? false;
        }

        public static bool IsReservedByCore(string gesture)
        {
            HotkeyHelper? helper;
            lock (Gate) { helper = _helper; }
            return helper?.IsCoreGesture(gesture) ?? false;
        }
    }
}
