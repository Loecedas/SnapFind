using System;

namespace SnapFind;

/// <summary>
/// 全部界面文案的唯一来源。XAML 与代码后置不得再写第二份字符串表。
/// 约束：主消息尽量 ≤ 20 字、按钮 ≤ 6 字；只写可验证的事实，不用绝对化营销词。
/// </summary>
public static class Localization
{
    public static string CurrentLanguage => ConfigManager.Current.Language ?? "zh-CN";

    public static bool IsEnglish => string.Equals(CurrentLanguage, "en-US", StringComparison.OrdinalIgnoreCase);

    // ---------- 窗口与导航 ----------
    public static string WindowTitle => IsEnglish ? "SnapFind Settings" : "SnapFind 设置";
    public static string BtnMaximizeWindow => IsEnglish ? "Maximize" : "最大化";
    public static string BtnRestoreWindow => IsEnglish ? "Restore" : "还原";
    public static string AboutPluginPrivacyLead => IsEnglish ? "Models are downloaded only from manifest-declared URLs and enter the official folder after size and SHA256 verification; " : "模型只从清单声明的地址下载，校验大小与 SHA256 后才会进入正式目录；";
    public static string AboutPluginPrivacyTail => IsEnglish ? "core capture and OCR do not depend on any extension or external service." : "基础截图与 OCR 不依赖任何扩展插件或外部服务。";
    public static string TabGeneral => IsEnglish ? "General" : "通用";
    public static string TabUpdates => IsEnglish ? "Updates" : "更新";
    public static string TabPlugins => IsEnglish ? "Extensions" : "扩展插件";
    public static string TabCapture => IsEnglish ? "Capture & OCR" : "截图与识别";
    public static string TabHotkeys => IsEnglish ? "Hotkeys" : "快捷键";
    public static string TabOcr => IsEnglish ? "OCR & Language" : "OCR 与语言";
    public static string TabAbout => IsEnglish ? "About" : "关于";
    public static string TabSettings => TabGeneral;
    public static string TabGeneralNav => TabGeneral;
    public static string TabUpdatesNav => TabUpdates;
    public static string TabSettingsNav => TabAbout;
    public static string TabPluginsNav => IsEnglish ? "Extensions" : "扩展插件";
    public static string TabAboutNav => TabAbout;
    public static string TabHotkeysNav => TabHotkeys;
    public static string TabCaptureNav => TabCapture;
    public static string TabOcrNav => TabOcr;
    public static string LabelSearchEngineNav => IsEnglish ? "Search engine" : "搜索引擎";
    public static string LabelSearchEngine => LabelSearchEngineNav;
    public static string LabelLanguage => IsEnglish ? "Language" : "界面语言";
    public static string LabelOcrModel => IsEnglish ? "OCR model" : "识别模型";
    public static string LabelResultFontSize => IsEnglish ? "Result font size" : "结果字号";
    public static string LabelScreenshotHotkey => IsEnglish ? "Screenshot hotkey" : "截图快捷键";
    public static string LabelControlPanelHotkey => IsEnglish ? "Control Center hotkey" : "控制中心快捷键";
    public static string LabelTranslateHotkey => IsEnglish ? "Translation hotkey" : "翻译快捷键";
    public static string LabelDefaultTargetLang => IsEnglish ? "Target language" : "目标语言";
    public static string LabelPluginLaunchHotkey => IsEnglish ? "Launch hotkey" : "启动快捷键";
    public static string LabelPluginHotkeyNotSet => IsEnglish ? "Not set" : "未设置";
    public static string LabelPluginSectionTitle => IsEnglish ? "Extensions" : "扩展插件";

    // ---------- 插件 ----------
    public static string PluginsTitle => IsEnglish ? "Extensions" : "扩展插件";
    public static string PluginsDesc => IsEnglish ? "Extensions are optional. They load immediately after import and can be disabled or removed; core capture and OCR never depend on them." : "扩展插件为可选功能，导入后立即加载，可随时停用或移除；基础截图与 OCR 不依赖扩展插件。";
    public static string BtnImportPlugin => IsEnglish ? "Import extension" : "导入扩展插件";
    public static string BtnImportPluginNow => BtnImportPlugin;
    public static string BtnOpenPluginFolder => IsEnglish ? "Open folder" : "打开目录";
    public static string BtnRefreshPlugins => IsEnglish ? "Refresh" : "刷新";
    public static string PluginsEmptyTitle => IsEnglish ? "No extensions" : "暂无扩展插件";
    public static string PluginsEmptyDesc => IsEnglish
        ? "Click Import extension and pick a .zip plugin package."
        : "点「导入扩展插件」选择 .zip 插件包。";
    public static string PluginsImportSuccess => IsEnglish ? "Extension imported." : "扩展插件已导入。";
    public static string PluginsImportFailed => IsEnglish ? "Import failed. Check the file and try again." : "导入失败，请检查文件后重试。";
    public static string PluginsFilterText => IsEnglish ? "Plugin package (*.zip)|*.zip" : "插件安装包 (*.zip)|*.zip";
    public static string PluginImportChoiceTitle => IsEnglish ? "Import extension" : "导入扩展插件";
    public static string PluginImportChoiceMessage => IsEnglish
        ? "A plugin package is a .zip archive; a plugin folder is a directory containing plugin.json. Choose one:"
        : "插件包是一个 .zip 压缩包；插件文件夹是含 plugin.json 的目录。选择要导入的方式：";
    public static string PluginPackageLabel => IsEnglish ? "Plugin package (.zip)" : "插件包 (.zip)";
    public static string PluginFolderLabel => IsEnglish ? "Plugin folder" : "插件文件夹";
    public static string PluginStatusActive => IsEnglish ? "Enabled" : "已启用";
    public static string PluginStatusDisabled => IsEnglish ? "Disabled" : "已停用";
    public static string BtnEnablePlugin => IsEnglish ? "Enable" : "启用";
    public static string BtnDisablePlugin => IsEnglish ? "Disable" : "停用";
    public static string BtnDeletePlugin => IsEnglish ? "Delete" : "删除";
    public static string MsgPluginDeleted => IsEnglish ? "Extension deleted." : "扩展插件已删除。";
    public static string CheckEnableTranslationPlugin => IsEnglish ? "Enable translation" : "启用翻译";
    public static string CheckAutoTranslateOcr => IsEnglish ? "Translate after OCR" : "识别后自动翻译";
    public static string CheckAutoTranslateOcrTitle => CheckAutoTranslateOcr;
    public static string CheckAutoTranslateOcrDesc => IsEnglish ? "Shows the translation below the recognized text." : "识别完成后在下方显示译文。";
    public static string BtnGoToPluginsTab => IsEnglish ? "Extensions →" : "扩展插件 →";
    public static string TipPluginHotkeyRecording => IsEnglish ? "Press a combination to set it." : "按下组合键即可设置。";
    public static string TipPluginHotkeyNotEditable => IsEnglish ? "Change this in the extension's own settings." : "请在扩展插件自己的设置中修改。";
    public static string TipPluginTestTranslate => IsEnglish ? "Open translation window" : "打开翻译窗口";
    public static string TipPluginOpenFolder => IsEnglish ? "Open extensions folder" : "打开扩展插件目录";
    public static string TipPluginDelete => IsEnglish ? "Remove this extension" : "移除此扩展插件";
    public static string TipResetDefaultHotkey => IsEnglish ? "Reset to Ctrl + Alt + T" : "恢复为 Ctrl + Alt + T";
    public static string TipResetDefaultHotkeyGeneric => IsEnglish ? "Reset to default hotkey" : "恢复默认快捷键";
    public static string PluginApiLabel => "Plugin API v1";

