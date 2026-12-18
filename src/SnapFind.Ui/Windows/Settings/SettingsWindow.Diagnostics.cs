using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;

namespace SnapFind
{
    public partial class SettingsWindow
    {
        internal void BtnCopyDiag_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string report = BuildDiagnosticReport();
                ClipboardService.SetText(report);
                ModernDialog.Show(Localization.MsgDiagCopied, "SnapFind", MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
            }
            catch { }
        }

        internal void BtnClearLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var result = ModernDialog.Show(
                    Localization.MsgClearLogConfirm,
                    Localization.TitleClearLog,
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning,
                    owner: this,
                    confirmLabel: Localization.BtnClearLog,
                    cancelLabel: Localization.BtnCancel,
                    destructiveConfirm: true);

                if (result != MessageBoxResult.OK) return;

                bool ok = DiagLog.Clear();
                ModernDialog.Show(
                    ok ? Localization.MsgClearLogDone : Localization.MsgClearLogFailed,
                    "SnapFind",
                    MessageBoxButton.OK,
                    ok ? MessageBoxImage.Information : MessageBoxImage.Warning,
                    owner: this);
            }
            catch { }
        }

        internal string BuildDiagnosticReport()
        {
            Version version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            string productVersion = "";
            try { productVersion = FileVersionInfo.GetVersionInfo(Process.GetCurrentProcess().MainModule!.FileName).ProductVersion ?? ""; } catch { }
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string cacheDir = Path.Combine(baseDir, "cache");
            string configPath = Path.Combine(cacheDir, "config.json");
            string pluginsDir = Path.Combine(baseDir, "plugins");
            string exePath = "";
            try { exePath = Process.GetCurrentProcess().MainModule?.FileName ?? ""; } catch { }
            string configStatus = File.Exists(configPath) ? $"exists ({new FileInfo(configPath).Length} B, {new FileInfo(configPath).LastWriteTime:yyyy-MM-dd HH:mm:ss})" : "missing";
            long memMB = 0; try { memMB = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024); } catch { }
            long gcMB = 0; try { gcMB = GC.GetTotalMemory(false) / (1024 * 1024); } catch { }

            string screen = "";
            try
            {
                var src = MonitorHelper.GetPrimaryMonitor();
                screen = src != null ? $"{src.Bounds.Width}x{src.Bounds.Height}" : "";
            }
            catch { }

            string screens = "";
            try
            {
                foreach (var s in MonitorHelper.GetAllMonitors())
                    screens += $"{s.Bounds.Width}x{s.Bounds.Height}@{s.BitsPerPixel}bpp{(s.IsPrimary ? "(primary)" : "")}; ";
            }
            catch { }

            var sb = new StringBuilder();
            sb.AppendLine("SnapFind Diagnostic Report");
            sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (local)");
            sb.AppendLine($"Version: v{version.Major}.{version.Minor}.{version.Build}" + (string.IsNullOrEmpty(productVersion) ? "" : $" (product {productVersion})"));
#if USE_RAPID_OCR
            sb.AppendLine("Edition: Rapid");
#else
            sb.AppendLine($"Edition: {ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine)}");
