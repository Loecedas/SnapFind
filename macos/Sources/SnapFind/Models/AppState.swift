import AppKit
import Foundation
import ServiceManagement

enum OCREngineKind: String, CaseIterable, Identifiable {
    case appleVision = "vision"
    case rapidOCR = "rapid"
    case paddleOCR = "paddle"

    static var selectableCases: [OCREngineKind] {
        [.appleVision, .rapidOCR]
    }

    var id: String { rawValue }

    var displayName: String {
        switch self {
        case .appleVision: return "Apple Vision"
        case .rapidOCR: return "ONNX Runtime"
        case .paddleOCR: return "PaddleOCR"
        }
    }

    var shortName: String {
        switch self {
        case .appleVision: return "Apple Vision"
        case .rapidOCR: return "ONNX Runtime"
        case .paddleOCR: return "PaddleOCR"
        }
    }
}

enum ModelTier: String, CaseIterable, Identifiable {
    case tiny = "tiny"
    case small = "small"

    var id: String { rawValue }

    var displayName: String {
        switch self {
        case .tiny: return "PP-OCRv6 tiny"
        case .small: return "PP-OCRv6 small"
        }
    }
}

enum ThemePreference: String, CaseIterable, Identifiable {
    case system = "system"
    case light = "light"
    case dark = "dark"

    var id: String { rawValue }

    var label: String {
        switch self {
        case .system: return "跟随系统"
        case .light: return "浅色"
        case .dark: return "深色"
        }
    }
}

enum SearchEngineKind: String, CaseIterable, Identifiable {
    case bing = "bing"
    case google = "google"

    var id: String { rawValue }
    var label: String { self == .bing ? "Bing" : "Google" }

    func searchURL(for query: String) -> URL? {
        guard let encoded = query.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) else { return nil }
        switch self {
        case .bing: return URL(string: "https://www.bing.com/search?q=\(encoded)")
        case .google: return URL(string: "https://www.google.com/search?q=\(encoded)")
        }
    }
}

enum ResultFontChoice: Int, CaseIterable, Identifiable {
    case compact = 13
    case standard = 14
    case large = 16

    var id: Int { rawValue }
    var label: String {
        switch self {
        case .compact: return "紧凑 (13px)"
        case .standard: return "标准 (14px)"
        case .large: return "较大 (16px)"
        }
    }
}

enum TrayClickAction: String, CaseIterable, Identifiable {
    case showMenu = "menu"
    case captureOCR = "capture"
    case openControlCenter = "control"
    case none = "none"

    var id: String { rawValue }

    var label: String {
        switch self {
        case .showMenu: return "弹出菜单"
        case .captureOCR: return "截图 OCR"
        case .openControlCenter: return "打开控制中心"
        case .none: return "无操作"
        }
    }
}

enum SidebarTab: String, CaseIterable, Identifiable {
    case general = "通用"
    case shortcuts = "快捷键"
    case capture = "截图与识别"
    case ocr = "OCR 与语言"
    case plugins = "扩展插件"
    case permissions = "权限引导"
    case about = "关于"

    var id: String { rawValue }

    var icon: String {
        switch self {
        case .general: return "square.grid.2x2"
        case .shortcuts: return "keyboard"
        case .capture: return "viewfinder"
        case .ocr: return "cpu"
        case .plugins: return "puzzlepiece.extension"
        case .permissions: return "lock.shield"
        case .about: return "info.circle"
        }
    }

    var iconName: LucideIcon {
        switch self {
        case .general: return .grid
        case .shortcuts: return .keyboard
        case .capture: return .scan
        case .ocr: return .cpu
        case .plugins: return .plug
        case .permissions: return .shield
        case .about: return .info
        }
    }
}

struct InstalledPluginItem: Identifiable {
    let id: String
    let name: String
    let version: String
    let author: String
    let builtin: Bool
    var enabled: Bool
    let description: String
    let permissions: [String]
}

@MainActor
final class AppState {
    static let shared = AppState()

    var selectedTab: SidebarTab = .general