    // ---------- 语言 ----------
    public static string LangTraditionalChinese => IsEnglish ? "Traditional Chinese" : "繁體中文";
    public static string LangJapanese => IsEnglish ? "Japanese" : "日本語";
    public static string LangKorean => IsEnglish ? "Korean" : "한국어";
    public static string LangChinese => IsEnglish ? "Chinese (Simplified)" : "简体中文";
    public static string LangEnglish => "English";

    // ---------- 引擎与搜索 ----------
    public static string SearchGoogle => IsEnglish ? "Google" : "谷歌";
    public static string SearchBing => IsEnglish ? "Bing" : "必应";
    // 下拉项只留型号：括号里的"更快/更准"和紧随其后的说明行完全重复，还把 268px 的下拉撑爆。
    public static string OcrModelTiny => "PP-OCRv6 tiny";
    public static string OcrModelSmall => IsEnglish ? "PP-OCRv6 small · Recommended" : "PP-OCRv6 small · 推荐";
    public static string OcrModelSizeHint => IsEnglish ? "PP-OCRv6 tiny is faster; PP-OCRv6 small is more accurate. Both run offline." : "tiny 更快，small 更准；两者都可离线运行。";
    public static string LabelOcrEngine => IsEnglish ? "OCR engine" : "OCR 引擎";

    /// <summary>引擎下拉项文案：英文模式不能用中文括号。</summary>
    // 下拉项只留引擎名。"内置 / 可选"这类属性在下方的说明行里已经讲清楚了，
    // 放进下拉项只会让 200px 的控件装不下、还要被截断。
    public static string OcrEngineOptionRapid => "RapidOCR";
    public static string OcrEngineOptionPaddle => "PaddleOCR";

    /// <summary>选了 PaddleOCR 但运行库没装好、选择被回退时的说明。</summary>
    public static string MsgPaddleEngineNotReady => IsEnglish
        ? "PaddleOCR is selected, but its runtime is not installed for the current model. Download the runtime first, then switch back to PaddleOCR."
        : "已选择 PaddleOCR，但当前模型对应的运行库还没装好。请先下载运行库，再切回 PaddleOCR。";
    public static string LabelPaddleModel => IsEnglish ? "PaddleOCR model" : "PaddleOCR 模型";
    public static string LabelPaddleSource => IsEnglish ? "Download source" : "下载源";
    public static string LabelDownloadSourceShort => IsEnglish ? "Download source" : "下载源";
    public static string LabelPaddleSourceDesc => IsEnglish ? "Where the runtime is downloaded from." : "运行库的下载来源。";
    public static string LabelPaddleStatus => IsEnglish ? "Runtime status" : "运行库状态";
    public static string LabelPaddlePath => IsEnglish ? "Install location" : "安装位置";

    /// <summary>「打开模型目录」按钮的 ToolTip（ToolTip 不参与兜底字典，必须显式赋值）。</summary>
    public static string TipOpenModelsFolder => IsEnglish ? "Open the folder that contains model packs" : "打开模型包所在目录";

    /// <summary>「更新日志」按钮的 ToolTip。</summary>
    public static string TipOpenReleaseNotes => IsEnglish ? "View the full release notes" : "查看完整更新日志";
    public static string PaddleSourceAuto => IsEnglish ? "Automatic" : "自动选择";
    public static string PaddleSourceOfficial => IsEnglish ? "NuGet official" : "NuGet 官方源";
    public static string PaddleSourceHuawei => IsEnglish ? "Huawei Cloud mirror" : "华为云镜像";
    public static string BtnDownloadRuntime => IsEnglish ? "Download runtime" : "下载运行库";
    /// <summary>运行库已装、仅缺所选模型时的动作名（旧版这里误用了「修复运行库」）。</summary>
    public static string BtnDownloadModel => IsEnglish ? "Download model" : "下载所选模型";
    /// <summary>仅缺模型时的提示正文。</summary>
    public static string PaddleModelOnlyPrompt => IsEnglish ? "The selected model isn't downloaded yet. Download it now?" : "所选的模型还没有下载，现在下载吗？";
    public static string PaddleModelOnlyTitle => IsEnglish ? "Download the selected model?" : "下载所选模型？";
    public static string BtnRepairRuntime => IsEnglish ? "Repair runtime" : "修复运行库";
    public static string BtnRedownloadRuntime => IsEnglish ? "Re-download" : "重新下载";
    public static string BtnRemovePaddle => IsEnglish ? "Delete runtime" : "删除运行库";
    public static string BtnCancelPaddleDownload => IsEnglish ? "Cancel download" : "取消下载";
    public static string PaddleDownloadTitle => IsEnglish ? "Download PaddleOCR?" : "下载 PaddleOCR？";

    public static string PaddleInstallTitle => IsEnglish ? "Install the PaddleOCR runtime?" : "安装 PaddleOCR 运行库？";
    public static string PaddleInstallPrompt => IsEnglish ? "The PaddleOCR runtime and the selected model will be downloaded. Continue?" : "将下载 PaddleOCR 运行库与所选模型，是否继续？";
    public static string BtnChangeSource => IsEnglish ? "Change" : "更改";
    public static string RememberDownloadSource => IsEnglish ? "Remember this choice" : "记住此选择";
    public static string PaddleDownloadPromptWithSource(string source) => IsEnglish
        ? $"PaddleOCR runtime and the selected model will be downloaded from \"{source}\". Continue?"
        : $"将从「{source}」下载 PaddleOCR 运行库与所选模型。是否继续？";
    public static string PaddleRemoveTitle => IsEnglish ? "Delete the PaddleOCR runtime?" : "删除 PaddleOCR 运行库？";
    public static string PaddleRemovePrompt => IsEnglish
        ? "The optional runtime will be deleted. RapidOCR is not affected."
        : "将删除可选运行库，RapidOCR 不受影响。";
    public static string PaddleDownloadFailed => IsEnglish ? "PaddleOCR download failed." : "PaddleOCR 下载失败。";
    public static string PaddleDownloadCancelled => IsEnglish ? "Download cancelled." : "下载已取消。";
    public static string PaddleInstallInProgress => IsEnglish ? "Downloading runtime…" : "正在下载运行库…";
    public static string PaddleReady => IsEnglish ? "PaddleOCR is ready." : "PaddleOCR 已就绪。";
    public static string PaddleStatusInstalled => IsEnglish ? "Runtime ready" : "运行库已就绪";
    public static string PaddleStatusPartial => IsEnglish ? "Runtime is incomplete. Repair it." : "运行库不完整，请修复";
    public static string PaddleStatusCorrupt => IsEnglish ? "Runtime files are corrupted" : "运行库文件损坏";
    public static string PaddleRemoved => IsEnglish ? "PaddleOCR runtime deleted." : "PaddleOCR 运行库已删除。";
    public static string OcrModelNotFound => IsEnglish ? "OCR model not found" : "未找到识别模型";
    public static string OcrModelNotFoundHint => IsEnglish ? "Reinstall SnapFind to restore the model files." : "请重装 SnapFind 以恢复模型文件。";
    public static string OcrModelSingleFallback => IsEnglish ? "Local OCR model" : "本地 OCR 模型";
    public static string OcrLoadingText => IsEnglish ? "Loading engine…" : "正在加载引擎…";

