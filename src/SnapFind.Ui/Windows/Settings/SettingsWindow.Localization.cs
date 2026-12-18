using System;

namespace SnapFind
{
    /// <summary>
    /// 设置页的"字典式本地化"兜底：早期硬编码在 XAML/代码里的中文通过
    /// 一张 中文→English 映射表在运行时替换。新代码请直接走 Localization 属性，
    /// 这里只作为历史遗留文案的兜底。
    /// </summary>
    public partial class SettingsWindow
    {

        // 将仍硬编码在 XAML 里的说明性文案在运行时按当前语言替换，保证切换英文后全部英文
        private static readonly System.Collections.Generic.Dictionary<string, string> s_zh2en =
            new System.Collections.Generic.Dictionary<string, string>
        {
            { "通用", "General" },
            { "快捷键", "Hotkeys" },
            { "截图与识别", "Capture & OCR" },
            { "OCR 与语言", "OCR & Language" },
            { "插件", "Extensions" },
            { "扩展插件", "Extensions" },
            { "关于", "About" },
            { "更新", "Updates" },
            { "更新日志", "Release notes" },
            { "版本来自 GitHub 官方 Release，可自选下载源。", "Versions come from GitHub Releases; the download source is selectable." },
            { "官方失败时自动回退到加速镜像", "Official first, switches to the accelerated mirror on timeout" },
            { "检查更新", "Check for updates" },
            { "复制", "Copy" },
            { "打开模型目录", "Open folder" },
            { "无第三方遥测", "No third-party telemetry" },
            { "设置界面语言、默认搜索引擎和结果字号，修改会自动保存。", "Choose the interface language, default search engine and result font size. Changes are saved automatically." },
            { "修改自动保存", "Changes save automatically" },
            { "修改会自动保存", "Changes save automatically" },
            { "界面与默认行为", "Appearance & defaults" },
            { "这些设置只影响本机上的 SnapFind，不会上传或同步。", "These settings apply to this PC only. Nothing is uploaded or synced." },
            { "界面语言", "Language" },
            { "切换后界面立即更新。", "The interface updates immediately." },
            { "简体中文", "Chinese (Simplified)" },
            { "繁體中文", "Traditional Chinese" },
            { "默认搜索引擎", "Default search engine" },
            { "在结果卡片中按 Enter 时使用，默认必应。", "Used when you press Enter in the result card. Defaults to Bing." },
            { "必应", "Bing" },
            { "谷歌", "Google" },
            { "百度", "Baidu" },
            { "结果字号", "Result font size" },
            { "仅作用于结果卡片，不改变 OCR 文本。", "Applies to the result card only. OCR text is unchanged." },
            { "紧凑 · 13px", "Compact · 13px" },
            { "标准 · 14px", "Standard · 14px" },
            { "大号 · 16px", "Large · 16px" },
            { "单击托盘图标", "Tray icon single-click" },
            { "左键单击通知区域图标时的操作，默认无操作。", "Action when left-clicking the tray icon. Defaults to do nothing." },
            { "双击托盘图标", "Tray icon double-click" },
            { "左键双击通知区域图标时的操作，默认截图 OCR。", "Action when double-clicking the tray icon. Defaults to screenshot OCR." },
            { "无操作", "Do nothing" },
            { "显示控制中心", "Show Control Center" },
            { "弹出托盘菜单", "Show tray menu" },
            { "启动与更新", "Startup & updates" },
            { "后台运行与更新检查保持安静：不收集使用数据，更新检查只读取公开版本信息。", "Runs quietly in the background. No usage data is collected; update checks read public version information only." },
            { "开机自动启动", "Start with Windows" },
            { "托盘", "Tray" },
            { "登录后常驻托盘，随时可用全局快捷键呼出。", "Stays in the tray and can be opened with a global hotkey." },
            { "启动时检查更新", "Check for updates on startup" },
            { "联网", "Online" },
            { "默认自动检测：GitHub 优先，失败后回退加速源。", "Default auto-detect: GitHub first, falls back to an accelerator." },
            { "截图、识别文本和设置仅保存在本机；更新检查不会携带识别文本。", "Screenshots, OCR text and settings stay on this PC. Update checks never include OCR text." },
            { "点击按键槽后按下组合键（需含 Ctrl、Alt 或 Shift），按下即生效；Backspace 清除。", "Select a slot and press a combination (Ctrl, Alt or Shift). It applies immediately; Backspace clears it." },
            { "本机全局生效", "Active on this PC" },
            { "全局快捷键", "Global hotkeys" },
            { "组合键需包含 Ctrl、Alt 或 Shift；Backspace / Delete 清除该快捷键，Esc 取消。", "Combinations must include Ctrl, Alt or Shift. Backspace / Delete clears the hotkey; Esc cancels." },
            { "恢复默认", "Reset defaults" },
            { "截图 OCR", "Screenshot OCR" },
            { "从任意窗口框选并识别。", "Select a region in any window and recognize it." },
            { "控制中心", "Control Center" },
            { "打开或关闭设置窗口。", "Opens or closes this settings window." },
            { "如果组合键被其他软件占用，Windows 会阻止注册，SnapFind 会提示你更换。", "If another app owns the combination, Windows blocks it and SnapFind asks you to choose another." },
            { "结果窗口快捷键", "Result window shortcuts" },
            { "仅在结果窗口内生效，不占用全局快捷键。", "Work only inside the result window; they are not global hotkeys." },
            { "Ctrl + C 复制", "Copy (Ctrl + C)" },
            { "复制当前文字并关闭结果卡片", "Copy the text and close the result card" },
            { "搜索", "Search" },
            { "Enter 搜索", "Search (Enter)" },
            { "官方优先，超时自动切换加速源", "Official source first; switches to the mirror when it times out" },
            { "使用默认搜索引擎", "Search with the default search engine" },
            { "控制框选后的自动复制、静默模式与连续框选，并保留原文的多行排版。", "Control auto-copy, silent mode and multi-region capture while preserving the original line layout." },
            { "本地截图与识别", "Local capture & OCR" },
            { "框选行为", "Capture behavior" },
            { "静默模式依赖自动复制；关闭自动复制后会同步停用。", "Silent mode requires auto-copy and is disabled together with it." },
            { "识别后自动复制", "Copy after OCR" },
            { "推荐", "Recommended" },
            { "松开鼠标并识别完成后写入剪贴板。", "Copies the text when capture and OCR finish." },
            { "静默模式", "Silent mode" },
            { "文字直接写入剪贴板，不显示结果卡片。", "Copies the text without opening a result card." },
            { "连续框选", "Multi-region capture" },
            { "多段", "Multi" },
            { "同一屏幕内可框选多段，再统一识别或排序。", "Select several regions on the same screen, then recognize or reorder them." },
            { "识别后自动翻译", "Translate after OCR" },
            { "使用已安装的翻译扩展插件。", "Uses the installed translation extension." },
            { "多行与列表排版", "Line and list layout" },
            { "识别结果遵循原文行序：两行仍是两行，列表项不会被合并。", "OCR keeps the original line order: two lines stay two lines, and list items are not merged." },
            { "始终开启", "Always on" },
            { "框选内容", "Selected region" },
            { "识别结果", "Recognized text" },
            { "行序、换行和列表编号由排版后处理保留；只有原文实际折行时才会换行。", "Line order, line breaks and list numbering are preserved by layout post-processing; lines break only where the source did." },
            { "RapidOCR 内置主模型与 7 个语系模型；PaddleOCR 为可选引擎，运行库需单独下载。", "RapidOCR bundles the main model plus seven script models. PaddleOCR is optional and needs a separate runtime download." },
            { "本地离线识别", "Local offline OCR" },
            { "识别引擎", "OCR engine" },
            { "默认使用 RapidOCR；自动模式按内容路由已安装的语系包，不会静默下载缺失语言。", "Uses RapidOCR by default. Auto mode routes installed language packs by content and never downloads missing languages silently." },
            { "当前使用", "Current" },
            { "内置基础多语言模型，无需下载。", "Bundled multilingual model; no download needed." },
            { "RapidOCR（内置）", "RapidOCR (built-in)" },
            { "PaddleOCR（可选）", "PaddleOCR (optional)" },
            { "PP-OCRv6_small 通用多语言", "PP-OCRv6_small multilingual" },
            { "PP-OCRv6 tiny · 默认", "PP-OCRv6 tiny · Default" },
            { "PP-OCRv6 tiny", "PP-OCRv6 tiny" },
            { "随包内置", "Bundled" },
            { "18,708 字符通用字典 · 约 120 MB · 内置", "18,708-character dictionary · ~120 MB · bundled" },
            { "繁体中文", "Chinese (Traditional)" },
            { "英语", "English" },
            { "日语", "Japanese" },
            { "拉丁语系", "Latin scripts" },
            { "PaddleOCR 高精度引擎", "PaddleOCR high-precision engine" },
            { "可选推理引擎，运行库与模型单独管理，安装后可离线使用。", "Optional high-precision engine. The runtime and models are managed separately and work offline once installed." },
            { "可选组件", "Optional" },
            { "下载源", "Download source" },
            { "模型规格", "Model size" },
            { "运行库状态", "Runtime status" },
            { "未安装", "Not installed" },
            { "下载运行库", "Download runtime" },
            { "取消", "Cancel" },
            { "移除", "Remove" },
            { "安装位置", "Install location" },
            { "扩展插件为可选功能，导入后立即加载，可随时停用或移除。", "Extensions are optional and load immediately after import. Disable or remove them at any time." },
            { "导入扩展插件", "Import extension" },
            { "刷新", "Refresh" },
            { "暂无扩展插件", "No extensions" },
            { "点「导入扩展插件」添加扩展插件，.zip 插件包、插件文件夹均可。", "Use Import extension to add extensions; both .zip plugin packages and plugin folders are supported." },
            { "版本信息、隐私说明、使用指引与运行诊断。", "Version, privacy, usage and runtime diagnostics." },
            { "v0.0.0", "v0.0.0" },
            { "MIT 开源协议", "MIT License" },
            { "框选、识别、复制与检索，全部在本机完成。", "Capture, OCR, copy and search all run on this PC." },
            { "OCR 本地运行", "OCR runs locally" },
            { "截图不上传", "Screenshots stay local" },
            { "GitHub 仓库", "GitHub repository" },
            { "官方网站", "Website" },
            { "问题反馈", "Send feedback" },
            { "运行环境与诊断", "Runtime & diagnostics" },
            { "反馈问题时复制诊断报告（不含截图或识别文本）。", "Copy the report when reporting an issue. It excludes screenshots and OCR text." },
            { "环境正常", "Normal" },
            { "系统架构", "System architecture" },
            { "运行时", "Runtime" },
            { "推理方式", "Inference" },
            { "本地 ONNX", "Local ONNX" },
            { "硬件加速", "Hardware acceleration" },
            { "DirectML 可用", "DirectML available" },
            { "模型目录", "Model folder" },
            { "配置目录", "Config folder" },
            { "用户 AppData", "User AppData" },
            { "复制诊断报告", "Copy report" },
            { "清空日志", "Clear logs" },
            { "打开配置目录", "Open config folder" },
            { "当前通道：稳定版", "Channel: Stable" },
            { "立即检查", "Check now" },
            { "有未保存的修改", "Unsaved changes" },
            { "已保存", "Saved" },
            { "登录 Windows 后自动运行，可随时用快捷键呼出。", "Starts automatically at Windows sign-in. Open it anytime with a hotkey." },
            { "翻译窗口", "Translation window" },
            { "由翻译插件提供，未安装时不可用。", "Provided by the translation extension; unavailable if not installed." },
            { "控制框选后的自动复制、静默模式与连续框选，并保留原文的行序与列表排版。", "Control auto-copy, silent mode and multi-region capture while preserving the original line order and list layout." },
            { "多区框选预览", "Multi-region preview" },
            { "选区按添加顺序编号，识别前可调整顺序或删除。", "Regions are numbered in the order they were added. Reorder or delete them before recognizing." },
            { "已选 3 段", "3 regions selected" },
            { "当前框选 3 段，识别顺序为 1 → 2 → 3。", "3 regions selected; recognition order is 1 → 2 → 3." },
            { "拖动可继续追加 · Ctrl + Z 撤销 · Esc 取消", "Drag to add more · Ctrl + Z undo · Esc cancel" },
            { "语系模型", "Script models" },
            { "控制框选后的自动复制、不显示结果卡片与连续框选，并保留原文的行序与列表排版。", "Control auto-copy, hide-result-card and multi-region capture while preserving the original line order and list layout." },
            { "不显示结果卡片依赖自动复制；关闭自动复制后会同步停用。", "Hiding the result card requires auto-copy and is disabled together with it." },
            { "框选后直接复制", "Copy after capture" },
            { "基础包已覆盖中文、英文、日文和拉丁语系；其余语系单独安装，自动路由按内容调用。", "The base pack covers Chinese, English, Japanese and Latin scripts. Other packs install separately and are used by auto-routing." },
            { "已内置 0 个", "0 bundled" },
            { "西里尔语系", "Cyrillic" },
            { "俄语、乌克兰语、保加利亚语等 · RapidOCR", "Russian, Ukrainian, Bulgarian and more · RapidOCR" },
            { "约 14 MB", "~14 MB" },
            { "安装", "Install" },
            { "韩语", "Korean" },
            { "韩文与常见混排文本 · RapidOCR", "Korean and common mixed text · RapidOCR" },
            { "约 13 MB", "~13 MB" },
            { "阿拉伯语系", "Arabic" },
            { "阿拉伯语、波斯语等从右向左文本 · RapidOCR", "Arabic, Persian and other RTL text · RapidOCR" },
            { "约 15 MB", "~15 MB" },
            { "天城文语系", "Devanagari" },
            { "印地语、马拉地语、尼泊尔语等 · RapidOCR", "Hindi, Marathi, Nepali and more · RapidOCR" },
            { "约 16 MB", "~16 MB" },
            { "泰语", "Thai" },
            { "泰文与拉丁字母混排 · RapidOCR", "Thai and Latin mixed text · RapidOCR" },
            { "希腊语", "Greek" },
            { "现代希腊文与常见符号 · RapidOCR", "Modern Greek and common symbols · RapidOCR" },
            { "约 12 MB", "~12 MB" },
            { "扩展插件为可选功能，导入后立即加载，可随时停用或移除；基础截图与 OCR 不依赖插件。", "Extensions are optional. They load immediately after import and can be disabled or removed; core capture and OCR never depend on them." },
            { "本地插件架构", "Local plugin architecture" },
            { "模型只从清单声明的地址下载，校验大小与 SHA256 后才会进入正式目录；", "Models are downloaded only from manifest-declared URLs and enter the official folder after size and SHA256 verification; " },
            { "基础截图与 OCR 不依赖任何插件或外部服务。", "core capture and OCR do not depend on any plugin or external service." },
            { "Ctrl + T 翻译", "Translate (Ctrl + T)" },
            { "用翻译插件翻译当前文字", "Translate the text with the translation extension" },
            { "PP-OCRv6 通用多语言", "PP-OCRv6 multilingual" },
            { "环境状态", "Status" },
        };

