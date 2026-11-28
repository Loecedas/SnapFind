namespace SnapFind
{
    /// <summary>
    /// 一次热键注册的结果：记录每个热键是否注册成功，以及本次是否请求注册。
    /// 未请求（用户禁用 / 插件未启用）不算失败。
    /// </summary>
    public readonly record struct HotkeyRegistrationResult(
        bool Screenshot,
        bool ControlPanel,
        bool TranslateRequested,
        bool Translate,
        bool ScreenshotRequested = true,
        bool ControlPanelRequested = true)
    {
        public static HotkeyRegistrationResult None => new(false, false, false, false);

        public bool ScreenshotSatisfied => !ScreenshotRequested || Screenshot;

        public bool ControlPanelSatisfied => !ControlPanelRequested || ControlPanel;

        public bool CoreRegistered => ScreenshotSatisfied && ControlPanelSatisfied;

        public bool TranslateRegistered => !TranslateRequested || Translate;

        public bool AllRegistered => CoreRegistered && TranslateRegistered;

        public string Describe()
        {
            string screenshot = ScreenshotRequested ? Screenshot.ToString() : "n/a";
            string controlPanel = ControlPanelRequested ? ControlPanel.ToString() : "n/a";
            string translate = TranslateRequested ? Translate.ToString() : "n/a";
            return $"screenshot={screenshot} controlPanel={controlPanel} translate={translate}";
        }
    }
}