    // ---------- 卡片与提示 ----------
    public static string CardEngineTitle => IsEnglish ? "Engine & display" : "核心引擎与显示";
    public static string CardEngineDesc => IsEnglish ? "Model, search engine and result font size." : "模型、搜索引擎与结果字号。";
    public static string CardHotkeysTitle => IsEnglish ? "Global hotkeys" : "全局快捷键";
    public static string CardHotkeysDesc => IsEnglish ? "Select a slot and press a combination (Ctrl, Alt or Shift). It applies immediately; Esc cancels." : "点击按键槽后按下组合键（需含 Ctrl、Alt 或 Shift），按下即生效，Esc 取消。";
    public static string CardCaptureTitle => IsEnglish ? "Capture behavior" : "框选行为";
    public static string CardCaptureDesc => IsEnglish ? "Auto-copy, hide-result-card and multi-region capture. Hiding the card requires auto-copy." : "设置识别后的自动复制、不显示结果卡片与连续框选；不显示结果卡片依赖自动复制。";
    public static string CardOcrTitle => IsEnglish ? "OCR engine & model" : "识别引擎与模型";
    public static string CardOcrDesc => IsEnglish ? "Choose the engine and model. Script models can be downloaded on demand and removed at any time." : "选择识别引擎与模型；语系模型按需下载，可随时删除。";

    // ---------- 语系模型 ----------
    public static string ScriptModelsTitle => IsEnglish ? "Script models" : "语系模型";
    public static string ScriptModelsDesc => IsEnglish ? "Main model covers Chinese, English, Japanese and Latin; other scripts download on demand." : "主模型覆盖中、英、日与拉丁字母，其余语系按需下载。";
    public static string ScriptModelsDescPaddle => IsEnglish ? "PaddleOCR script models download on demand." : "PaddleOCR 语系模型按需下载。";

    // ---------- 语系包管理 ----------
    public static string PackInstall => IsEnglish ? "Install" : "安装";
    public static string PackRequiresRuntime => IsEnglish ? "Download the runtime first" : "需先下载运行库";
    public static string PackReinstall => IsEnglish ? "Reinstall" : "重新安装";

    public static string PackRemove => IsEnglish ? "Delete" : "删除";
    public static string PackInstalled => IsEnglish ? "Installed" : "已安装";
    public static string PackMissing => IsEnglish ? "Not installed" : "未安装";
    public static string PackInstalling => IsEnglish ? "Installing…" : "正在安装…";
    public static string PackRemoving => IsEnglish ? "Removing…" : "正在删除…";
    public static string PackCorrupt => IsEnglish ? "Files are incomplete. Reinstall." : "文件不完整，可重新安装";
    public static string PackDownloadFailed => IsEnglish ? "Download failed. Try again or switch the source." : "下载失败，请重试或更换下载源。";
    public static string PackSpaceUsage(string installed, string total) => IsEnglish ? $"{installed} of {total} installed" : $"已安装 {installed}，共 {total}";

    // ---------- 模型存储 ----------
    public static string LabelModelStorage => IsEnglish ? "Model storage" : "模型存储位置";
    public static string BtnChangeStorage => IsEnglish ? "Change" : "更改";
    public static string ChooseFolderTitle => IsEnglish ? "Choose model storage folder" : "选择模型存储位置";
    public static string PackStorageFallbackNotice(string path) => IsEnglish ? $"The program folder is read-only. Script models will be saved to: {path}" : $"程序目录不可写，语系模型将保存到：{path}";
    public static string PackStorageChoosePrompt => IsEnglish ? "The current folder is read-only. Choose a writable folder for script models." : "当前目录不可写，请选择一个可写的目录来保存语系模型。";
    public static string PackStorageNotWritable => IsEnglish ? "The selected folder is not writable. Choose another folder or cancel." : "所选目录不可写，请重新选择或取消。";
    public static string PackStorageRetryFailed => IsEnglish ? "Saving script models still failed after changing the folder. Check disk space and permissions." : "更换目录后仍无法保存语系模型，请检查磁盘空间与权限。";
    public static string PackBundledReadOnly => IsEnglish ? "Bundled script models can't be removed. Only downloaded models can be deleted." : "内置语系模型不可删除，仅能删除自行下载的模型。";
    public static string PackSourceNote => IsEnglish ? "Script models come from the official ModelScope source." : "语系模型来自 ModelScope 官方源。";
    public static string SectionAppearance => IsEnglish ? "Appearance & defaults" : "界面与默认行为";
    public static string SectionStartup => IsEnglish ? "Startup & updates" : "启动与更新";
    public static string PageGeneralDesc => IsEnglish ? "Choose the interface language, default search engine and result font size. Changes are saved automatically." : "设置界面语言、默认搜索引擎和结果字号，修改会自动保存。";
    public static string PageCaptureDesc => IsEnglish
        ? "Control auto-copy, silent mode and multi-region capture while preserving the original line layout."
        : "控制框选后的自动复制、静默模式与连续框选，并保留原文的多行排版。";
    public static string PageOcrDesc => ScriptModelsDesc;
    public static string PageAboutDesc => IsEnglish
        ? "Version, privacy, usage and runtime diagnostics."
        : "版本信息、隐私说明、使用指引与运行诊断。";
    public static string SectionFixedHotkeys => IsEnglish ? "Result window shortcuts" : "结果窗口快捷键";
    public static string SectionFixedHotkeysDesc => IsEnglish
        ? "Work only inside the result window; they are not global hotkeys."
        : "仅在结果窗口内生效，不占用全局快捷键。";
    public static string HotkeyRefCopyDesc => IsEnglish ? "Copy: copy the text and close the window" : "复制：复制文字并关闭窗口";
    public static string HotkeyRefSearchDesc => IsEnglish ? "Search: open the default search engine" : "搜索：使用默认搜索引擎";
    public static string HotkeyRefUndoDesc => IsEnglish ? "Undo: restore deleted or reordered snippets" : "撤销：恢复删除或排序前的片段";
    public static string BasePackageTag => IsEnglish ? "Bundled" : "随包内置";
    public static string BasePackageMeta => IsEnglish
        ? "General dictionary · bundled with the app · no download needed"
        : "通用字典 · 随安装包内置 · 无需下载";
    public static string LangLatin => IsEnglish ? "Latin scripts" : "拉丁语系";
    public static string SectionAppearanceDesc => IsEnglish ? "These settings apply to this PC only. Nothing is uploaded or synced." : "这些设置只影响本机上的 SnapFind，不会上传或同步。";
    public static string SectionStartupDesc => IsEnglish ? "Runs in the background. No usage data is collected; update checks read public version information only." : "后台运行：不收集使用数据，更新检查只读取公开版本信息。";
    public static string TagTray => IsEnglish ? "Tray" : "托盘";
    public static string TagNetwork => IsEnglish ? "Network" : "联网";
    public static string PrivacyNoteGeneral => IsEnglish ? "Screenshots, OCR text and settings stay on this PC. Update checks never include OCR text." : "截图、识别文本和设置仅保存在本机；更新检查不会携带识别文本。";
    public static string CheckUpdateStartupTitle => IsEnglish ? "Check for updates on startup" : "启动时检查更新";
    public static string CheckUpdateStartupDesc => IsEnglish ? "Contacts GitHub only to check for updates." : "只连接 GitHub 检查新版本。";
    public static string NavPlugins => IsEnglish ? "Extensions" : "扩展插件";
    public static string NavAbout => IsEnglish ? "About" : "关于";

