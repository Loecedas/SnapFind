using System;

namespace SnapFind
{
    /// <summary>
    /// 宿主动作接口：UI 需要“重新注册热键 / 刷新托盘”时通过它调用 App，
    /// 避免 Ui 程序集反向引用 App。
    /// </summary>
    public interface IHostActions
    {
        void ReRegisterHotkey();
        void ReRegisterPluginHotkeys();

        /// <summary>
        /// 仅重绑已注册的热键槽位（按持久化配置重新挂 Win32 全局热键），
        /// 不重跑插件 Activate/Initialize，也不触发任何插件 UI 副作用。
        /// 保存插件热键后只走这条路径。
        /// </summary>
        void ReRegisterHotkeysOnly();

        void UpdateTrayMenuLanguage();
    }

    /// <summary>由 App 在启动时注入的实现。</summary>
    public static class HostActions
    {
        public static IHostActions? Current;
    }

    /// <summary>
    /// 运行时状态提供者：App 注入，设置页/诊断读取。
    /// 这样 Ui 不需要知道 App 类型，也不产生循环引用。
    /// </summary>
    public static class RuntimeStatus
    {
        public static Func<HotkeyRegistrationResult>? HotkeyRegistrationProvider;
        public static Func<string>? HotkeyDiagnosticsProvider;
        public static Func<string>? CaptureDiagnosticsProvider;
        public static Func<StagedSnippetsState>? StagedStateProvider;
        public static Func<bool>? TranslationHotkeyProvider;

        public static HotkeyRegistrationResult HotkeyRegistration =>
            HotkeyRegistrationProvider?.Invoke() ?? HotkeyRegistrationResult.None;

        public static string HotkeyDiagnostics =>
            HotkeyDiagnosticsProvider?.Invoke() ?? "Hotkeys=n/a";

        public static string CaptureDiagnostics =>
            CaptureDiagnosticsProvider?.Invoke() ?? "CaptureSession=n/a";

        public static StagedSnippetsState StagedState =>
            StagedStateProvider?.Invoke() ?? StagedSnippetsState.Empty;

        /// <summary>翻译插件热键是否注册成功（独立于核心热键）。</summary>
        public static bool TranslationHotkeyRegistered =>
            TranslationHotkeyProvider?.Invoke() ?? false;
    }
}
