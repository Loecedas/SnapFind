using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Microsoft.Win32;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;

namespace SnapFind
{
    public partial class SettingsWindow : Window
    {
        private string _recordedModifiers = "";
        private string _recordedKey = "";
        private string _recordedControlPanelModifiers = "";
        private string _recordedControlPanelKey = "";
        private int _saveFeedbackVersion = 0;
        private bool _isApplyingSettings;
        private bool _modelPacksSubscribed;
        // 语系模型存储位置相关状态：程序目录可写性按引擎缓存；目录选择器防重入。
        private readonly Dictionary<ModelPackEngine, bool> _programRootWritable = new Dictionary<ModelPackEngine, bool>();
        private bool _packStoragePickerOpen;

        // === 自动保存（去抖）状态 ===
        // 唯一的一套机制：改动 → 220ms 去抖 → ApplyAndSaveSettingsAsync。
        // _dirtyVersion/_appliedVersion 用于发现“保存过程中用户又改了”，避免改动被静默丢掉。
        private System.Windows.Threading.DispatcherTimer? _autoSaveDebounce;
        private bool _suppressDirtyTracking;
        private int _dirtyVersion;
        private int _appliedVersion;

        // === Cached theme brushes + styles for plugin cards (snapfind-fix-flicker)
        // These are populated once at Window_Loaded by RefreshThemeBridge() so that
        // BuildPluginCard() never has to call FindResource per element per redraw.
        private System.Windows.Media.Brush _brushText = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushSubText = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushInputBg = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushInputFg = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushInputBorder = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushHoverBg = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushWindowBorder = System.Windows.Media.Brushes.Transparent;
        private System.Windows.Media.Brush _brushWindowBg = System.Windows.Media.Brushes.Transparent;