    public static string BadgePureOffline => IsEnglish ? "Local inference" : "本地推理";
    public static string BadgeScreenshotAction => IsEnglish ? "Area capture" : "框选识别";
    public static string BadgeTrayAction => IsEnglish ? "Open or close the settings window" : "打开或关闭设置窗口";
    public static string TipEnterToTrigger => IsEnglish ? "Used when you press Enter in the result card. Defaults to Bing." : "在结果卡片中按 Enter 时使用，默认必应。";
    public static string TipPpOcrEngine => IsEnglish ? "Runs locally" : "本地运行";

    // ---------- 旧双版本（Paddle / Rapid）升级迁移 ----------
    public static string LegacyPaddleNoticeTitle => IsEnglish ? "OCR engine changed" : "OCR 引擎已变更";
    public static string LegacyPaddleNoticeMessage => IsEnglish
        ? "The PaddleOCR runtime from the previous build isn't compatible with this update, so the built-in RapidOCR is used for now - recognition still works. To keep using PaddleOCR, download its runtime again (about 310 MB, one time)."
        : "旧版 PaddleOCR 运行库与本次更新不兼容，已临时改用内置的 RapidOCR，识图不受影响。要继续使用 PaddleOCR，需重新下载运行库（约 310 MB，仅此一次）。";
    public static string BtnDownloadPaddleRuntime => IsEnglish ? "Download PaddleOCR" : "下载 PaddleOCR";
    public static string BtnUseRapidNow => IsEnglish ? "Use RapidOCR" : "先用 RapidOCR";
    public static string TipClientLanguage => IsEnglish ? "The interface updates immediately." : "切换后界面立即更新。";
    public static string TipFontScaling => IsEnglish ? "Applies to the result card only. OCR text is unchanged." : "仅作用于结果卡片，不改变 OCR 文本。";
    public static string TipAutoSaveDefault => IsEnglish ? "Changes save automatically" : "修改会自动保存";
    public static string TipSavedTransient => IsEnglish ? "✓ Saved" : "✓ 已保存";
    public static string MsgSettingsSaveFailed => IsEnglish ? "Couldn't save. Try again." : "保存失败，请重试。";
    public static string MsgHotkeyRegisterFailedShort => IsEnglish ? "The hotkey is taken by another app and wasn't applied." : "快捷键被其他软件占用，未生效。";
    public static string StatusTranslateHotkeyNotRegistered => IsEnglish ? "translation hotkey not registered" : "翻译快捷键未注册";
    public static string TipSaveConfigHint => IsEnglish ? "Changes save automatically; hotkey changes apply immediately." : "修改会自动保存，快捷键修改立即生效。";

    // ---------- 开关 ----------
    public static string CheckAutoStart => IsEnglish ? "Start with Windows" : "开机自动启动";
    public static string CheckAutoStartTitle => CheckAutoStart;
    public static string CheckAutoStartDesc => IsEnglish ? "Launches automatically when you sign in to Windows." : "开启后随 Windows 登录自动启动。";
    public static string CheckAutoCopy => IsEnglish ? "Copy after OCR" : "识别后自动复制";
    public static string CheckAutoCopyTitle => CheckAutoCopy;
    public static string CheckAutoCopyDesc => IsEnglish ? "Copies the text when capture and OCR finish." : "松开鼠标并识别完成后写入剪贴板。";
    public static string CheckDoNotOpenEditWindow => IsEnglish ? "Hide result card" : "不显示结果卡片";
    public static string CheckDoNotOpenEditWindowTitle => IsEnglish ? "Copy after capture" : "框选后直接复制";
    public static string CheckDoNotOpenEditWindowDesc => IsEnglish ? "Copies the text without opening a result card." : "文字直接写入剪贴板，不显示结果卡片。";
    public static string CheckMultiRegion => IsEnglish ? "Multi-region capture" : "连续框选";
    public static string CheckMultiRegionTitle => CheckMultiRegion;
    public static string CheckMultiRegionDesc => IsEnglish ? "Select several regions on the same screen, then recognize or reorder them." : "同一屏幕内可框选多段，再统一识别或排序。";
    public static string FontSizeStandard => IsEnglish ? "Standard · 14px" : "标准 · 14px";
    public static string FontSizeExtraLarge => IsEnglish ? "Extra large · 18px" : "特大 · 18px";
    public static string FontSizeCompact => IsEnglish ? "Compact · 13px" : "紧凑 · 13px";
    public static string FontSizeLarge => IsEnglish ? "Large · 16px" : "大号 · 16px";
    public static string SearchBaidu => IsEnglish ? "Baidu" : "百度";
    public static string StatusHotkeyActive => IsEnglish ? "Active on this PC" : "本机全局生效";

    // ---------- 页面与大标题 ----------
    public static string HeaderGeneralTitle => IsEnglish ? "General" : "通用";
    public static string HeaderGeneralDesc => PageGeneralDesc;
    public static string HeaderHotkeysTitle => IsEnglish ? "Hotkeys" : "快捷键";
    public static string HeaderHotkeysDesc => IsEnglish ? "Select a slot and press a combination (Ctrl, Alt or Shift). It applies immediately." : "点击按键槽后按下组合键（需含 Ctrl、Alt 或 Shift），按下即生效。";
    public static string HeaderCaptureTitle => IsEnglish ? "Capture & OCR" : "截图与识别";
    public static string HeaderCaptureDesc => IsEnglish ? "Control auto-copy, hide-result-card and multi-region capture while preserving the original line layout." : "控制框选后的自动复制、不显示结果卡片与连续框选，并保留原文的多行排版。";
    public static string HeaderOcrTitle => IsEnglish ? "OCR & Language" : "OCR 与语言";
    public static string HeaderOcrDesc => PageOcrDesc;
    public static string HeaderPluginsTitle => PluginsTitle;
    public static string HeaderPluginsDesc => PluginsDesc;
    public static string HeaderAboutTitle => IsEnglish ? "About & Updates" : "关于与更新";
    public static string HeaderAboutDesc => IsEnglish ? "Version, privacy, links and runtime diagnostics." : "版本信息、隐私说明、相关链接与运行诊断。";