        private void ApplyHardcodedLocalization()
        {
            try
            {
                System.Collections.Generic.Dictionary<string, string> map;
                if (Localization.IsEnglish)
                {
                    map = s_zh2en;
                }
                else
                {
                    map = new System.Collections.Generic.Dictionary<string, string>();
                    foreach (var kv in s_zh2en) { if (!map.ContainsKey(kv.Value)) map[kv.Value] = kv.Key; }
                }
                WalkLocalize(this, map);
            }
            catch (Exception ex) { try { DiagLog.Error("Localization", "hardcoded map failed", ex); } catch { } }
        }

        private static void WalkLocalize(System.Windows.DependencyObject d, System.Collections.Generic.Dictionary<string, string> map)
        {
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                if (child is System.Windows.Controls.TextBlock tb)
                {
                    if (!string.IsNullOrEmpty(tb.Text) && map.TryGetValue(tb.Text, out var nt)) tb.Text = nt;
                }
                else if (child is System.Windows.Controls.ContentControl cc && cc.Content is string cs)
                {
                    if (map.TryGetValue(cs, out var nc)) cc.Content = nc;
                }

                // 下拉项不在可视树里（弹层未展开时不会被 WalkLocalize 碰到），
                // 所以必须单独遍历 Items，否则关闭状态的下拉/切语言后会残留旧语言文案。
                if (child is System.Windows.Controls.ItemsControl itemsControl)
                {
                    try
                    {
                        foreach (object? entry in itemsControl.Items)
                        {
                            if (entry is System.Windows.Controls.ComboBoxItem comboItem &&
                                comboItem.Content is string comboText &&
                                map.TryGetValue(comboText, out var localizedComboText))
                            {
                                comboItem.Content = localizedComboText;
                            }
                        }
                    }
                    catch { }
                }

                WalkLocalize(child, map);
            }
        }
    }
}
