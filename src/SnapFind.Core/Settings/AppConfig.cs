using System.Collections.Generic;

namespace SnapFind
{
    /// <summary>用户配置模型（config.json 的结构）。新增字段一律给默认值，保证旧配置可读。</summary>
    public class AppConfig
    {
        public string SearchEngineUrl { get; set; } = "https://www.google.com/search?q=";
        public string HotkeyModifiers { get; set; } = "Control,Alt"; // Comma-separated modifiers
        public string HotkeyKey { get; set; } = "S";                // Main key
        public bool StartWithWindows { get; set; } = false;
        public string OcrModel { get; set; } = "PP-OCRv6_small";
        public string OcrEngine { get; set; } = "RapidOCR";

        /// <summary>
        /// 启动时是否预热 OCR 引擎。默认 false：托盘常驻时不要把 onnxruntime + 模型拉起来，
        /// 第一次截图时按需加载（多几百毫秒），换取常驻内存显著下降。
        /// </summary>
        public bool PreloadOcrOnStartup { get; set; } = false;
        public string PaddleDownloadSource { get; set; } = "auto";
        // 语系模型存储根目录；空 = 自动（程序目录可写则用程序目录，否则回退 %LOCALAPPDATA%\SnapFind\model-packs）。
        public string ModelPackStorageRoot { get; set; } = "";
        public string IgnoredVersion { get; set; } = "";
        public string ControlPanelHotkeyModifiers { get; set; } = "Control,Alt";
        public string ControlPanelHotkeyKey { get; set; } = "C";
        public bool AutoCopyToClipboard { get; set; } = false;
        public bool DoNotOpenEditWindow { get; set; } = false;
        public string Language { get; set; } = "zh-CN";
        public bool MultiRegionSelection { get; set; } = false;
        public int ResultFontSize { get; set; } = 15;
        public bool ModelMigratedToV6Small { get; set; } = true;

        /// <summary>
        /// 旧「Paddle 版」升级迁移标记：引擎已因旧运行库不兼容临时回落 RapidOCR，
        /// 但用户原本的偏好是 PaddleOCR。为 true 时启动会一次性询问是否重新下载运行库，
        /// 下载成功后自动恢复 PaddleOCR（见 LegacyOcrMigration）。
        /// </summary>
        public bool PaddleRestorePending { get; set; }
        public bool EnableTranslation { get; set; } = false;
        public bool AutoTranslateOcrResult { get; set; } = false;
        public bool CheckUpdateOnStartup { get; set; } = true;
        public string DefaultTargetLanguage { get; set; } = "zh-CN";
        public string TranslateHotkeyModifiers { get; set; } = "Control,Alt";
        public string TranslateHotkeyKey { get; set; } = "T";

        /// <summary>
        /// 宿主侧持久化的插件热键手势表：key = "pluginId|hotkeyId"，value = 规范手势串（如 Control,Alt,Shift,Y）。
        /// 同一插件声明的多条热键各自独立存一条，改一条不会覆盖另一条。
        /// </summary>
        public Dictionary<string, string> PluginHotkeyGestures { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 更新包下载源：auto（默认，官方优先，超时自动切镜像）/ official（仅官方）/ mirror（镜像优先）。
        /// 更新信息只从 GitHub 获取；不记录任何地区信息。
        /// </summary>
        public string UpdateDownloadSource { get; set; } = "auto";

        public List<string> DisabledPlugins { get; set; } = new List<string>();
    }
}