    // ---------- 卡片标题与副文案 ----------
    public static string CardAppearanceTitle => SectionAppearance;
    public static string CardAppearanceDesc => SectionAppearanceDesc;
    public static string CardStartupTitle => SectionStartup;
    public static string CardStartupDesc => SectionStartupDesc;
    public static string CardFixedHotkeysTitle => SectionFixedHotkeys;
    public static string CardFixedHotkeysDesc => SectionFixedHotkeysDesc;
    public static string CardHotkeyCopyTitle => IsEnglish ? "Copy (Ctrl + C)" : "Ctrl + C 复制";
    public static string CardHotkeyCopyDesc => IsEnglish ? "Copy the text and close the result card" : "复制当前文字并关闭结果卡片";
    public static string CardHotkeySearchTitle => IsEnglish ? "Search (Enter)" : "Enter 搜索";
    public static string CardHotkeySearchDesc => IsEnglish ? "Search with the default search engine" : "使用默认搜索引擎";
    public static string CardHotkeyUndoTitle => IsEnglish ? "Undo (Ctrl + Z)" : "Ctrl + Z 撤销";
    public static string CardHotkeyUndoDesc => IsEnglish ? "Restore deleted or reordered snippets" : "恢复删除或排序前的片段";
    public static string NoteHotkeysOccupied => IsEnglish ? "If another app owns the combination, Windows blocks it and SnapFind asks you to choose another." : "如果组合键被其他软件占用，Windows 会阻止注册，SnapFind 会提示你更换。";
    public static string CardMultiRegionTitle => IsEnglish ? "Multi-region capture" : "连续框选";
    public static string CardMultiRegionDesc => IsEnglish ? "Select several regions on the same screen and merge them into one result card." : "在同一屏幕内分步框选多个区域，合并到一张结果卡片。";
    public static string CardLayoutDemoTitle => IsEnglish ? "Line and list layout" : "多行与列表排版";
    public static string CardLayoutDemoDesc => IsEnglish ? "OCR keeps the original line order, line breaks and list numbering." : "识别结果保留原文的行序、换行和列表编号。";
    public static string LabelSampleSelection => IsEnglish ? "Selected region" : "框选内容";
    public static string LabelSampleResult => IsEnglish ? "Recognized text" : "识别结果";
    public static string SampleContent => IsEnglish ? "Features:\n1. Screenshot OCR\n2. Multi-region\n3. Local Inference" : "功能清单\n1. 截图 OCR\n2. 多段框选\n3. 本地识别";
    public static string NoteLayoutGuarantee => IsEnglish ? "Line order, line breaks and list numbering are preserved by layout post-processing; lines break only where the source did." : "行序、换行和列表编号由排版后处理保留；只有原文实际折行时才会换行。";
    public static string CardPaddleOcrTitle => IsEnglish ? "PaddleOCR high-precision engine" : "PaddleOCR 高精度引擎";
    public static string CardPaddleOcrDesc => IsEnglish ? "Optional high-precision engine. The runtime and models are managed separately and work offline once installed." : "可选推理引擎，运行库与模型单独管理，安装后可离线使用。";
    public static string LabelCurrentEngine => IsEnglish ? "Current engine" : "当前引擎";
    public static string BaseModelName => IsEnglish ? "PP-OCRv6_small multilingual" : "PP-OCRv6_small 通用多语言";
    public static string BaseModelSpecs => IsEnglish ? "18,708-character dictionary · ~120 MB · bundled" : "18,708 字符通用字典 · 约 120 MB · 内置";
    public static string ChipChinese => IsEnglish ? "Simplified Chinese" : "简体中文";
    public static string ChipTraditional => IsEnglish ? "Traditional Chinese" : "繁体中文";
    public static string ChipEnglish => IsEnglish ? "English" : "英语";
    public static string ChipJapanese => IsEnglish ? "Japanese" : "日语";
    public static string ChipLatin => LangLatin;
    public static string BadgeTray => TagTray;
    public static string BadgeNetwork => TagNetwork;
    public static string BadgeRecommended => IsEnglish ? "Recommended" : "推荐";
    public static string BadgeEfficient => IsEnglish ? "Lightweight" : "轻量";

    // ---------- 快捷键 ----------
    public static string HotkeyTooltip => IsEnglish ? "Select, then press keys" : "点击后按组合键";
    public static string NoHotkey => IsEnglish ? "None" : "无快捷键";
    public static string BtnResetHotkeys => IsEnglish ? "Reset defaults" : "恢复默认";
    public static string BtnResetHotkey => IsEnglish ? "Reset" : "重置";
    public static string BtnEditHotkey => IsEnglish ? "Edit" : "修改";
    public static string HotkeyRecordingHint => IsEnglish ? "Backspace clears · click again to cancel" : "Backspace 清除 · 再次点击取消";
    public static string TipPressHotkeyPrompt => IsEnglish ? "Press a combination…" : "请按下组合键…";
    public static string TitleModifierRequired => IsEnglish ? "Invalid setting" : "设置无效";
    public static string MsgHotkeyConflict => IsEnglish ? "The screenshot and Control Center hotkeys must differ." : "截图快捷键和控制中心快捷键不能相同。";
    public static string TitleHotkeyConflict => IsEnglish ? "Hotkey conflict" : "快捷键冲突";

    // ---------- 通用按钮 ----------
    public static string BtnFinishOcr => IsEnglish ? "Recognize" : "开始识别";
    public static string BtnCancelOcr => IsEnglish ? "Cancel" : "取消";
    public static string BtnSwitchWindow => IsEnglish ? "Switch window" : "切换窗口";
    public static string BtnSwitchContinue => IsEnglish ? "Continue" : "继续框选";
    public static string BtnInsert => IsEnglish ? "Reorder" : "调整顺序";
    public static string BtnPreviewStaged => IsEnglish ? "Show snippets" : "查看片段";
    public static string BtnUndo => IsEnglish ? "Undo" : "撤销";
    public static string BtnMoveUp => IsEnglish ? "Move up" : "上移";
    public static string BtnMoveDown => IsEnglish ? "Move down" : "下移";
    public static string BtnDelete => IsEnglish ? "Delete" : "删除";
    public static string BtnClear => IsEnglish ? "Clear" : "清空";
    public static string BtnCancel => IsEnglish ? "Cancel" : "取消";
    public static string BtnClose => IsEnglish ? "Close" : "关闭";
    public static string BtnSettings => IsEnglish ? "Settings" : "设置";
    public static string BtnTranslate => IsEnglish ? "Translate" : "翻译";
    public static string BtnToTraditional => IsEnglish ? "Traditional" : "转繁体";
    public static string BtnToSimplified => IsEnglish ? "Simplified" : "转简体";
    public static string BtnCopy => IsEnglish ? "Copy" : "复制";
    public static string BtnSearch => IsEnglish ? "Search" : "搜索";