#endif
            sb.AppendLine($"ProcessId: {Process.GetCurrentProcess().Id} Uptime: {(DateTime.UtcNow - DiagLog.SessionStartUtc)}");
            sb.AppendLine($"OS: {Environment.OSVersion}");
            sb.AppendLine($"CLR: {Environment.Version}");
            sb.AppendLine($"Arch: {(Environment.Is64BitProcess ? "x64" : "x86")} Cores: {Environment.ProcessorCount}");
            sb.AppendLine($"ExePath: {exePath}");
            sb.AppendLine($"BaseDir: {baseDir}");
            sb.AppendLine($"ConfigDir: {cacheDir}");
            sb.AppendLine($"Config: {configPath} ({configStatus})");
            sb.AppendLine($"PluginsDir: {pluginsDir}");
            sb.AppendLine($"LogFile: {DiagLog.LogFilePath} ({(File.Exists(DiagLog.LogFilePath) ? $"{DiagLog.LogFileSize} B" : "missing")})");
            sb.AppendLine($"ProcessMemory: ~{memMB} MB GCHeap: {gcMB} MB");
            sb.AppendLine($"PrimaryScreen: {screen}");
            sb.AppendLine($"Screens: {screens}");

            try
            {
                var src = PresentationSource.FromVisual(this);
                double dpiX = 96, dpiY = 96;
                if (src?.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11 * 96;
                    dpiY = src.CompositionTarget.TransformToDevice.M22 * 96;
                }
                sb.AppendLine($"DPI: {dpiX:0} x {dpiY:0} (scale {dpiX / 96:0.00})");
            }
            catch { sb.AppendLine("DPI: unavailable"); }

            try
            {
                var cfg = ConfigManager.Current;
                string host = "";
                try { host = new Uri(cfg.SearchEngineUrl ?? "").Host; } catch { host = "custom"; }
                sb.AppendLine($"ConfigSummary: Lang={cfg.Language} SearchHost={host} Hotkey={cfg.HotkeyModifiers}+{cfg.HotkeyKey} PanelHotkey={cfg.ControlPanelHotkeyModifiers}+{cfg.ControlPanelHotkeyKey} StartWin={cfg.StartWithWindows} OcrModel={cfg.OcrModel} AutoCopy={cfg.AutoCopyToClipboard} NoEditWin={cfg.DoNotOpenEditWindow} MultiRegion={cfg.MultiRegionSelection} FontSize={cfg.ResultFontSize} Translate={cfg.EnableTranslation}/{cfg.DefaultTargetLanguage} DisabledPlugins={(cfg.DisabledPlugins?.Count ?? 0)}");
            }
            catch { }

            try
            {
                var cfg0 = ConfigManager.Current;
                sb.AppendLine($"Hotkeys: Screenshot={cfg0.HotkeyModifiers}+{cfg0.HotkeyKey} ControlPanel={cfg0.ControlPanelHotkeyModifiers}+{cfg0.ControlPanelHotkeyKey} Translate={(PluginManager.IsTranslationPluginAvailable ? cfg0.TranslateHotkeyModifiers + "+" + cfg0.TranslateHotkeyKey : "disabled")}");
                var hk = RuntimeStatus.HotkeyRegistration;
                sb.AppendLine($"HotkeyRegistered: Screenshot={hk.Screenshot} ControlPanel={hk.ControlPanel} Translate={hk.Translate}");
                sb.AppendLine(RuntimeStatus.HotkeyDiagnostics);
                sb.AppendLine(RuntimeStatus.CaptureDiagnostics);
            }
            catch { }

            sb.AppendLine($"Update: lastFetched={(_releaseInfo == null ? "none" : _releaseInfo.TagName)} ignored={ConfigManager.Current.IgnoredVersion}");
            var installed = PluginManager.GetInstalledPlugins();
            int active = 0; foreach (var pi in installed) if (pi.IsActive) active++;
            sb.AppendLine($"Plugins: {installed.Count} loaded, {active} active");
            sb.AppendLine($"PluginDirs: {string.Join("; ", Directory.Exists(pluginsDir) ? Directory.GetDirectories(pluginsDir).Select(Path.GetFileName).ToArray() : new string[0])}");
            foreach (var pi in installed)
                sb.AppendLine($"  - {pi.Id} v{pi.Version} active={pi.IsActive} caps=[{string.Join(",", pi.Capabilities ?? new List<string>())}] loc={pi.Location}");

            var failures = PluginManager.LoadFailures;
            sb.AppendLine($"PluginLoadFailures: {failures.Count}");
            foreach (var f in failures) sb.AppendLine($"  ! {DiagRedactor.Redact(f)}");

            try
            {
                int transformCount = PluginManager.GetTextTransforms().Count;
                int commandCount = PluginManager.GetCommands().Count;
                int actionCount = PluginManager.GetResultActions().Count;
                var extFaults = PluginManager.ExtensionFaults;
                sb.AppendLine($"PluginExtensions: transforms={transformCount} commands={commandCount} resultActions={actionCount} eventSinks={PluginManager.GetEventSinks().Count}");
                sb.AppendLine($"PluginExtensionFaults: {extFaults.Count}");
                foreach (var f in extFaults) sb.AppendLine($"  ! {DiagRedactor.Redact(f)}");
            }
            catch { }

            try
            {
                var snap = OcrHelper.GetDiagnosticSnapshot();
                sb.AppendLine($"OCR: State={snap.State} Ready={snap.EngineReady} Configured={snap.ConfiguredModel} Current={snap.CurrentModel} Initializing={snap.InitializingModel} InitTask={snap.InitTaskStatus} InFlight={snap.InFlightCount} Error={(string.IsNullOrEmpty(snap.InitError) ? "none" : snap.InitError)} TimeoutMs={snap.InitTimeoutMs}");
                sb.AppendLine($"PaddlePhase={PaddlePhase} UpdatePhase={UpdatePhase} StagedState={RuntimeStatus.StagedState}");
                sb.AppendLine($"OCR ModelsDir: {snap.ModelsDir}");
                sb.AppendLine($"OCR Scripts: loaded=[{string.Join(",", snap.ScriptEngines)}] winner={snap.LastWinningScript} fallbackBusy={snap.FallbackBusy} lastRefineFail={snap.LastRefineFailAt}");
                sb.AppendLine($"OCR Stats: recognitions={snap.RecognizeCount} lastMs={snap.LastRecognizeMs} lastBlocks={snap.LastRecognizeBlocks} lastError={(string.IsNullOrEmpty(snap.LastRecognizeError) ? "none" : snap.LastRecognizeError)}");
                foreach (var mf in snap.ModelFiles) sb.AppendLine($"  model {mf}");
            }
            catch { }

            var recent = DiagLog.RecentEntries(50).TakeLast(40).ToList();
            var keptRecent = DiagnosticReportFilter.FilterEntries(recent, out int omittedRecent);
            sb.AppendLine($"DiagLog: entries={DiagLog.RecentCount} errors={DiagLog.ErrorCount} warns={DiagLog.WarnCount}");
            sb.AppendLine("RecentLog:");
            foreach (var en in keptRecent) sb.AppendLine($"  {en.ToReportLine()}");
            if (omittedRecent > 0) sb.AppendLine($"  [Plugin] (plugin log omitted, {omittedRecent} entries)");

            var tail = DiagLog.ReadFileTail(20);
            var keptTail = DiagnosticReportFilter.FilterTailLines(tail, out int omittedTail);
            if (keptTail.Count > 0 || omittedTail > 0)
            {
                sb.AppendLine("LogFileTail:");
                foreach (var line in keptTail) sb.AppendLine($"  {line}");
                if (omittedTail > 0) sb.AppendLine($"  [Plugin] (plugin log omitted, {omittedTail} lines)");
            }

            return DiagRedactor.Redact(sb.ToString());
        }
    }
}