        // Frozen accent brushes for plugin list badges. Frozen once, thread-safe.
        private static readonly System.Windows.Media.Brush s_brushBgActive = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 0, 103, 192)));
        private static readonly System.Windows.Media.Brush s_brushBdActive = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(60, 0, 103, 192)));
        private static readonly System.Windows.Media.Brush s_brushBgInactive = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 128, 134, 139)));
        private static readonly System.Windows.Media.Brush s_brushBdInactive = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 128, 134, 139)));
        private static readonly System.Windows.Media.Brush s_brushTypeBg = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 0, 103, 192)));
        private static readonly System.Windows.Media.Brush s_brushTypeBd = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(80, 0, 103, 192)));
        private static readonly System.Windows.Media.Brush s_brushTypeFg = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 103, 192)));
        private static readonly System.Windows.Media.Brush s_brushStatusOnBg = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 46, 125, 50)));
        private static readonly System.Windows.Media.Brush s_brushStatusOnBd = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 46, 125, 50)));
        private static readonly System.Windows.Media.Brush s_brushStatusOnFg = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(46, 125, 50)));
        private static readonly System.Windows.Media.Brush s_brushStatusOffBg = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(25, 128, 134, 139)));
        private static readonly System.Windows.Media.Brush s_brushStatusOffBd = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(70, 128, 134, 139)));
        private static readonly System.Windows.Media.Brush s_brushStatusOffFg = FreezeBrush(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(128, 134, 139)));

        private static readonly (string Name, string Code)[] s_supportedTargetLanguages = new[]
        {
            ("自动检测", "auto"),
            ("简体中文", "zh-CN"),
            ("繁体中文", "zh-TW"),
            ("英语", "en"),
            ("日语", "ja"),
            ("韩语", "ko"),
            ("法语", "fr"),
            ("德语", "de"),
            ("俄语", "ru"),
            ("西班牙语", "es"),
            ("意大利语", "it"),
            ("葡萄牙语", "pt"),
            ("阿拉伯语", "ar"),
            ("越南语", "vi"),
            ("泰语", "th")
        };

        private static string GetTargetLanguageDisplayName(string code) => code switch
        {
            "auto" => Localization.IsEnglish ? "Auto Detect" : "自动检测",
            "zh-CN" => Localization.IsEnglish ? "Simplified Chinese" : "简体中文",
            "zh-TW" => Localization.IsEnglish ? "Traditional Chinese" : "繁体中文",
            "en" => Localization.IsEnglish ? "English" : "英语",
            "ja" => Localization.IsEnglish ? "Japanese" : "日语",
            "ko" => Localization.IsEnglish ? "Korean" : "韩语",
            "fr" => Localization.IsEnglish ? "French" : "法语",
            "de" => Localization.IsEnglish ? "German" : "德语",
            "ru" => Localization.IsEnglish ? "Russian" : "俄语",
            "es" => Localization.IsEnglish ? "Spanish" : "西班牙语",
            "it" => Localization.IsEnglish ? "Italian" : "意大利语",
            "pt" => Localization.IsEnglish ? "Portuguese" : "葡萄牙语",
            "ar" => Localization.IsEnglish ? "Arabic" : "阿拉伯语",
            "vi" => Localization.IsEnglish ? "Vietnamese" : "越南语",
            "th" => Localization.IsEnglish ? "Thai" : "泰语",
            _ => code
        };

        private static System.Windows.Media.Brush FreezeBrush(System.Windows.Media.Brush b)
        {
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private Style _styleModernButton = null!;
        private Style _stylePrimaryButton = null!;
        private Style _styleDangerButton = null!;
        private ControlTemplate _tplComboBox = null!;

        private static readonly HttpClient SharedHttpClient = new HttpClient();

        private static bool VerifyFileIntegrity(string filePath)
        {
            if (!File.Exists(filePath)) return false;
            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Length < 1024 * 1024)
            {
                return false;
            }
            using var stream = File.OpenRead(filePath);
            var hashBytes = SHA256.HashData(stream);
            return hashBytes != null && hashBytes.Length == 32;
        }

        /// <summary>
        /// 下载后真校验：按所选下载源拉 Release 的 SHA256SUMS.txt 比对 SHA-256。
        /// 不一致 / 无法校验则删除文件、不执行。
        /// </summary>
        private async Task<bool> VerifyDownloadedPackageAsync(string filePath)
        {
            if (!VerifyFileIntegrity(filePath)) return false;

            string fileName = Path.GetFileName(filePath);
            string? sumsUrl = _releaseInfo?.Sha256SumsUrl;
            if (string.IsNullOrWhiteSpace(sumsUrl))
            {
                try { DiagLog.Error("Update", "Release has no checksum information; refusing to install unverified package"); } catch { }
                return false;
            }

            string expected;
            try
            {
                using var client = UpdateHelper.CreateClient(TimeSpan.FromSeconds(15));
                string? sums = await UpdateHelper.TryDownloadTextAsync(
                    client, sumsUrl, CancellationToken.None, ConfigManager.Current.UpdateDownloadSource);

                if (string.IsNullOrWhiteSpace(sums))
                {
                    try { DiagLog.Error("Update", "Checksum list unavailable; refusing to install unverified package"); } catch { }
                    return false;
                }

                expected = UpdateHelper.FindSha256For(sums, fileName) ?? "";
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Update", "Checksum verification failed; refusing to install unverified package", ex); } catch { }
                return false;
            }

            if (string.IsNullOrWhiteSpace(expected))
            {
                try { DiagLog.Error("Update", $"No checksum entry for {fileName}; refusing to install unverified package"); } catch { }
                return false;
            }

            string actual = await UpdateHelper.ComputeSha256Async(filePath, CancellationToken.None);
            if (string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                try { DiagLog.Info("Update", "SHA-256 verified"); } catch { }
                return true;
            }

            try { DiagLog.Error("Update", $"SHA-256 mismatch; expected={expected} actual={actual}"); } catch { }
            try { File.Delete(filePath); } catch { }
            return false;
        }

        // Updater / optional runtime state
        private GitHubRelease? _releaseInfo;
        private CancellationTokenSource? _cts;
        private CancellationTokenSource? _paddleInstallCts;
        // 最近一次 Paddle 下载是否由用户主动取消：用于区分「取消」与「失败」，取消时不再提示保存失败
        private bool _paddleInstallCancelled;
        private bool _isDownloading = false;

        /// <summary>当前 Paddle 安装阶段（显式状态；由 CTS/取消标志推导，不改变现有流程）。</summary>
        public PaddleInstallPhase PaddlePhase =>
            _paddleInstallCts == null
                ? PaddleInstallPhase.Idle
                : (_paddleInstallCancelled ? PaddleInstallPhase.Cancelling : PaddleInstallPhase.Downloading);

        /// <summary>当前更新下载阶段（显式状态；外部只读）。</summary>
        public UpdateDownloadPhase UpdatePhase =>
            _isDownloading ? UpdateDownloadPhase.Downloading : UpdateDownloadPhase.Idle;
        private string _currentActiveTab = "general";

        /// <summary>最近一次做过入场动画的面板，用于“同一个面板不重复播”。</summary>
        private FrameworkElement? _lastEntrancePanel;
        private bool _isInitializing = true;

        // 插件 OCR 引擎：程序化选中/恢复时不重复弹隐私确认。
        private bool _suppressOcrEngineConsent;

        // 通用 Tab 已拆到 GeneralTab.xaml：这里用属性转发，保证原有逻辑零改动。
        private System.Windows.Controls.ComboBox LanguageComboBox => GeneralTab.LanguageComboBox;
        private System.Windows.Controls.ComboBox SearchEngineComboBox => GeneralTab.SearchEngineComboBox;
        private System.Windows.Controls.ComboBox ResultFontSizeComboBox => GeneralTab.ResultFontSizeComboBox;
        private System.Windows.Controls.CheckBox AutoStartCheckBox => GeneralTab.AutoStartCheckBox;
        private System.Windows.Controls.CheckBox AutoCheckUpdateCheckBox => GeneralTab.AutoCheckUpdateCheckBox;
        private System.Windows.Controls.TextBlock LabelLanguageText => GeneralTab.LabelLanguageText;
        private System.Windows.Controls.TextBlock TipClientLanguageText => GeneralTab.TipClientLanguageText;
        private System.Windows.Controls.TextBlock LabelSearchEngineText => GeneralTab.LabelSearchEngineText;
        private System.Windows.Controls.TextBlock TipEnterToTriggerText => GeneralTab.TipEnterToTriggerText;
        private System.Windows.Controls.TextBlock LabelResultFontSizeText => GeneralTab.LabelResultFontSizeText;
        private System.Windows.Controls.TextBlock TipFontScalingText => GeneralTab.TipFontScalingText;
        private System.Windows.Controls.TextBlock LabelAutoStartTitleText => GeneralTab.LabelAutoStartTitleText;
        private System.Windows.Controls.TextBlock LabelAutoStartDescText => GeneralTab.LabelAutoStartDescText;
        private System.Windows.Controls.TextBlock LabelCheckUpdateTitleText => GeneralTab.LabelCheckUpdateTitleText;
        private System.Windows.Controls.TextBlock LabelCheckUpdateDescText => GeneralTab.LabelCheckUpdateDescText;


        // 其余 Tab 已拆到 UserControl：属性转发保持原逻辑零改动。
        private System.Windows.Controls.Border ControlPanelSlotBorder => HotkeysTab.ControlPanelSlotBorder;
        private System.Windows.Controls.StackPanel ControlPanelKeycapsPanel => HotkeysTab.ControlPanelKeycapsPanel;
        private System.Windows.Controls.TextBox HotkeyTextBox => HotkeysTab.HotkeyTextBox;
        private System.Windows.Controls.TextBlock BadgeTrayActionText => HotkeysTab.BadgeTrayActionText;
        private System.Windows.Controls.TextBox ControlPanelHotkeyTextBox => HotkeysTab.ControlPanelHotkeyTextBox;
        private System.Windows.Controls.Border ScreenshotSlotBorder => HotkeysTab.ScreenshotSlotBorder;
        private System.Windows.Controls.TextBlock ControlPanelActionText => HotkeysTab.ControlPanelActionText;
        private System.Windows.Controls.TextBlock CardHotkeysDescText => HotkeysTab.CardHotkeysDescText;
        private System.Windows.Controls.Button BtnResetHotkeys => HotkeysTab.BtnResetHotkeys;
        private System.Windows.Controls.TextBlock LabelScreenshotHotkeyText => HotkeysTab.LabelScreenshotHotkeyText;
        private System.Windows.Controls.StackPanel ScreenshotKeycapsPanel => HotkeysTab.ScreenshotKeycapsPanel;
        private System.Windows.Controls.TextBlock CardHotkeysTitleText => HotkeysTab.CardHotkeysTitleText;
        private System.Windows.Controls.TextBlock ScreenshotActionText => HotkeysTab.ScreenshotActionText;
        private System.Windows.Controls.TextBlock BadgeScreenshotActionText => HotkeysTab.BadgeScreenshotActionText;
        private System.Windows.Controls.TextBlock LabelControlPanelHotkeyText => HotkeysTab.LabelControlPanelHotkeyText;
        private System.Windows.Controls.TextBlock BtnResetHotkeysText => HotkeysTab.BtnResetHotkeysText;
        private System.Windows.Controls.CheckBox AutoTranslateOcrCheckBox => CaptureTab.AutoTranslateOcrCheckBox;
        private System.Windows.Controls.TextBlock LabelMultiRegionTitleText => CaptureTab.LabelMultiRegionTitleText;
        private System.Windows.Controls.TextBlock LabelDoNotOpenEditDescText => CaptureTab.LabelDoNotOpenEditDescText;
        private System.Windows.Controls.TextBlock LabelMultiRegionDescText => CaptureTab.LabelMultiRegionDescText;
        private System.Windows.Controls.CheckBox MultiRegionCheckBox => CaptureTab.MultiRegionCheckBox;
        private System.Windows.Controls.TextBlock CardCaptureDescText => CaptureTab.CardCaptureDescText;
        private System.Windows.Controls.TextBlock SampleSelectedText => CaptureTab.SampleSelectedText;
        private System.Windows.Controls.TextBlock SampleRecognizedText => CaptureTab.SampleRecognizedText;
        private System.Windows.Controls.Button BtnOpenModelsDir => OcrTab.BtnOpenModelsDir;
        private System.Windows.Controls.TextBlock TipOcrModelSizeText => OcrTab.TipOcrModelSizeText;
        private System.Windows.Controls.Button BtnOpenReleaseNotes => AboutTab.BtnOpenReleaseNotes;
        private System.Windows.Controls.TextBlock LabelAutoTranslateOcrDescText => CaptureTab.LabelAutoTranslateOcrDescText;
        private System.Windows.Controls.TextBlock LabelAutoTranslateOcrTitleText => CaptureTab.LabelAutoTranslateOcrTitleText;
        private System.Windows.Controls.CheckBox DoNotOpenEditWindowCheckBox => CaptureTab.DoNotOpenEditWindowCheckBox;
        private System.Windows.Controls.TextBlock CardCaptureTitleText => CaptureTab.CardCaptureTitleText;
        private System.Windows.Controls.TextBlock LabelAutoCopyTitleText => CaptureTab.LabelAutoCopyTitleText;
        private System.Windows.Controls.CheckBox AutoCopyCheckBox => CaptureTab.AutoCopyCheckBox;
        private System.Windows.Controls.TextBlock LabelAutoCopyDescText => CaptureTab.LabelAutoCopyDescText;
        private System.Windows.Controls.Border AutoTranslateOcrRow => CaptureTab.AutoTranslateOcrRow;
        private System.Windows.Controls.TextBlock LabelDoNotOpenEditTitleText => CaptureTab.LabelDoNotOpenEditTitleText;
        private System.Windows.Controls.ComboBox PaddleDownloadSourceComboBox => OcrTab.PaddleDownloadSourceComboBox;
        private System.Windows.Controls.TextBlock BasePackageTitleText => OcrTab.BasePackageTitleText;
        private System.Windows.Controls.TextBlock LabelPaddleSourceText => OcrTab.LabelPaddleSourceText;
        private System.Windows.Controls.TextBlock PackStorageNoticeText => OcrTab.PackStorageNoticeText;
        private System.Windows.Controls.TextBlock CardEngineDescText => OcrTab.CardEngineDescText;
        private System.Windows.Controls.TextBlock TipPaddleSourceText => OcrTab.TipPaddleSourceText;
        private System.Windows.Controls.TextBlock ChipLangJaText => OcrTab.ChipLangJaText;
        private System.Windows.Controls.Border PaddleSourceRow => OcrTab.PaddleSourceRow;
        private System.Windows.Controls.TextBlock LabelOcrEngineText => OcrTab.LabelOcrEngineText;
        private System.Windows.Controls.TextBlock ChipLangLatinText => OcrTab.ChipLangLatinText;
        private System.Windows.Controls.TextBlock LangPacksSummaryText => OcrTab.LangPacksSummaryText;
        private System.Windows.Controls.ProgressBar PaddleDownloadProgressBar => OcrTab.PaddleDownloadProgressBar;
        private System.Windows.Controls.TextBlock TipPpOcrEngineText => OcrTab.TipPpOcrEngineText;
        private System.Windows.Controls.Border PaddleInstallRow => OcrTab.PaddleInstallRow;
        private System.Windows.Controls.TextBlock ChipLangEnText => OcrTab.ChipLangEnText;
        private System.Windows.Controls.TextBlock BasePackageMetaText => OcrTab.BasePackageMetaText;
        private System.Windows.Controls.ComboBox OcrEngineComboBox => OcrTab.OcrEngineComboBox;
        private System.Windows.Controls.TextBlock LabelPaddlePathText => OcrTab.LabelPaddlePathText;
        private System.Windows.Controls.ComboBoxItem OcrEngineItemRapid => OcrTab.OcrEngineItemRapid;
        private System.Windows.Controls.ComboBoxItem OcrEngineItemPaddle => OcrTab.OcrEngineItemPaddle;
        private System.Windows.Controls.TextBlock LabelOcrModelText => OcrTab.LabelOcrModelText;
        private System.Windows.Controls.TextBlock ChipLangZhText => OcrTab.ChipLangZhText;
        private System.Windows.Controls.ItemsControl OcrScriptPacksHost => OcrTab.OcrScriptPacksHost;
        private System.Windows.Controls.TextBlock LangPacksDescText => OcrTab.LangPacksDescText;
        private System.Windows.Controls.TextBlock ChipLangZhHantText => OcrTab.ChipLangZhHantText;
        private System.Windows.Controls.TextBlock PaddleStatusText => OcrTab.PaddleStatusText;
        private System.Windows.Controls.Button PaddleInstallButton => OcrTab.PaddleInstallButton;
        private System.Windows.Controls.Button PaddleRemoveButton => OcrTab.PaddleRemoveButton;
        private System.Windows.Controls.TextBlock LabelPaddleStatusText => OcrTab.LabelPaddleStatusText;
        private System.Windows.Controls.Border PaddleOptionsPanel => OcrTab.PaddleOptionsPanel;
        private System.Windows.Controls.TextBlock CardEngineTitleText => OcrTab.CardEngineTitleText;
        private System.Windows.Controls.TextBlock PaddlePathText => OcrTab.PaddlePathText;
        private System.Windows.Controls.Button PaddleCancelButton => OcrTab.PaddleCancelButton;
        private System.Windows.Controls.Button BtnChangePackStorage => OcrTab.BtnChangePackStorage;
        private System.Windows.Controls.ComboBox OcrModelComboBox => OcrTab.OcrModelComboBox;
        private System.Windows.Controls.TextBlock PaddleInstallProgressText => OcrTab.PaddleInstallProgressText;
        private System.Windows.Controls.Button BtnOpenPluginFolder => PluginsTab.BtnOpenPluginFolder;
        private System.Windows.Controls.TextBlock PluginsDescText => PluginsTab.PluginsDescText;
        private System.Windows.Controls.TextBlock BtnOpenPluginFolderText => PluginsTab.BtnOpenPluginFolderText;
        private System.Windows.Controls.ItemsControl PluginsItemsHost => PluginsTab.PluginsItemsHost;
        private System.Windows.Controls.TextBlock BtnRefreshPluginsText => PluginsTab.BtnRefreshPluginsText;
        private System.Windows.Controls.TextBlock BtnImportPluginText => PluginsTab.BtnImportPluginText;
        private System.Windows.Controls.TextBlock PluginsEmptyDescText => PluginsTab.PluginsEmptyDescText;
        private System.Windows.Controls.Border PluginsEmptyStateBorder => PluginsTab.PluginsEmptyStateBorder;
        private System.Windows.Controls.Border PluginsNoticeBorder => PluginsTab.PluginsNoticeBorder;
        private System.Windows.Controls.TextBlock PluginsNoticeText => PluginsTab.PluginsNoticeText;
        private System.Windows.Controls.Button BtnImportPlugin => PluginsTab.BtnImportPlugin;
        private System.Windows.Controls.TextBlock PluginsEmptyTitleText => PluginsTab.PluginsEmptyTitleText;
        private System.Windows.Controls.TextBlock PluginsTitleText => PluginsTab.PluginsTitleText;
        private System.Windows.Controls.Button BtnRefreshPlugins => PluginsTab.BtnRefreshPlugins;
        private System.Windows.Controls.TextBlock PluginsStatusText => PluginsTab.PluginsStatusText;
        private System.Windows.Controls.TextBlock AboutTagPrivacyText => AboutTab.AboutTagPrivacyText;
        private System.Windows.Controls.ComboBox UpdateSourceCombo => AboutTab.UpdateSourceCombo;
        private System.Windows.Controls.TextBlock AboutBentoDiagTitleText => AboutTab.AboutBentoDiagTitleText;
        private System.Windows.Controls.TextBlock AboutDiagSystemArchText => AboutTab.AboutDiagSystemArchText;
        private System.Windows.Controls.TextBlock UpdateSubMetaText => AboutTab.UpdateSubMetaText;
        private System.Windows.Controls.Button BtnCopyDiagButton => AboutTab.BtnCopyDiagButton;
        private System.Windows.Controls.TextBlock ProgressPercentText => AboutTab.ProgressPercentText;
        private System.Windows.Controls.TextBlock AboutDiagInferenceLabel => AboutTab.AboutDiagInferenceLabel;
        private System.Windows.Controls.TextBlock UpdateStatusReadyText => AboutTab.UpdateStatusReadyText;
        private System.Windows.Controls.TextBlock AboutDiagRuntimeText => AboutTab.AboutDiagRuntimeText;
        private System.Windows.Controls.TextBlock AboutBentoDiagBadgeText => AboutTab.AboutBentoDiagBadgeText;
        private System.Windows.Controls.TextBlock AboutTagOfflineText => AboutTab.AboutTagOfflineText;
        private System.Windows.Controls.TextBlock AboutDiagRuntimeLabel => AboutTab.AboutDiagRuntimeLabel;
        private System.Windows.Controls.Button BtnCheckUpdateNow => AboutTab.BtnCheckUpdateNow;
        private System.Windows.Controls.TextBlock UpdateReleaseNotesTitleText => AboutTab.UpdateReleaseNotesTitleText;
        private System.Windows.Controls.TextBlock UpdatePortableBadgeText => AboutTab.UpdatePortableBadgeText;
        private System.Windows.Controls.TextBlock AboutIntroContentText => AboutTab.AboutIntroContentText;
        private System.Windows.Controls.TextBlock UpdateSilentCheckText => AboutTab.UpdateSilentCheckText;
        private System.Windows.Controls.TextBlock BtnCheckUpdateNowText => AboutTab.BtnCheckUpdateNowText;
        private System.Windows.Controls.TextBlock AboutDiagModelsDirText => AboutTab.AboutDiagModelsDirText;
        private System.Windows.Controls.TextBlock ProgressBytesText => AboutTab.ProgressBytesText;
        private System.Windows.Controls.TextBlock AboutDiagSystemArchLabel => AboutTab.AboutDiagSystemArchLabel;
        private System.Windows.Controls.Button DownloadButton => AboutTab.DownloadButton;
        private System.Windows.Controls.Button BtnOpenConfigDirButton => AboutTab.BtnOpenConfigDirButton;
        private System.Windows.Controls.ProgressBar DownloadProgressBar => AboutTab.DownloadProgressBar;
        private System.Windows.Controls.TextBlock AboutDiagConfigPathLabel => AboutTab.AboutDiagConfigPathLabel;
        private System.Windows.Controls.Border AboutDiagBadgeBorder => AboutTab.AboutDiagBadgeBorder;
        private System.Windows.Controls.TextBlock UpdateChannelStableText => AboutTab.UpdateChannelStableText;
        private System.Windows.Controls.TextBlock AboutIntroTitleText => AboutTab.AboutIntroTitleText;
        private System.Windows.Controls.TextBlock AboutBrandTitleText => AboutTab.AboutBrandTitleText;
        private System.Windows.Controls.TextBlock AboutDiagHwAccelLabel => AboutTab.AboutDiagHwAccelLabel;
        private System.Windows.Controls.TextBlock NotificationTitleText => AboutTab.NotificationTitleText;
        private System.Windows.Controls.StackPanel ChangelogPanel => AboutTab.ChangelogPanel;
        private System.Windows.Controls.TextBlock AboutDiagConfigPathText => AboutTab.AboutDiagConfigPathText;
        private System.Windows.Controls.StackPanel ProgressPanel => AboutTab.ProgressPanel;
        private System.Windows.Controls.Button IgnoreButton => AboutTab.IgnoreButton;
        private System.Windows.Controls.Button BtnToggleReleaseNotes => AboutTab.BtnToggleReleaseNotes;
        private System.Windows.Controls.TextBlock AboutDiagHwAccelText => AboutTab.AboutDiagHwAccelText;
        private System.Windows.Controls.TextBlock AboutDiagInferenceText => AboutTab.AboutDiagInferenceText;
        private System.Windows.Controls.TextBlock AboutVersionText => AboutTab.AboutVersionText;
        private System.Windows.Controls.TextBlock AboutDiagModelsDirLabel => AboutTab.AboutDiagModelsDirLabel;
        public SettingsWindow() : this("settings", null)
        {
        }

        public SettingsWindow(string activeTab, GitHubRelease? releaseInfo = null)
        {
            InitializeComponent();
            _currentActiveTab = NormalizeTab(activeTab);
            _releaseInfo = releaseInfo;
            LoadSettingsConfig();
            SelectTab(_currentActiveTab);
            ApplyLocalization();

            // 窗口进场：只淡入、不缩放。大尺寸窗口缩放会让整页文字逐帧重绘，观感反而变差。
            Motion.AnimateWindowIn(this, fromScale: 1.0);
        }

        private static string NormalizeTab(string? tabName) => tabName switch
        {
            "settings" => "general",
            "notifications" or "updates" => "about",
            "general" or "hotkeys" or "capture" or "ocr" or "plugins" or "about" => tabName,
            _ => "general"
        };

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        private const int GWL_STYLE = -40;
        private const int WS_MAXIMIZEBOX = 0x00010000;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MINMAXINFO { public POINT ptReserved; public POINT ptMaxSize; public POINT ptMaxPosition; public POINT ptMinTrackSize; public POINT ptMaxTrackSize; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
        private const int WM_GETMINMAXINFO = 0x0024;

        private IntPtr WndProc_MinMax(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_GETMINMAXINFO)
            {
                var mmi = (MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(MINMAXINFO))!;
                IntPtr monitor = MonitorFromWindow(hwnd, 2);
                if (monitor != IntPtr.Zero)
                {
                    var mi = new MONITORINFO();
                    mi.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO));
                    if (GetMonitorInfo(monitor, ref mi))
                    {
                        mmi.ptMaxPosition.X = mi.rcWork.Left - mi.rcMonitor.Left;
                        mmi.ptMaxPosition.Y = mi.rcWork.Top - mi.rcMonitor.Top;
                        mmi.ptMaxSize.X = mi.rcWork.Right - mi.rcWork.Left;
                        mmi.ptMaxSize.Y = mi.rcWork.Bottom - mi.rcWork.Top;
                        double scale = 1.0;
                        try { scale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX; } catch { }
                        mmi.ptMinTrackSize.X = (int)Math.Ceiling((MinWidth > 0 ? MinWidth : 1120) * scale);
                        mmi.ptMinTrackSize.Y = (int)Math.Ceiling((MinHeight > 0 ? MinHeight : 740) * scale);
                        System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, true);
                        handled = true;
                    }
                }
            }
            return IntPtr.Zero;
        }

        private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void Window_StateChanged(object? sender, EventArgs e)
        {
            bool maximized = WindowState == WindowState.Maximized;
            if (MaximizeIconPath != null)
            {
                object? geometry = FindResource(maximized ? "GeoRestore" : "GeoMaximize");
                if (geometry is System.Windows.Media.Geometry glyph)
                {
                    MaximizeIconPath.Data = glyph;
                }
            }
            if (MaximizeButton != null)
            {
                MaximizeButton.ToolTip = maximized
                    ? Localization.BtnRestoreWindow
                    : Localization.BtnMaximizeWindow;
            }
        }


        private void ApplyAdaptiveResponsiveSize()
        {
            try
            {
                // 优先用“窗口所在显示器”的工作区（物理像素→DIP），多屏/不同 DPI 正确；取不到再退回主屏。
                System.Windows.Rect workArea;
                try
                {
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        var scr = System.Windows.Forms.Screen.FromHandle(hwnd);
                        var wa = scr.WorkingArea;
                        var dpi = VisualTreeHelper.GetDpi(this);
                        workArea = new System.Windows.Rect(wa.Left / dpi.DpiScaleX, wa.Top / dpi.DpiScaleY, wa.Width / dpi.DpiScaleX, wa.Height / dpi.DpiScaleY);
                    }
                    else { workArea = SystemParameters.WorkArea; }
                }
                catch { workArea = SystemParameters.WorkArea; }
                if (workArea.Width <= 0 || workArea.Height <= 0) return;

                // 默认尺寸随工作区自适应：宽 55%（640–1120），高 75%（480–740），居中。
                // 小屏打开就是合适尺寸，不再固定 1120×740 溢出屏幕。
                double targetWidth = WindowMetrics.ComputeDefaultWidth(workArea.Width);
                double targetHeight = WindowMetrics.ComputeDefaultHeight(workArea.Height);
                targetWidth = Math.Min(targetWidth, workArea.Width);
                targetHeight = Math.Min(targetHeight, workArea.Height);
                Width = targetWidth;
                Height = targetHeight;
                Left = workArea.Left + Math.Max(0, (workArea.Width - targetWidth) / 2.0);
                Top = workArea.Top + Math.Max(0, (workArea.Height - targetHeight) / 2.0);
                ApplyResponsiveLayout(targetWidth);
            }
            catch { }
        }

        private void ApplyMinimumWindowSize()
        {
            try
            {
                if (MinWidth < 820) MinWidth = 820;
                if (MinHeight < 600) MinHeight = 600;
            }
            catch { }
        }

        /// <summary>
        /// 响应式布局（网页式断点）：
        /// 宽屏 = 原来的边距；窄屏 = 先收留白（左右 36/24 → 16），把空间让给文字，
        /// 配合各 Tab 里 TextBlock 默认 TextWrapping="Wrap"，文字就不会再被裁掉。
        /// </summary>
        public void ApplyResponsiveLayout(double clientWidth)
        {
            if (SidebarColumn != null) SidebarColumn.Width = new GridLength(196);
            if (SidebarPane != null) SidebarPane.Padding = new System.Windows.Thickness(8, 12, 8, 12);

            bool narrow = clientWidth < 900;
            foreach (System.Windows.FrameworkElement page in FindNamedElements(this, "PageRoot"))
            {
                var wide = ParseThickness(page.Tag as string, new System.Windows.Thickness(36, 24, 36, 24));
                page.Margin = narrow
                    ? new System.Windows.Thickness(16, wide.Top, 16, wide.Bottom)
                    : wide;
            }

            // 页脚左边距必须跟着页面边距走，否则窄窗时比内容多缩进 20px，看着像"莫名其妙多了一段空白"
            if (SettingsFooterBar != null)
            {
                SettingsFooterBar.Padding = narrow
                    ? new System.Windows.Thickness(16, 0, 16, 10)
                    : new System.Windows.Thickness(36, 0, 36, 10);
            }

            ApplySidebarDensity(narrow);
        }

        /// <summary>
        /// 窄窗口时侧栏切成"仅图标"（180 → 56），把 124px 让给内容区；
        /// 每项保留 ToolTip，鼠标移上去仍能看到页面名。
        /// </summary>
        private void ApplySidebarDensity(bool iconOnly)
        {
            if (SidebarColumn != null)
            {
                SidebarColumn.Width = new GridLength(iconOnly ? 56 : 196);
            }
            if (SidebarPane != null)
            {
                SidebarPane.Padding = iconOnly
                    ? new System.Windows.Thickness(6, 10, 6, 10)
                    : new System.Windows.Thickness(8, 12, 8, 12);
            }

            var navs = new (System.Windows.Controls.RadioButton? Radio, System.Windows.Controls.TextBlock? Label, string Fallback)[]
            {
                (RadioGeneral, LabelRadioGeneral, Localization.TabGeneralNav),
                (RadioHotkeys, LabelRadioHotkeys, Localization.TabHotkeysNav),
                (RadioCapture, LabelRadioCapture, Localization.TabCaptureNav),
                (RadioOcr, LabelRadioOcr, Localization.TabOcrNav),
                (RadioPlugins, LabelRadioPlugins, Localization.TabPluginsNav),
                (RadioAbout, LabelRadioAbout, Localization.TabAboutNav),
            };

            foreach (var (radio, label, fallback) in navs)
            {
                if (label != null)
                {
                    label.Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
                }
                if (radio == null) continue;

                // 图标居中：内边距清零 + 内容水平居中（外层的 Grid/StackPanel 也跟着居中）
                radio.Padding = iconOnly ? new System.Windows.Thickness(0) : new System.Windows.Thickness(11, 0, 11, 0);
                radio.HorizontalContentAlignment = iconOnly
                    ? System.Windows.HorizontalAlignment.Center
                    : System.Windows.HorizontalAlignment.Stretch;
                radio.ToolTip = iconOnly ? (label?.Text ?? fallback) : null;

                // 把导航项内部的图标容器（StackPanel / Grid）水平对齐切成居中
                AlignNavContent(radio, iconOnly);
            }

            // 扩展插件数量的徽标在仅图标模式下没有位置，隐藏
            if (BadgeNavPluginsBorder != null)
            {
                BadgeNavPluginsBorder.Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private static void AlignNavContent(System.Windows.DependencyObject root, bool center)
        {
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is System.Windows.Controls.StackPanel sp && sp.Orientation == System.Windows.Controls.Orientation.Horizontal)
                {
                    sp.HorizontalAlignment = center
                        ? System.Windows.HorizontalAlignment.Center
                        : System.Windows.HorizontalAlignment.Left;
                    return;
                }
                AlignNavContent(child, center);
            }
        }

        private static System.Windows.Thickness ParseThickness(string? text, System.Windows.Thickness fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string[] parts = text!.Split(',');
            if (parts.Length != 4) return fallback;
            if (!double.TryParse(parts[0], out double l) || !double.TryParse(parts[1], out double tp) ||
                !double.TryParse(parts[2], out double r) || !double.TryParse(parts[3], out double b))
            {
                return fallback;
            }
            return new System.Windows.Thickness(l, tp, r, b);
        }

        private static System.Collections.Generic.IEnumerable<System.Windows.FrameworkElement> FindNamedElements(
            System.Windows.DependencyObject root, string name)
        {
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is System.Windows.FrameworkElement fe && fe.Name == name) yield return fe;
                foreach (var nested in FindNamedElements(child, name)) yield return nested;
            }
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyResponsiveLayout(e.NewSize.Width);

        // ===== 设置即时生效 + 底部状态栏 =====

        private void AttachDirtyTracking()
        {
            try
            {
                if (LanguageComboBox != null) LanguageComboBox.SelectionChanged += (s, e) => MarkDirty();
                if (SearchEngineComboBox != null) SearchEngineComboBox.SelectionChanged += (s, e) => MarkDirty();
                if (ResultFontSizeComboBox != null) ResultFontSizeComboBox.SelectionChanged += (s, e) => MarkDirty();
                if (OcrEngineComboBox != null) OcrEngineComboBox.SelectionChanged += (s, e) => MarkDirty();
                if (OcrModelComboBox != null) OcrModelComboBox.SelectionChanged += (s, e) => MarkDirty();
                if (PaddleDownloadSourceComboBox != null) PaddleDownloadSourceComboBox.SelectionChanged += (s, e) => MarkDirty();
                if (AutoStartCheckBox != null) AutoStartCheckBox.Click += (s, e) => MarkDirty();
                if (AutoCheckUpdateCheckBox != null) AutoCheckUpdateCheckBox.Click += (s, e) => MarkDirty();
                if (AutoCopyCheckBox != null) AutoCopyCheckBox.Click += (s, e) => MarkDirty();
                if (DoNotOpenEditWindowCheckBox != null) DoNotOpenEditWindowCheckBox.Click += (s, e) => MarkDirty();
                if (MultiRegionCheckBox != null) MultiRegionCheckBox.Click += (s, e) => MarkDirty();
                if (AutoTranslateOcrCheckBox != null) AutoTranslateOcrCheckBox.Click += (s, e) => MarkDirty();
            }
            catch { }
        }

        private void MarkDirty()
        {
            // 初始化阶段：控件值是程序赋的初值，不得回写。
            // 抑制阶段：保存流程自身在改控件（如 ApplyLocalization），不是用户意图。
            if (_isInitializing || _suppressDirtyTracking) return;
            QueueAutoSave();
        }

        /// <summary>合并 220ms 内的连续改动，然后立即落盘并应用（设置页不再有保存按钮）。</summary>
        private void QueueAutoSave()
        {
            if (_isInitializing) return;

            // 先记版本号：即使本次不能立即保存，也保证流程结束时能发现“还有改动未落盘”。
            _dirtyVersion++;

            // 安装/上一轮保存进行中：不排队（避免半途写入或重复弹窗），由对应流程结束时补跑。
            if (_isApplyingSettings || _paddleInstallCts != null) return;

            if (_autoSaveDebounce == null)
            {
                _autoSaveDebounce = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(220)
                };
                _autoSaveDebounce.Tick += (s2, e2) =>
                {
                    _autoSaveDebounce!.Stop();
                    _ = ApplyAndSaveSettingsAsync();
                };
            }
            _autoSaveDebounce.Stop();
            _autoSaveDebounce.Start();
        }

        private void ShowStatusDefault()
        {
            if (TipSaveConfigPromptText == null) return;
            TipSaveConfigPromptText.Text = Localization.TipAutoSaveDefault;
            TipSaveConfigPromptText.Foreground = TryFindResource("TextSecondary") as System.Windows.Media.Brush
                ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
        }

        private void ShowSavedStatus()
        {
            if (TipSaveConfigPromptText == null) return;
            int currentVersion = ++_saveFeedbackVersion;
            TipSaveConfigPromptText.Text = Localization.TipSavedTransient;
            TipSaveConfigPromptText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
            _ = Task.Run(async () =>
            {
                await Task.Delay(1500);
                Dispatcher.Invoke(() =>
                {
                    if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished && _saveFeedbackVersion == currentVersion)
                    {
                        ShowStatusDefault();
                    }
                });
            });
        }

        private void ShowStatusError(string message)
        {
            if (TipSaveConfigPromptText == null) return;
            _saveFeedbackVersion++;
            TipSaveConfigPromptText.Text = message;
            TipSaveConfigPromptText.Foreground = (TryFindResource("ThemeDanger") as System.Windows.Media.Brush)
                ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 28, 28));
        }

        /// <summary>读取全部设置、落盘并立即应用；失败时在状态栏显示原因而不是弹窗。</summary>
        private async Task ApplyAndSaveSettingsAsync()
        {
            if (_isInitializing || TipSaveConfigPromptText == null) return;
            // 已在保存/安装中：本次改动已记入 _dirtyVersion，当前流程结束时会在 finally 里补跑
            if (_isApplyingSettings || _paddleInstallCts != null) return;
            _isApplyingSettings = true;
            bool saved = false;
            try
            {
                if (string.Equals(_recordedModifiers, _recordedControlPanelModifiers, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_recordedKey, _recordedControlPanelKey, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(_recordedKey))
                {
                    ShowStatusError(Localization.MsgHotkeyConflict);
                    return;
                }

                // 必须在 ApplySettingsToConfig 之前取旧值：写入后配置已变为新值，再用它比较会恒为 true 并反复 Dispose 引擎
                string previousEngine = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);
                string previousModel = ConfigManager.Current.OcrModel;

                string engine = (OcrEngineComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "RapidOCR";
                string model = NormalizeOcrModelTag((OcrModelComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString());
                string paddleSource = (PaddleDownloadSourceComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
                bool runtimeChanged = !string.Equals(previousModel, model, StringComparison.OrdinalIgnoreCase) ||
                                      !string.Equals(previousEngine, engine, StringComparison.OrdinalIgnoreCase);

                bool paddleRuntimeReady = string.Equals(engine, "PaddleOCR", StringComparison.OrdinalIgnoreCase)
                    && PaddleRuntimeManager.IsInstalledFor(model);

                if (string.Equals(engine, "PaddleOCR", StringComparison.OrdinalIgnoreCase) &&
                    !PaddleRuntimeManager.IsInstalledFor(model) &&
                    !await EnsurePaddleRuntimeAsync(model, paddleSource, prompt: true))
                {
                    // 取消或失败：只还原引擎/模型选择，不整页 LoadSettingsConfig（那会连带回滚其他已改项）
                    // 这里以前是静默回退，用户只会看到"选了 PaddleOCR 又跳回 RapidOCR"，
                    // 完全不知道原因，所以必须显式说明。
                    try
                    {
                        DiagLog.Warn("Settings",
                            $"PaddleOCR 引擎切换被回退：engine={engine}, model={model}, " +
                            $"IsInstalledFor(model)={PaddleRuntimeManager.IsInstalledFor(model)}, " +
                            $"previousEngine={previousEngine}, cancelled={_paddleInstallCancelled}");
                    }
                    catch { }

                    RestoreOcrEngineSelectionFromConfig();
                    if (_paddleInstallCancelled)
                    {
                        ShowStatusError(Localization.MsgPaddleEngineNotReady);
                    }
                    else
                    {
                        ShowStatusError(Localization.MsgSettingsSaveFailed);
                    }
                    return;
                }

                try
                {
                    DiagLog.Info("Settings",
                        $"OCR 引擎切换：{previousEngine} -> {engine}，model={model}，runtimeReady={paddleRuntimeReady}");
                }
                catch { }

                _suppressDirtyTracking = true;
                try
                {
                    ApplySettingsToConfig();
                    ConfigManager.Save();
                    // 控件值已落盘：此后新增的改动（版本号变大）需要在退出时补跑一轮
                    _appliedVersion = _dirtyVersion;
                    saved = true;
                }
                finally
                {
                    _suppressDirtyTracking = false;
                }

                try
                {
                    _ = PluginManager.RaiseEventAsync(new PluginEvent
                    {
                        Kind = PluginEventKind.SettingsSaved,
                        Source = "settings"
                    });
                }
                catch { }

                if (runtimeChanged)
                {
                    await OcrHelper.WaitForInferenceIdleAsync();
                    OcrHelper.Dispose();
                }

                SetAutoStart(ConfigManager.Current.StartWithWindows);

                HostActions.Current?.ReRegisterHotkey();
                HostActions.Current?.UpdateTrayMenuLanguage();

                if (AutoCopyCheckBox != null && DoNotOpenEditWindowCheckBox != null)
                {
                    DoNotOpenEditWindowCheckBox.IsEnabled = AutoCopyCheckBox.IsChecked == true;
                }

                _suppressDirtyTracking = true;
                try
                {
                    ApplyLocalization();
                }
                finally
                {
                    _suppressDirtyTracking = false;
                }
                ShowSavedStatus();
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("Settings", "auto save failed", ex); } catch { }
                ShowStatusError(Localization.MsgSettingsSaveFailed);
            }
            finally
            {
                _isApplyingSettings = false;
                // 保存期间用户又改了设置：立即补跑一轮，避免“最后一次改动丢失”
                if (saved && _appliedVersion != _dirtyVersion)
                {
                    QueueAutoSave();
                }
            }
        }

        /// <summary>
        /// 从各设置控件读取当前值写回 ConfigManager.Current；控件为空时安全跳过。
        /// </summary>
        private void ApplySettingsToConfig()
        {
            var cfg = ConfigManager.Current;

            if (LanguageComboBox != null &&
                LanguageComboBox.SelectedItem is ComboBoxItem langItem &&
                langItem.Tag != null)
            {
                string? lang = langItem.Tag.ToString();
                if (!string.IsNullOrEmpty(lang)) cfg.Language = lang;
            }

            if (SearchEngineComboBox != null &&
                SearchEngineComboBox.SelectedItem is ComboBoxItem engineItem &&
                engineItem.Tag != null)
            {
                string? url = engineItem.Tag.ToString();
                if (!string.IsNullOrEmpty(url)) cfg.SearchEngineUrl = url;
            }

            if (ResultFontSizeComboBox != null &&
                ResultFontSizeComboBox.SelectedItem is ComboBoxItem fontItem &&
                int.TryParse(fontItem.Tag?.ToString(), out int fontSize) &&
                fontSize > 0)
            {
                cfg.ResultFontSize = fontSize;
            }

            if (AutoStartCheckBox != null)
                cfg.StartWithWindows = AutoStartCheckBox.IsChecked == true;

            if (AutoCheckUpdateCheckBox != null)
                cfg.CheckUpdateOnStartup = AutoCheckUpdateCheckBox.IsChecked == true;

            if (AutoCopyCheckBox != null)
                cfg.AutoCopyToClipboard = AutoCopyCheckBox.IsChecked == true;

            if (DoNotOpenEditWindowCheckBox != null)
                cfg.DoNotOpenEditWindow = (AutoCopyCheckBox?.IsChecked == true) && DoNotOpenEditWindowCheckBox.IsChecked == true;

            if (MultiRegionCheckBox != null)
                cfg.MultiRegionSelection = MultiRegionCheckBox.IsChecked == true;

            if (AutoTranslateOcrCheckBox != null)
                cfg.AutoTranslateOcrResult = AutoTranslateOcrCheckBox.Visibility == Visibility.Visible && AutoTranslateOcrCheckBox.IsChecked == true;

            // OCR 引擎 / 模型 / 下载源：此前漏写，配置永远是 RapidOCR，重开设置后引擎回退且模型下拉被禁用。
            if (OcrEngineComboBox != null && OcrEngineComboBox.SelectedItem is ComboBoxItem engineChoice)
            {
                cfg.OcrEngine = ConfigManager.NormalizeOcrEngine(engineChoice.Tag?.ToString());
            }
            if (OcrModelComboBox != null && OcrModelComboBox.SelectedItem is ComboBoxItem modelChoice)
            {
                cfg.OcrModel = NormalizeOcrModelTag(modelChoice.Tag?.ToString());
            }
            if (PaddleDownloadSourceComboBox != null && PaddleDownloadSourceComboBox.SelectedItem is ComboBoxItem sourceChoice)
            {
                cfg.PaddleDownloadSource = ConfigManager.NormalizePaddleDownloadSource(sourceChoice.Tag?.ToString());
            }
        }

        /// <summary>模型规格只接受 PP-OCRv6_tiny / PP-OCRv6_small，其余值（空串、旧配置残留）回落 small。</summary>
        private static string NormalizeOcrModelTag(string? tag)
        {
            return string.Equals(tag, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase)
                ? "PP-OCRv6_tiny"
                : "PP-OCRv6_small";
        }

        /// <summary>取消/失败时只还原 OCR 引擎与模型选择，不重载整页设置（避免把同批次的其他修改一起回滚）。</summary>
        private void RestoreOcrEngineSelectionFromConfig()
        {
            EnsurePluginOcrEngineItems();

            bool previousSuppress = _suppressOcrEngineConsent;
            _suppressOcrEngineConsent = true;
            try
            {
                if (OcrEngineComboBox != null)
                {
                    SelectComboItemByTag(OcrEngineComboBox, ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine));
                    if (OcrEngineComboBox.SelectedItem == null) OcrEngineComboBox.SelectedIndex = 0;
                }
                if (OcrModelComboBox != null && !string.IsNullOrWhiteSpace(ConfigManager.Current.OcrModel))
                {
                    SelectComboItemByTag(OcrModelComboBox, NormalizeOcrModelTag(ConfigManager.Current.OcrModel));
                }
            }
            finally
            {
                _suppressOcrEngineConsent = previousSuppress;
            }
            UpdateOcrModelDisplay();
        }

        /// <summary>当前选中的 Paddle 模型规格（非法值回落 PP-OCRv6_small）。</summary>
        private string GetSelectedOcrModel()
        {
            return NormalizeOcrModelTag(
                (OcrModelComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? ConfigManager.Current.OcrModel);
        }

        /// <summary>
        /// 模型规格下拉的可用性：引擎为 PaddleOCR 时启用（未装运行库也允许先选，由下载提示兜底）；
        /// RapidOCR 下无意义，禁用。安装状态复用 PaddleRuntimeManager 既有本地化文案作为 ToolTip。
        /// </summary>
        private void ApplyOcrModelAvailability(bool paddleSelected)
        {
            if (OcrModelComboBox == null) return;

            OcrModelComboBox.IsEnabled = paddleSelected;
            if (!paddleSelected)
            {
                OcrModelComboBox.ToolTip = null;
                foreach (ComboBoxItem item in OcrModelComboBox.Items) item.ToolTip = null;
                return;
            }

            OcrModelComboBox.ToolTip = PaddleRuntimeManager.GetStatusText(GetSelectedOcrModel(), Localization.IsEnglish);
            foreach (ComboBoxItem item in OcrModelComboBox.Items)
            {
                item.ToolTip = PaddleRuntimeManager.GetStatusText(NormalizeOcrModelTag(item.Tag?.ToString()), Localization.IsEnglish);
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_modelPacksSubscribed)
            {
                _modelPacksSubscribed = true;
                ModelPacks.Changed += () =>
                {
                    try { Dispatcher.BeginInvoke(new Action(RefreshOcrCapabilityUi)); } catch { }
                };
            }
            AttachPackStorageControls();
            ApplyMinimumWindowSize();
            ApplyAdaptiveResponsiveSize();
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000)
                {
                    int preference = 2; // DWMWCP_ROUND
                    DwmSetWindowAttribute(hwnd, 33, ref preference, sizeof(int));
                }

                var src = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
                if (src != null) src.AddHook(WndProc_MinMax);
            }
            catch { }

            // Dynamically refresh system theme resources before rendering
            ThemeService.ApplyTheme();

            // Cache the theme brushes + styles so plugin cards don't have to call
            // FindResource during redraws (the source of drag-time flicker).
            RefreshThemeBridge();

            // Load current config settings
            LoadSettingsConfig();

            // Apply localization
            ApplyLocalization();

            // Select default tab
            SelectTab(_currentActiveTab);

            _isInitializing = false;

            // 旧「Paddle 版」升级：启动提示里选了“下载 PaddleOCR”→ 这里自动开始下载并恢复引擎偏好。
            _ = RunPendingPaddleRestoreAsync();

            // 订阅控件变更：合并短时间内的连续修改后立即保存并应用
            AttachDirtyTracking();

            // Trim memory footprint actively after UI is fully painted
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                await Task.Delay(800);
                OcrHelper.OptimizeMemory();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void LoadSettingsConfig()
        {
            string currentLang = ConfigManager.Current.Language ?? "zh-CN";
            bool langFound = false;
            foreach (ComboBoxItem item in LanguageComboBox.Items)
            {
                if (string.Equals(item.Tag?.ToString(), currentLang, StringComparison.OrdinalIgnoreCase))
                {
                    LanguageComboBox.SelectedItem = item;
                    langFound = true;
                    break;
                }
            }
            if (!langFound)
            {
                LanguageComboBox.SelectedIndex = 0;
            }

            // Result font size
            int currentFontSize = ConfigManager.Current.ResultFontSize > 0 ? ConfigManager.Current.ResultFontSize : 14;
            bool fontSizeFound = false;
            foreach (ComboBoxItem item in ResultFontSizeComboBox.Items)
            {
                if (int.TryParse(item.Tag?.ToString(), out int sz) && sz == currentFontSize)
                {
                    ResultFontSizeComboBox.SelectedItem = item;
                    fontSizeFound = true;
                    break;
                }
            }
            if (!fontSizeFound)
            {
                ResultFontSizeComboBox.SelectedIndex = 0;
            }

            // Search engine
            string currentUrl = ConfigManager.Current.SearchEngineUrl;
            bool found = false;
            foreach (ComboBoxItem item in SearchEngineComboBox.Items)
            {
                if (item.Tag?.ToString() == currentUrl)
                {
                    SearchEngineComboBox.SelectedItem = item;
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                // v4：百度已从下拉框移除；老配置若仍是百度，静默迁移到必应，避免界面显示必应但实际仍走百度
                SearchEngineComboBox.SelectedIndex = 0;
                string fallback = (SearchEngineComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "https://www.bing.com/search?q=";
                if (!string.Equals(ConfigManager.Current.SearchEngineUrl, fallback, StringComparison.OrdinalIgnoreCase))
                {
                    ConfigManager.Current.SearchEngineUrl = fallback;
                    try { ConfigManager.Save(); } catch { }
                }
            }

            string currentEngine = ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine);

            EnsurePluginOcrEngineItems();
            foreach (ComboBoxItem item in OcrEngineComboBox.Items)
            {
                if (string.Equals(item.Tag?.ToString(), currentEngine, StringComparison.OrdinalIgnoreCase))
                {
                    OcrEngineComboBox.SelectedItem = item;
                    break;
                }
            }
            if (OcrEngineComboBox.SelectedItem == null)
            {
                OcrEngineComboBox.SelectedIndex = 0;
            }

            string currentModel = ConfigManager.Current.OcrModel;
            foreach (ComboBoxItem item in OcrModelComboBox.Items)
            {
                if (string.Equals(item.Tag?.ToString(), currentModel, StringComparison.OrdinalIgnoreCase))
                {
                    OcrModelComboBox.SelectedItem = item;
                    break;
                }
            }
            if (OcrModelComboBox.SelectedItem == null)
            {
                // 配置里的模型名不可识别时回落到配置默认 PP-OCRv6_small；不能用 SelectedIndex=0（首项是 tiny）
                SelectComboItemByTag(OcrModelComboBox, "PP-OCRv6_small");
            }

            EnsurePaddleSourceItems();
            string currentSource = ConfigManager.NormalizePaddleDownloadSource(ConfigManager.Current.PaddleDownloadSource);
            foreach (ComboBoxItem item in PaddleDownloadSourceComboBox.Items)
            {
                if (string.Equals(item.Tag?.ToString(), currentSource, StringComparison.OrdinalIgnoreCase))
                {
                    PaddleDownloadSourceComboBox.SelectedItem = item;
                    break;
                }
            }
            if (PaddleDownloadSourceComboBox.SelectedItem == null)
            {
                PaddleDownloadSourceComboBox.SelectedIndex = 0;
            }

            UpdateOcrModelDisplay();

            _recordedModifiers = ConfigManager.Current.HotkeyModifiers;
            _recordedKey = ConfigManager.Current.HotkeyKey;
            _recordedControlPanelModifiers = ConfigManager.Current.ControlPanelHotkeyModifiers;
            _recordedControlPanelKey = ConfigManager.Current.ControlPanelHotkeyKey;

            UpdateHotkeyTextBoxDisplay();
            UpdateControlPanelHotkeyTextBoxDisplay();
            AutoStartCheckBox.IsChecked = ConfigManager.Current.StartWithWindows;
            if (AutoCheckUpdateCheckBox != null) AutoCheckUpdateCheckBox.IsChecked = ConfigManager.Current.CheckUpdateOnStartup;
            PopulateUpdateSourceCombo();
            AutoCopyCheckBox.IsChecked = ConfigManager.Current.AutoCopyToClipboard;
            DoNotOpenEditWindowCheckBox.IsChecked = ConfigManager.Current.AutoCopyToClipboard && ConfigManager.Current.DoNotOpenEditWindow;
            DoNotOpenEditWindowCheckBox.IsEnabled = AutoCopyCheckBox.IsChecked == true;
            MultiRegionCheckBox.IsChecked = ConfigManager.Current.MultiRegionSelection;
            AutoTranslateOcrCheckBox.IsChecked = ConfigManager.Current.AutoTranslateOcrResult;
            UpdatePluginDependentUI();
        }

        /// <summary>
        /// 根据是否实际导入安装了翻译扩展插件，动态切换设置页中联动选项的显隐
        /// </summary>
        public void UpdatePluginDependentUI()
        {
            bool isAvailable = PluginManager.IsTranslationPluginAvailable;
            AutoTranslateOcrCheckBox.Visibility = isAvailable ? Visibility.Visible : Visibility.Collapsed;
            if (AutoTranslateOcrRow != null)
            {
                AutoTranslateOcrRow.Visibility = isAvailable ? Visibility.Visible : Visibility.Collapsed;
            }
            if (!isAvailable)
            {
                AutoTranslateOcrCheckBox.IsChecked = false;
                ConfigManager.Current.AutoTranslateOcrResult = false;
            }
        }

        public void ApplyLocalization()
        {
            WindowTitleText.Text = Localization.WindowTitle;
            Title = Localization.WindowTitle;
            if (LabelRadioGeneral != null) LabelRadioGeneral.Text = Localization.TabGeneralNav;
            if (LabelRadioCapture != null) LabelRadioCapture.Text = Localization.TabCaptureNav;
            if (LabelRadioOcr != null) LabelRadioOcr.Text = Localization.TabOcrNav;
            if (LabelRadioHotkeys != null) LabelRadioHotkeys.Text = Localization.TabHotkeysNav;
            if (LabelRadioPlugins != null) LabelRadioPlugins.Text = Localization.TabPluginsNav;
            if (LabelRadioAbout != null) LabelRadioAbout.Text = Localization.TabAboutNav;

            PluginsTitleText.Text = Localization.PluginsTitle;
            PluginsDescText.Text = Localization.PluginsDesc;
            BtnImportPluginText.Text = Localization.BtnImportPlugin;
            BtnOpenPluginFolderText.Text = Localization.BtnOpenPluginFolder;
            BtnRefreshPluginsText.Text = Localization.BtnRefreshPlugins;
            PluginsEmptyTitleText.Text = Localization.PluginsEmptyTitle;
            PluginsEmptyDescText.Text = Localization.PluginsEmptyDesc;

            // 多段框选示例文本：原来直接写在 XAML 里，且兜底字典里那两条 key 因换行转义写坏而永远匹配不上
            if (SampleSelectedText != null) SampleSelectedText.Text = Localization.SampleContent;
            if (SampleRecognizedText != null) SampleRecognizedText.Text = Localization.SampleContent;

            // ToolTip 不在兜底字典的遍历范围内（WalkLocalize 只处理 Text/Content），必须显式赋值
            if (BtnOpenModelsDir != null) BtnOpenModelsDir.ToolTip = Localization.TipOpenModelsFolder;
            if (TipOcrModelSizeText != null) TipOcrModelSizeText.Text = Localization.OcrModelSizeHint;
            if (BtnOpenReleaseNotes != null) BtnOpenReleaseNotes.ToolTip = Localization.TipOpenReleaseNotes;

            // 插件数量状态：切换语言后立即刷新，避免残留旧语言文案
            if (PluginsStatusText != null)
            {
                try
                {
                    var installedPlugins = PluginManager.GetInstalledPlugins();
                    int activePluginCount = 0;
                    foreach (var installedPlugin in installedPlugins)
                    {
                        if (installedPlugin.IsActive) activePluginCount++;
                    }
                    PluginsStatusText.Text = Localization.PluginsLoadedCount(installedPlugins.Count, activePluginCount);
                }
                catch
                {
                    // 读取插件列表失败时保留原样，不影响其它文案刷新
                }
            }

            LabelLanguageText.Text = Localization.LabelLanguage;
            LabelSearchEngineText.Text = Localization.LabelSearchEngineNav;
            if (LabelOcrEngineText != null) LabelOcrEngineText.Text = Localization.LabelOcrEngine;
            if (LabelOcrModelText != null) LabelOcrModelText.Text = Localization.LabelPaddleModel;
            if (LabelPaddleSourceText != null) LabelPaddleSourceText.Text = Localization.LabelPaddleSource;
            if (LabelPaddleStatusText != null) LabelPaddleStatusText.Text = Localization.LabelPaddleStatus;
            if (LabelPaddlePathText != null) LabelPaddlePathText.Text = Localization.LabelPaddlePath;
            // 引擎下拉项：之前这里是写死的中文括号，英文模式下依然是中文
            if (OcrEngineItemRapid != null) OcrEngineItemRapid.Content = Localization.OcrEngineOptionRapid;
            if (OcrEngineItemPaddle != null) OcrEngineItemPaddle.Content = Localization.OcrEngineOptionPaddle;
            if (BtnChangePackStorage != null) BtnChangePackStorage.Content = Localization.BtnChangeStorage;
            UpdatePackStorageUi(GetSelectedPackEngine());
            if (PaddleInstallButton != null)
            {
                // 语言切换后按钮文案仍是按真实状态取（下载/修复/重新下载），不能固定写死
                PaddleInstallButton.Content = GetPaddleActionLabel(GetPaddleRuntimeState(GetSelectedOcrModel()));
            }
            if (PaddleRemoveButton != null) PaddleRemoveButton.Content = Localization.BtnRemovePaddle;
            if (PaddleCancelButton != null) PaddleCancelButton.Content = Localization.BtnCancelPaddleDownload;
            if (LabelResultFontSizeText != null) LabelResultFontSizeText.Text = Localization.LabelResultFontSize;
            if (LabelScreenshotHotkeyText != null) LabelScreenshotHotkeyText.Text = Localization.LabelScreenshotHotkey;
            if (LabelScreenshotHotkeyText != null) LabelScreenshotHotkeyText.ToolTip = Localization.HotkeyTooltip;
            if (LabelControlPanelHotkeyText != null) LabelControlPanelHotkeyText.Text = Localization.LabelControlPanelHotkey;
            if (LabelControlPanelHotkeyText != null) LabelControlPanelHotkeyText.ToolTip = Localization.HotkeyTooltip;
            if (BtnResetHotkeysText != null) BtnResetHotkeysText.Text = Localization.BtnResetHotkeys;
            if (MaximizeButton != null)
            {
                MaximizeButton.ToolTip = WindowState == WindowState.Maximized
                    ? Localization.BtnRestoreWindow
                    : Localization.BtnMaximizeWindow;
            }

            // Extended Settings Card Headers & Labels
            if (CardEngineTitleText != null) CardEngineTitleText.Text = Localization.CardOcrTitle;
            if (CardEngineDescText != null) CardEngineDescText.Text = Localization.CardOcrDesc;
            if (TipEnterToTriggerText != null) TipEnterToTriggerText.Text = Localization.TipEnterToTrigger;
            if (TipPpOcrEngineText != null) TipPpOcrEngineText.Text = Localization.TipPpOcrEngine;
            if (TipClientLanguageText != null) TipClientLanguageText.Text = Localization.TipClientLanguage;
            if (TipFontScalingText != null) TipFontScalingText.Text = Localization.TipFontScaling;

            if (CardHotkeysTitleText != null) CardHotkeysTitleText.Text = Localization.CardHotkeysTitle;
            if (CardHotkeysDescText != null) CardHotkeysDescText.Text = Localization.CardHotkeysDesc;
            if (CardCaptureTitleText != null) CardCaptureTitleText.Text = Localization.CardCaptureTitle;
            if (CardCaptureDescText != null) CardCaptureDescText.Text = Localization.CardCaptureDesc;
            if (BadgeScreenshotActionText != null) BadgeScreenshotActionText.Text = Localization.BadgeScreenshotAction;
            if (BadgeTrayActionText != null) BadgeTrayActionText.Text = Localization.BadgeTrayAction;

            if (LabelAutoStartTitleText != null) LabelAutoStartTitleText.Text = Localization.CheckAutoStartTitle;
            if (LabelAutoStartDescText != null) LabelAutoStartDescText.Text = Localization.CheckAutoStartDesc;
            if (LabelAutoCopyTitleText != null) LabelAutoCopyTitleText.Text = Localization.CheckAutoCopyTitle;
            if (LabelAutoCopyDescText != null) LabelAutoCopyDescText.Text = Localization.CheckAutoCopyDesc;
            if (LabelDoNotOpenEditTitleText != null) LabelDoNotOpenEditTitleText.Text = Localization.CheckDoNotOpenEditWindowTitle;
            if (LabelDoNotOpenEditDescText != null) LabelDoNotOpenEditDescText.Text = Localization.CheckDoNotOpenEditWindowDesc;
            if (LabelMultiRegionTitleText != null) LabelMultiRegionTitleText.Text = Localization.CheckMultiRegionTitle;
            if (LabelMultiRegionDescText != null) LabelMultiRegionDescText.Text = Localization.CheckMultiRegionDesc;
            if (LabelAutoTranslateOcrTitleText != null) LabelAutoTranslateOcrTitleText.Text = Localization.CheckAutoTranslateOcrTitle;
            if (LabelAutoTranslateOcrDescText != null) LabelAutoTranslateOcrDescText.Text = Localization.CheckAutoTranslateOcrDesc;
            if (TipSaveConfigPromptText != null)
                TipSaveConfigPromptText.Text = Localization.TipAutoSaveDefault;

            // Result Font Size items (按 Tag 映射，避免重复/错位)
            foreach (ComboBoxItem fontItem in ResultFontSizeComboBox.Items)
            {
                string ft = fontItem.Tag?.ToString() ?? "";
                if (ft == "13") fontItem.Content = Localization.FontSizeCompact;
                else if (ft == "14") fontItem.Content = Localization.FontSizeStandard;
                else if (ft == "16") fontItem.Content = Localization.FontSizeExtraLarge;
            }

            // Search Engine items (按 Tag 映射，避免谷歌/必应标签错位)
            foreach (ComboBoxItem seItem in SearchEngineComboBox.Items)
            {
                string st = seItem.Tag?.ToString() ?? "";
                if (st.Contains("bing")) seItem.Content = Localization.SearchBing;
                else if (st.Contains("google")) seItem.Content = Localization.SearchGoogle;
                else if (st.Contains("baidu")) seItem.Content = Localization.SearchBaidu;
            }

            // Language items (按 Tag 映射，避免出现两个相同项)
            foreach (ComboBoxItem langItem in LanguageComboBox.Items)
            {
                string lt = langItem.Tag?.ToString() ?? "";
                if (lt == "zh-CN") langItem.Content = Localization.LangChinese;
                else if (lt == "zh-TW") langItem.Content = Localization.LangTraditionalChinese;
                else if (lt == "en-US") langItem.Content = Localization.LangEnglish;
            }

            // OCR Model items
            // 同时刷新单模型模式下显示的静态模型名与说明性副标题
            UpdateOcrModelDisplay();

            UpdateHotkeyTextBoxDisplay();
            UpdateControlPanelHotkeyTextBoxDisplay();

            // About Panel
            Version version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            if (AboutBrandTitleText != null) AboutBrandTitleText.Text = Localization.AboutBrandTitle;
            AboutVersionText.Text = Localization.AboutVersionDisplay($"{version.Major}.{version.Minor}.{version.Build}");
            AboutIntroContentText.Text = Localization.AboutIntroSlogan;

            if (AboutTagOfflineText != null) AboutTagOfflineText.Text = Localization.AboutTagOffline;
            if (AboutTagPrivacyText != null) AboutTagPrivacyText.Text = Localization.AboutTagPrivacy;

            if (AboutBentoDiagTitleText != null) AboutBentoDiagTitleText.Text = Localization.AboutBentoDiagTitle;
            if (AboutDiagSystemArchLabel != null) AboutDiagSystemArchLabel.Text = Localization.AboutDiagSystemArch;
            if (AboutDiagInferenceLabel != null) AboutDiagInferenceLabel.Text = Localization.AboutDiagInference;
            if (AboutDiagModelsDirLabel != null) AboutDiagModelsDirLabel.Text = Localization.AboutDiagModelsDir;
            if (AboutDiagRuntimeLabel != null) AboutDiagRuntimeLabel.Text = Localization.AboutDiagRuntime;
            if (AboutDiagHwAccelLabel != null) AboutDiagHwAccelLabel.Text = Localization.AboutDiagHwAccel;
            if (AboutDiagConfigPathLabel != null) AboutDiagConfigPathLabel.Text = Localization.AboutDiagConfigPath;
            if (BtnCopyDiagButton != null) BtnCopyDiagButton.Content = Localization.BtnCopyDiag;
            if (BtnOpenConfigDirButton != null) BtnOpenConfigDirButton.Content = Localization.BtnOpenConfigDir;

            if (AboutIntroTitleText != null) AboutIntroTitleText.Text = Localization.HeaderAboutDesc;
            if (AboutIntroContentText != null) AboutIntroContentText.Text = Localization.AboutIntroText;

            RefreshOcrCapabilityUi();
            ChipLangZhText.Text = Localization.LangChinese;
            ChipLangZhHantText.Text = Localization.LangTraditionalChinese;
            ChipLangEnText.Text = Localization.LangEnglish;
            ChipLangJaText.Text = Localization.LangJapanese;
            ChipLangLatinText.Text = Localization.LangLatin;


            // Notifications / Updates Panel
            if (UpdateChannelStableText != null) UpdateChannelStableText.Text = Localization.UpdateChannelStable;
            if (UpdateSilentCheckText != null) UpdateSilentCheckText.Text = Localization.UpdateSilentCheck;
            if (UpdateReleaseNotesTitleText != null) UpdateReleaseNotesTitleText.Text = Localization.UpdateReleaseNotesTitle;
            if (UpdatePortableBadgeText != null) UpdatePortableBadgeText.Text = Localization.UpdatePortableBadge;
            if (UpdateStatusReadyText != null) UpdateStatusReadyText.Text = Localization.UpdateStatusReady;
            if (BtnToggleReleaseNotes != null) BtnToggleReleaseNotes.Content = ChangelogPanel.Visibility == Visibility.Visible ? Localization.UpdateReleaseNotesHide : Localization.UpdateReleaseNotesToggle;

            // 下载进度文案：仅在未处于下载状态时刷新，避免覆盖实时进度数值
            if (!_isDownloading)
            {
                if (ProgressPercentText != null) ProgressPercentText.Text = Localization.UpdateProgressPercent(0);
                if (ProgressBytesText != null) ProgressBytesText.Text = Localization.UpdateConnecting;
            }
            if (UpdateSubMetaText != null) UpdateSubMetaText.Text = Localization.UpdateChannelTitle;
            if (BtnCheckUpdateNowText != null) BtnCheckUpdateNowText.Text = Localization.BtnCheckUpdatesNow;

            // Notifications / Updates Panel
            if (_releaseInfo != null)
            {
                DisplayReleaseInfo(_releaseInfo);
            }
            else
            {
                NotificationTitleText.Text = Localization.UpdateTitleLatest;
                DownloadButton.Content = Localization.BtnDownloadNow;
                IgnoreButton.Content = Localization.BtnIgnoreVersion;
            }

            ApplyHardcodedLocalization();

            // 下面是"运行时才生成"的 UI：它们的内容在生成那一刻就定死了，
            // ApplyLocalization 只改具名控件，改不到它们，所以必须显式重建，
            // 否则切换语言后会残留旧语言（例如下载源下拉里一直显示 "GitHub 官方"）。
            try { PopulateUpdateSourceCombo(); }
            catch (Exception ex) { try { DiagLog.Warn("Settings", "下载源下拉本地化失败：" + ex.Message); } catch { } }

            try { RefreshPluginsList(force: true); }
            catch (Exception ex) { try { DiagLog.Warn("Settings", "插件卡片本地化失败：" + ex.Message); } catch { } }
        }

        public void UpdateOcrModelDisplay()
        {
            foreach (ComboBoxItem item in OcrModelComboBox.Items)
            {
                string tag = item.Tag?.ToString() ?? "";
                if (tag == "PP-OCRv6_tiny") item.Content = Localization.OcrModelTiny;
                else if (tag == "PP-OCRv6_small") item.Content = Localization.OcrModelSmall;
            }

            string engineTag = (OcrEngineComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            bool paddleSelected = string.Equals(engineTag, "PaddleOCR", StringComparison.OrdinalIgnoreCase);
            bool pluginSelected = engineTag.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase);
            Visibility paddleVisibility = paddleSelected ? Visibility.Visible : Visibility.Collapsed;
            if (PaddleOptionsPanel != null) PaddleOptionsPanel.Visibility = paddleVisibility;
            if (PaddleSourceRow != null) PaddleSourceRow.Visibility = paddleVisibility;
            if (PaddleInstallRow != null) PaddleInstallRow.Visibility = paddleVisibility;
            if (TipPpOcrEngineText != null)
            {
                TipPpOcrEngineText.Visibility = paddleSelected ? Visibility.Collapsed : Visibility.Visible;
                if (pluginSelected) TipPpOcrEngineText.Text = Localization.PluginOcrEngineTip;
            }
            UpdatePaddleRuntimeUi();
            RefreshOcrCapabilityUi();
        }

    }
}