    // ---------- 选区与暂存 ----------
    public static string MultiSessionBarTitle => IsEnglish ? "SnapFind Staged Regions" : "SnapFind 暂存片段";
    public static string TipCancelExit => IsEnglish ? "Cancel and exit (Esc)" : "取消并退出（Esc）";
    public static string TipClear => IsEnglish ? "Clear all snippets" : "清空全部片段";
    public static string TipCopyAll => IsEnglish ? "Recognize and copy all text" : "识别并复制全部文字";
    public static string TipInsert => IsEnglish ? "Reorder snippets" : "调整片段顺序";
    public static string TipUndo => IsEnglish ? "Undo (Ctrl + Z)" : "撤销（Ctrl + Z）";
    public static string StagedListHeader => IsEnglish ? "Staged snippets (reorder or delete)" : "已暂存片段（可排序、删除）";
    public static string StagedBadgePlaceholder => IsEnglish ? "Staged 0" : "已暂存 0 段";
    public static string SelectionBadgePlaceholder => IsEnglish ? "Selected 0" : "已选 0 段";
    public static string SwitchSessionTipShort => IsEnglish ? "Switch to the target window, then press the hotkey" : "切换到目标窗口后按快捷键";

    // ---------- 错误与确认 ----------
    public static string TitleWarning => IsEnglish ? "Warning" : "警告";
    public static string TitleError => IsEnglish ? "Error" : "错误";
    public static string TitleInfo => IsEnglish ? "Info" : "提示";
    public static string TitleOcrError => IsEnglish ? "OCR error" : "识别错误";
    public static string TitleSearchFailed => IsEnglish ? "Search failed" : "搜索失败";
    public static string TitleModifierRequired2 => TitleModifierRequired;
    public static string MsgCopyFailed => IsEnglish ? "Couldn't write to the clipboard. Try again." : "无法写入剪贴板，请重试。";
    public static string MsgSearchFailed => IsEnglish ? "Couldn't open the browser. Check your default browser." : "无法打开浏览器，请检查默认浏览器设置。";
    public static string MsgAutoStartFailed => IsEnglish ? "Couldn't change the startup setting. Check your security software." : "开机自启设置失败，请检查安全软件。";
    public static string MsgScreenshotFailed => IsEnglish ? "Couldn't start capture. Try again." : "无法启动截图，请重试。";
    public static string MsgOcrInitFailedShort => IsEnglish ? "The OCR engine didn't start. Reinstall or check the model files." : "识别引擎未启动，请重装或检查模型文件。";
    public static string MsgOcrRecognitionFailedShort => IsEnglish ? "No text found. Try a clearer area." : "未识别到文字，请换一个更清晰的区域重试。";
    public static string MsgAlreadyRunning => IsEnglish ? "SnapFind is already running." : "SnapFind 已在后台运行。";
    public static string MsgNoDownloadLink => IsEnglish ? "No download link was available. Opening the releases page." : "未获取到下载链接，已打开发布页。";
    public static string MsgOpenFolderFailed => IsEnglish ? "Couldn't open the folder. Open it manually." : "无法打开目录，请手动打开。";
    public static string MsgPluginCommandFailed => IsEnglish ? "The extension command failed." : "扩展插件命令执行失败。";
    public static string TrayMenuExtensions => IsEnglish ? "Extensions" : "插件";
    public static string BtnExport => IsEnglish ? "Export" : "导出";
    public static string BtnContinue => IsEnglish ? "Continue" : "继续";
    public static string PluginOcrConsentTitle => IsEnglish ? "Use extension OCR engine?" : "使用插件 OCR 引擎？";
    public static string PluginOcrConsent => IsEnglish
        ? "This engine is provided by an extension and may send screenshots to an external service. Continue only if you trust it."
        : "该引擎由扩展插件提供，可能将截图发送到外部服务。请仅在你信任该插件时继续。";
    public static string PluginOcrEngineTip => IsEnglish
        ? "Extension OCR engine: screenshots are handled by the extension."
        : "插件 OCR 引擎：截图会交给该扩展插件处理。";
    public static string PluginOcrPermissionLabel => IsEnglish ? "Screenshot access" : "截图访问";
    public static string PluginHotkeysLabel => IsEnglish ? "Hotkeys" : "快捷键";
    public static string BtnRebindHotkey => IsEnglish ? "Rebind" : "改键";
    public static string BtnSaveHotkey => IsEnglish ? "Save" : "保存";
    public static string PluginHotkeyConflict => IsEnglish ? "Not registered (conflict)" : "未注册（冲突）";
    public static string PluginHotkeyRebindTitle => IsEnglish ? "Rebind extension hotkey" : "修改插件快捷键";
    /// <summary>
    /// 重绑插件热键的说明。这里刻意不写"输入组合"——界面已经改成按键录制，
    /// 写"输入"会让人以为要手打 Control,Shift+Y 这种语法。
    /// </summary>
    public static string PluginHotkeyRebindHint => IsEnglish
        ? "Click the box, then press the combination (Esc to cancel). No typing needed."
        : "点一下输入框后直接按下组合键即可（Esc 取消），无需手动输入。";
    public static string MsgInvalidHotkey => IsEnglish
        ? "The hotkey is invalid or already in use."
        : "快捷键无效或已被占用。";
    public static string MsgHotkeyReservedByApp => IsEnglish
        ? "This hotkey is reserved by SnapFind."
        : "该快捷键已被 SnapFind 自身占用。";
    public static string PluginHotkeyConflictNotification(string pluginId, string gesture, string reason) =>
        IsEnglish
            ? $"Extension {pluginId}: hotkey {gesture} was not registered — {reason}"
            : $"扩展插件 {pluginId}：快捷键 {gesture} 未生效 —— {reason}";
    public static string BtnPluginActions => IsEnglish ? "Extensions" : "插件";
    public static string PluginSettingsHeader => IsEnglish ? "Extension settings" : "插件设置";
    public static string PluginPermissionsLabel => IsEnglish ? "Permissions: " : "权限：";
    public static string PluginCapabilitiesLabel => IsEnglish ? "Capabilities: " : "能力：";
    public static string PluginsToggleFailed => IsEnglish ? "The extension could not be switched. Its previous state was restored." : "扩展插件切换失败，已恢复原状态。";
    public static string MsgUpdateApplyFailed => IsEnglish ? "The update failed. Extract the archive manually." : "更新失败，请手动解压覆盖。";
    public static string MsgTranslatePluginFailed => IsEnglish ? "Couldn't open the translation window." : "无法打开翻译窗口。";
    public static string MsgDiagCopied => IsEnglish ? "Report copied." : "报告已复制。";
    public static string MsgCopiedDetails => IsEnglish ? "Details copied." : "详情已复制。";
    public static string BtnCopyDetails => IsEnglish ? "Copy details" : "复制详情";
    public static string BtnDeletePluginConfirm => IsEnglish ? "Delete extension" : "删除扩展插件";
    public static string TitleDeletePlugin => IsEnglish ? "Delete extension?" : "删除扩展插件？";