    var uiLanguage: String {
        didSet { UserDefaults.standard.set(uiLanguage, forKey: "uiLanguage"); notifyTrayShellChanged() }
    }
    var themePreference: ThemePreference {
        didSet {
            UserDefaults.standard.set(themePreference.rawValue, forKey: "themePreference")
            applyTheme()
        }
    }
    var searchEngine: SearchEngineKind {
        didSet { UserDefaults.standard.set(searchEngine.rawValue, forKey: "searchEngine") }
    }
    var resultFontSize: ResultFontChoice {
        didSet { UserDefaults.standard.set(resultFontSize.rawValue, forKey: "resultFontSize") }
    }
    var traySingleClickAction: TrayClickAction {
        didSet { UserDefaults.standard.set(traySingleClickAction.rawValue, forKey: "traySingleClickAction"); notifyTrayShellChanged() }
    }
    var trayDoubleClickAction: TrayClickAction {
        didSet { UserDefaults.standard.set(trayDoubleClickAction.rawValue, forKey: "trayDoubleClickAction"); notifyTrayShellChanged() }
    }
    var launchAtLogin: Bool = false
    var checkUpdatesOnLaunch: Bool {
        didSet { UserDefaults.standard.set(checkUpdatesOnLaunch, forKey: "checkUpdatesOnLaunch") }
    }

    var captureHotKey: HotKeyBinding {
        didSet { saveHotKey(captureHotKey, key: "hk_capture"); applyHotKeys() }
    }
    var controlHotKey: HotKeyBinding {
        didSet { saveHotKey(controlHotKey, key: "hk_control"); applyHotKeys() }
    }

    var autoCopyAfterOCR: Bool {
        didSet {
            UserDefaults.standard.set(autoCopyAfterOCR, forKey: "autoCopyAfterOCR")
            if !autoCopyAfterOCR && silentMode { silentMode = false }
        }
    }
    var silentMode: Bool {
        didSet {
            UserDefaults.standard.set(silentMode, forKey: "silentMode")
            if silentMode && !autoCopyAfterOCR { autoCopyAfterOCR = true }
        }
    }
    var multiRegionMode: Bool {
        didSet { UserDefaults.standard.set(multiRegionMode, forKey: "multiRegionMode") }
    }
    var detectBarcodes: Bool {
        didSet { UserDefaults.standard.set(detectBarcodes, forKey: "detectBarcodes") }
    }

    var selectedEngine: OCREngineKind {
        didSet { UserDefaults.standard.set(selectedEngine.rawValue, forKey: "selectedEngine") }
    }
    var selectedTier: ModelTier {
        didSet { UserDefaults.standard.set(selectedTier.rawValue, forKey: "selectedTier") }
    }
    /// Empty string = default PP-OCRv6 CJK+EN dictionary; otherwise a language pack id (e.g. "korean", "cyrillic").
    var selectedLanguagePackID: String {
        didSet { UserDefaults.standard.set(selectedLanguagePackID, forKey: "selectedLanguagePackID") }
    }

    var plugins: [InstalledPluginItem] = [
        InstalledPluginItem(
            id: "snapfind.codescanner",
            name: "二维码与条码扫描",
            version: "1.1.0",
            author: "SnapFind",
            builtin: true,
            enabled: true,
            description: "基于 macOS 原生 Vision 引擎自动检测选区内的二维码和条形码。",
            permissions: ["本地图像分析"]
        )
    ]
    var pluginUpdateStatus: String = ""

    var updateSource: String = "官方源 (GitHub)"
    var updateStatus: String = "当前已是最新版本 (v\(UpdateManager.appVersion)-macOS)"

    var hasScreenCapturePermission: Bool = false
    var hasAccessibilityPermission: Bool = false
    var memoryUsageMB: Double = 0
    var lastCaptureError: String?
    var showPermissionGuideModal: Bool = false
    var showChangelogModal: Bool = false
    var confirmDeletePluginID: String?
    var recordingHotKeyID: String?

