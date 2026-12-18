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

        /// <summary>
        /// 引擎当前实际使用的模型档位（运行时唯一读这个字段）。
        /// 由 UI 在保存时从 <see cref="RapidModel"/> / <see cref="PaddleModel"/> 同步过来，
        /// 因此引擎层代码不需要知道“每个引擎各记一个档位”这回事。
        /// </summary>
        public string OcrModel { get; set; } = "PP-OCRv6_tiny";

        /// <summary>RapidOCR 记住的档位（设置页切换引擎时互不影响）。空 = 未迁移，取 OcrModel。</summary>
        public string RapidModel { get; set; } = "";

        /// <summary>PaddleOCR 记住的档位（设置页切换引擎时互不影响）。空 = 未迁移，取 OcrModel。</summary>
        public string PaddleModel { get; set; } = "";

    /// <summary>
    /// 把 OCR 推理放到子进程：主进程只留 WPF 基线（约 45–58 MB），
    /// 推理峰值（引擎 + 激活张量 + 位图副本）转移到独立进程。
    /// 子进程失败时自动回落进程内，不影响截图。
    ///
    /// 默认关闭：实测子进程本身（WPF 子进程 + 引擎）峰值 240 MB 级，
    /// 主进程数字是小了，但整机内存反而是变大的。需要“主进程看起来必须小”时再打开。
    /// </summary>
    public bool OcrWorkerEnabled { get; set; } = false;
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
        public string TrayClickAction { get; set; } = "none";
        public string TrayDoubleClickAction { get; set; } = "screenshot";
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
        /// 更新源：auto（默认，GitHub 优先，访问慢时回退加速源）/ official（仅 GitHub）/ mirror（镜像优先）。
        /// 不进行基于 IP 的地区探测；LastGoodUpdateSource 只记录上次成功的源名。
        /// </summary>
        public string UpdateDownloadSource { get; set; } = "auto";

        /// <summary>上次成功获取发布信息的源名：github / gitee / mirror；空 = 无记忆。</summary>
        public string LastGoodUpdateSource { get; set; } = "";

        public List<string> DisabledPlugins { get; set; } = new List<string>();
    }
}