    // ---------- 更新 ----------
    public static string UpdateTitleLatest => IsEnglish ? "Release notes" : "版本发布说明";
    public static string UpdateTitleUpToDate => IsEnglish ? "You're up to date" : "已是最新版本";
    public static string UpdateConnecting => IsEnglish ? "Connecting…" : "正在连接…";
    public static string UpdateDownloading => IsEnglish ? "Downloading…" : "正在下载…";
    public static string UpdateDownloadFailed => IsEnglish ? "Download failed. Check your connection." : "下载失败，请检查网络。";
    public static string BtnDownloadNow => IsEnglish ? "Download now" : "立即下载";
    public static string BtnInstallNow => IsEnglish ? "Install now" : "立即安装";
    public static string BtnIgnoreVersion => IsEnglish ? "Skip this version" : "忽略此版本";
    public static string BtnNotNow => IsEnglish ? "Later" : "稍后";
    public static string BtnCheckUpdate => IsEnglish ? "Check for updates" : "检查更新";
    public static string BtnCheckUpdatesNow => BtnCheckUpdate;
    public static string CheckingUpdates => IsEnglish ? "Checking…" : "正在检查…";
    public static string CheckingUpdatesStatus => IsEnglish ? "Checking for updates…" : "正在检查更新…";
    public static string MsgNoReleaseFound => IsEnglish ? "Couldn't load release information. Check your connection and try again." : "未获取到发布信息，请检查网络后重试。";
    public static string UpdateChannelTitle => IsEnglish ? "Channel: GitHub · Last checked: just now" : "通道：GitHub · 上次检查：刚刚";
    public static string UpdateChannelStable => IsEnglish ? "Stable channel" : "稳定版通道";
    public static string UpdateSilentCheck => IsEnglish ? "Background check" : "后台静默检测";
    public static string UpdateReleaseNotesTitle => IsEnglish ? "Release notes" : "版本发布说明";
    public static string UpdatePortableBadge => IsEnglish ? "Portable build" : "便携版";
    // 明确披露：检查更新需要联网，避免与「本地推理」混淆
    public static string UpdateStatusReady => IsEnglish ? "Update checks connect to GitHub only." : "更新检查仅连接 GitHub。";
    public static string UpdateProgressPercentZero => UpdateProgressPercent(0);

    // ---------- 关于 ----------
    public static string AboutBrandTitle => "SnapFind";
    public static string AboutIntroSlogan => IsEnglish ? "Local screenshot OCR and search for Windows." : "Windows 本地截图 OCR 与检索工具。";
    public static string AboutTagOffline => IsEnglish ? "OCR runs locally" : "OCR 本地运行";
    public static string AboutTagPrivacy => IsEnglish ? "Screenshots stay local" : "截图不上传";
    public static string AboutTagLicense => IsEnglish ? "MIT License" : "MIT 开源协议";
    public static string AboutLinkGithub => IsEnglish ? "GitHub repository" : "GitHub 仓库";
    public static string AboutLinkWebsite => IsEnglish ? "Website" : "官方网站";
    public static string AboutLinkIssues => IsEnglish ? "Send feedback" : "发送反馈";
    public static string AboutFooterNotice => IsEnglish ? "SnapFind · Local OCR tool" : "SnapFind · 本地 OCR 工具";
    public static string AboutBentoDiagTitle => IsEnglish ? "Runtime & diagnostics" : "运行环境与诊断";
    public static string AboutBentoDiagBadge => IsEnglish ? "Environment" : "环境信息";
    public static string AboutDiagSystemArch => IsEnglish ? "System architecture" : "系统架构";
    public static string AboutDiagInference => IsEnglish ? "Inference" : "推理方式";
    public static string AboutDiagModelsDir => IsEnglish ? "Model folder" : "模型目录";
    public static string AboutDiagRuntime => IsEnglish ? "Runtime" : "运行时";
    public static string AboutDiagHwAccel => IsEnglish ? "Hardware acceleration" : "硬件加速";
    public static string AboutDiagConfigPath => IsEnglish ? "Config folder" : "配置目录";
    public static string AboutDiagStatus => IsEnglish ? "Status" : "环境状态";
    public static string UpdateReleaseNotesToggle => IsEnglish ? "Show release notes" : "查看版本发布说明";
    public static string UpdateReleaseNotesHide => IsEnglish ? "Hide release notes" : "收起版本发布说明";
    public static string AboutDiagNotice => IsEnglish ? "Copy the report when reporting an issue. It excludes screenshots and OCR text." : "反馈问题时复制诊断报告（不含截图或识别文本）。";
    public static string BtnCopyDiag => IsEnglish ? "Copy report" : "复制诊断报告";
    public static string BtnOpenConfigDir => IsEnglish ? "Open config folder" : "打开配置目录";
    public static string AboutRuntimeStack => ".NET 8 · WPF";
    public static string AboutVersionFallback => "v0.0.0";

    // 以下保留给旧版布局使用，保持属性名兼容，文案同样收短、去绝对化
    public static string AboutIntroTitle => IsEnglish ? "About" : "关于";
    public static string AboutIntroText => IsEnglish ? "OCR runs entirely on this PC. Screenshots and recognized text never leave this device." : "OCR 全程在本机完成，截图与识别结果都不会离开这台电脑。";
    public static string AboutUsageTitle => IsEnglish ? "How to use" : "使用方法";
    public static string AboutUsageText => IsEnglish ? "Select an area, then copy or search the recognized text." : "框选区域，然后复制或搜索识别结果。";
    public static string AboutLinksTitle => IsEnglish ? "Links" : "相关链接";
    public static string AboutGithubLabel => IsEnglish ? "GitHub " : "GitHub";
    public static string AboutWebsiteLabel => IsEnglish ? "Website " : "官方网站";
    public static string AboutBentoUsageTitle => IsEnglish ? "Keyboard shortcuts" : "快捷键";
    public static string AboutBentoUsageBadge => IsEnglish ? "Quick guide" : "快速指引";
    public static string AboutUsageRow1 => IsEnglish ? "Select to recognize" : "框选即识别";
    public static string AboutUsageRow2 => IsEnglish ? "Copy and close" : "复制并关闭";
    public static string AboutUsageRow3 => IsEnglish ? "Enter to search" : "Enter 检索";
    public static string AboutUsageRow4 => IsEnglish ? "Add regions" : "多段追加";
    public static string KeycapSelect => IsEnglish ? "Select" : "框选";
    public static string AboutBentoCreditsTitle => IsEnglish ? "Tech stack" : "技术栈";
    public static string AboutCredit1Title => IsEnglish ? "OCR engine" : "OCR 引擎";
    public static string AboutCredit1Desc => IsEnglish ? "Local ONNX inference." : "本地 ONNX 推理。";
    public static string AboutCredit2Title => IsEnglish ? "UI framework" : "界面框架";
    public static string AboutCredit2Desc => IsEnglish ? "WPF with Fluent styling." : "WPF，Fluent 风格。";
    public static string AboutCredit3Title => IsEnglish ? "No telemetry" : "无遥测";
    public static string AboutCredit3Desc => IsEnglish ? "No third-party telemetry. Update checks connect to GitHub only." : "无第三方遥测；更新检查只连接 GitHub。";