    private init() {
        let d = UserDefaults.standard
        self.uiLanguage = d.string(forKey: "uiLanguage") ?? "简体中文"
        self.themePreference = ThemePreference(rawValue: d.string(forKey: "themePreference") ?? "") ?? .system
        self.searchEngine = SearchEngineKind(rawValue: d.string(forKey: "searchEngine") ?? "") ?? .bing
        self.resultFontSize = ResultFontChoice(rawValue: d.integer(forKey: "resultFontSize")) ?? .standard
        self.traySingleClickAction = TrayClickAction(rawValue: d.string(forKey: "traySingleClickAction") ?? "") ?? .none
        self.trayDoubleClickAction = TrayClickAction(rawValue: d.string(forKey: "trayDoubleClickAction") ?? "") ?? .captureOCR
        self.checkUpdatesOnLaunch = d.object(forKey: "checkUpdatesOnLaunch") as? Bool ?? true
        self.autoCopyAfterOCR = d.object(forKey: "autoCopyAfterOCR") as? Bool ?? true
        self.silentMode = d.object(forKey: "silentMode") as? Bool ?? false
        self.multiRegionMode = d.object(forKey: "multiRegionMode") as? Bool ?? false
        self.detectBarcodes = d.object(forKey: "detectBarcodes") as? Bool ?? false

        // Default to Apple Vision; only restore ONNX Runtime when saved AND runtime + model tier are installed.
        // Check savedEngine == .rapidOCR first so ModelDownloadManager.shared is not eagerly loaded on default launch.
        let savedEngine = OCREngineKind(rawValue: d.string(forKey: "selectedEngine") ?? "") ?? .appleVision
        if savedEngine == .rapidOCR {
            let dm = ModelDownloadManager.shared
            let hasInstalledTier = dm.isTierInstalled(engine: .rapidOCR, tier: .tiny)
                || dm.isTierInstalled(engine: .rapidOCR, tier: .small)
            if dm.isOnnxRuntimeAvailable && hasInstalledTier {
                self.selectedEngine = .rapidOCR
            } else {
                self.selectedEngine = .appleVision
                d.set(OCREngineKind.appleVision.rawValue, forKey: "selectedEngine")
            }
        } else {
            self.selectedEngine = .appleVision
            if d.string(forKey: "selectedEngine") != OCREngineKind.appleVision.rawValue {
                d.set(OCREngineKind.appleVision.rawValue, forKey: "selectedEngine")
            }
        }
        self.selectedTier = ModelTier(rawValue: d.string(forKey: "selectedTier") ?? "") ?? .tiny
        self.selectedLanguagePackID = d.string(forKey: "selectedLanguagePackID") ?? ""

        self.captureHotKey = Self.loadHotKey("hk_capture") ?? .defaultCapture
        self.controlHotKey = Self.loadHotKey("hk_control") ?? .defaultControl

        self.launchAtLogin = false
        applyTheme()
    }

    func applyTheme() {
        switch themePreference {
        case .system: NSApp.appearance = nil
        case .light: NSApp.appearance = NSAppearance(named: .aqua)
        case .dark: NSApp.appearance = NSAppearance(named: .darkAqua)
        }
    }

    func applyHotKeys() {
        if CommandLine.arguments.contains("--ui-worker") {
            notifyTrayShellChanged()
        } else {
            HotKeyManager.shared.registerAll(capture: captureHotKey, control: controlHotKey)
        }
    }

    private func notifyTrayShellChanged() {
        DistributedNotificationCenter.default().postNotificationName(
            TrayIPC.settingsChangedNotification,
            object: nil,
            userInfo: nil,
            deliverImmediately: true
        )
    }

    func resetAllHotKeys() {
        captureHotKey = .defaultCapture
        controlHotKey = .defaultControl
    }

    func refreshSystemStatus() {
        launchAtLogin = (SMAppService.mainApp.status == .enabled)
        hasScreenCapturePermission = PermissionHelper.hasScreenCapturePermission()
        hasAccessibilityPermission = PermissionHelper.hasAccessibilityPermission()
        memoryUsageMB = MemoryInspector.currentFootprintMB()
    }

    func effectiveEngineDiagnosticLabel(downloader: ModelDownloadManager) -> String {
        if selectedEngine == .appleVision {
            return "Apple Vision"
        }
        if downloader.isOnnxRuntimeAvailable && downloader.isTierInstalled(engine: selectedEngine, tier: selectedTier) {
            return "ONNX Runtime · PP-OCRv6 \(selectedTier.rawValue)"
        }
        return L10n.t("Apple Vision（ONNX 模型未下载）", "Apple Vision (ONNX model not downloaded)")
    }

    func setLaunchAtLogin(_ enabled: Bool) {
        do {
            if enabled { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            launchAtLogin = (SMAppService.mainApp.status == .enabled)
        } catch {
            launchAtLogin = (SMAppService.mainApp.status == .enabled)
            lastCaptureError = "开机自启设置失败（请将 SnapFind.app 移入「应用程序」文件夹后重试）：\(error.localizedDescription)"
        }
    }

    private func saveHotKey(_ binding: HotKeyBinding, key: String) {
        if let data = try? JSONEncoder().encode(binding) {
            UserDefaults.standard.set(data, forKey: key)
        }
    }

    private static func loadHotKey(_ key: String) -> HotKeyBinding? {
        guard let data = UserDefaults.standard.data(forKey: key) else { return nil }
        return try? JSONDecoder().decode(HotKeyBinding.self, from: data)
    }
}