    // ---------- 结果窗口 ----------
    public static string EditResultTitle => IsEnglish ? "OCR result" : "识别结果";
    public static string TrayToolTip => IsEnglish ? "SnapFind · Screenshot OCR" : "SnapFind · 截图 OCR";
    public static string TrayMenuScreenshot => IsEnglish ? "Screenshot OCR" : "截图 OCR";
    public static string TrayMenuTranslate => IsEnglish ? "Translate text" : "文本翻译";
    public static string TrayMenuControlPanel => IsEnglish ? "Control Center" : "控制中心";
    public static string TrayMenuCheckUpdate => IsEnglish ? "Check for updates" : "检查更新";
    public static string TrayMenuExit => IsEnglish ? "Exit" : "退出";

    public static string UpdateAvailableNotice(string tag) => IsEnglish
        ? $"Version {tag} is available. Open Settings → Updates to download."
        : $"发现新版本 {tag}，打开设置 → 更新即可下载。";
    public static string UpdateCheckFailedNotice => IsEnglish
        ? "Couldn't reach any update source. Check your connection and try again."
        : "无法访问任何更新源，请检查网络后重试。";
    public static string UpdateAlreadyLatestNotice => IsEnglish
        ? "You're on the latest version."
        : "已是最新版本。";

    // ---------- 无障碍与控件提示（新增，供 XAML 静态绑定） ----------
    public static string TipPin => IsEnglish ? "Pin (Ctrl + P)" : "置顶（Ctrl + P）";
    public static string TipUnpin => IsEnglish ? "Unpin (Ctrl + P)" : "取消置顶（Ctrl + P）";
    public static string TipClose => IsEnglish ? "Close (Esc)" : "关闭（Esc）";
    public static string TipMinimize => IsEnglish ? "Minimize" : "最小化";
    public static string TipDrag => IsEnglish ? "Drag to move" : "拖动以移动";
    public static string TipToggleSnippets => IsEnglish ? "Show or hide snippets" : "显示或隐藏片段";
    public static string TipCancelSelection => IsEnglish ? "Cancel selection (Esc)" : "取消框选（Esc）";
    public static string TipContinueSelection => IsEnglish ? "Continue selecting" : "继续框选";
    public static string TipSwitchWindow => IsEnglish ? "Switch window and keep selecting" : "切换窗口并继续框选";
    public static string A11yPin => IsEnglish ? "Pin window" : "置顶窗口";
    public static string A11yMinimize => IsEnglish ? "Minimize" : "最小化";
    public static string A11yClose => IsEnglish ? "Close" : "关闭";
    public static string A11yCancel => IsEnglish ? "Cancel" : "取消";
    public static string A11yDrag => IsEnglish ? "Move toolbar" : "移动工具栏";
    public static string A11yHotkeySlot => IsEnglish ? "Hotkey, press a combination" : "快捷键，按下组合键";
    public static string CharCountZero => IsEnglish ? "0 characters" : "0 字";
    public static string MsgCopying => IsEnglish ? "Copying…" : "复制中…";
    public static string MsgCopied => IsEnglish ? "Copied" : "已复制";

    public static event Action? LanguageChanged;

    public static void SetLanguage(string lang)
    {
        if (ConfigManager.Current.Language != lang)
        {
            ConfigManager.Current.Language = lang;
            ConfigManager.Save();
            LanguageChanged?.Invoke();
        }
    }

    // ---------- 动态文案：整句可翻译，变量用占位符 ----------
    public static string CharCount(int n) => IsEnglish
        ? $"{n} {(n == 1 ? "char" : "chars")}"
        : $"{n} 字";

    public static string FontSizeLabel(int size) => IsEnglish ? $"Font: {size}px" : $"字号：{size}px";

    public static string PluginsLoadedCount(int count, int activeCount) => IsEnglish
        ? $"Loaded {count} {(count == 1 ? "extension" : "extensions")} ({activeCount} enabled)"
        : $"已加载 {count} 个扩展插件（{activeCount} 个启用）";

    public static string PluginsStatusEmpty => IsEnglish ? "0 extensions" : "0 个扩展插件";

    public static string MsgConfirmDeletePlugin(string name) => IsEnglish
        ? $"Delete extension \"{name}\"? Files are removed permanently."
        : $"删除扩展插件「{name}」？文件不可恢复。";

    public static string TipPluginToggle(bool isActive) => isActive
        ? (IsEnglish ? "Disable this extension" : "停用此扩展插件")
        : (IsEnglish ? "Enable this extension" : "启用此扩展插件");

    public static string MsgPluginImportSuccessWithHotkey(string name, string hotkey) => IsEnglish
        ? $"Extension \"{name}\" is ready. Hotkey: {hotkey}."
        : $"扩展插件「{name}」已就绪，快捷键 {hotkey}。";

    /// <summary>导入成功但热键被别的软件占用：说的是「导入成功 + 快捷键没生效」，不是失败。</summary>
    public static string MsgPluginImportHotkeyConflict(string name, string hotkey) => IsEnglish
        ? $"Extension \"{name}\" imported, but hotkey {hotkey} is taken by another app. Set a new one in the extension card."
        : $"扩展插件「{name}」已导入，但快捷键 {hotkey} 被其他软件占用，可在卡片里改键。";

    public static string MultiRegionCountBadge(int n) => IsEnglish
        ? $"Selected {n} {(n == 1 ? "snippet" : "snippets")}"
        : $"已选 {n} 段";

    public static string SwitchSessionBadge(int n) => IsEnglish
        ? $"Staged {n} {(n == 1 ? "snippet" : "snippets")}"
        : $"已暂存 {n} 段";

    public static string SwitchSessionTip(string hotkey) => IsEnglish
        ? $"Switch window, then press {hotkey} or click here."
        : $"切到目标窗口，按 {hotkey} 或点此继续。";

    public static string RegionCardTitle(int num, int w, int h) => IsEnglish
        ? $"Snippet #{num} ({w} × {h} px)"
        : $"片段 #{num}（{w} × {h} px）";

    public static string UpdateTitleNew(string ver) => IsEnglish ? $"New version: v{ver}" : $"发现新版本：v{ver}";

    public static string UpdateProgressPercent(int pct) => IsEnglish ? $"Progress: {pct}%" : $"进度：{pct}%";

    public static string AboutVersion(string ver) => IsEnglish ? $"Version: v{ver}" : $"版本：v{ver}";

    public static string MsgAlreadyLatest(string ver) => IsEnglish ? $"Already on the latest version (v{ver})." : $"已是最新版本（v{ver}）。";

    public static string AboutVersionDisplay(string ver) => $"v{ver}";

    public static string MsgHotkeyRegisterFailed(string mods, string key, string cpMods, string cpKey) => IsEnglish
        ? "Could not register the global hotkeys. Change them in Settings."
        : "全局快捷键注册失败，请在设置中修改。";

    // 保留参数签名以兼容既有调用；异常详情不再进入用户可见文案，改由「复制详情」承载
    public static string MsgOcrInitFailed(string ex) => MsgOcrInitFailedShort;
    public static string MsgOcrRecognitionFailed(string ex) => MsgOcrRecognitionFailedShort;
}
