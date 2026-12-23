import Foundation

@MainActor
enum L10n {
    static var isEnglish: Bool {
        UserDefaults.standard.string(forKey: "uiLanguage") == "English"
    }

    static func t(_ zh: String, _ en: String) -> String {
        isEnglish ? en : zh
    }
}

extension SidebarTab {
    @MainActor
    var localizedTitle: String {
        switch self {
        case .general: return L10n.t("通用", "General")
        case .shortcuts: return L10n.t("快捷键", "Hotkeys")
        case .capture: return L10n.t("截图与识别", "Capture & OCR")
        case .ocr: return L10n.t("OCR 与语言", "OCR & Languages")
        case .plugins: return L10n.t("扩展插件", "Extensions")
        case .permissions: return L10n.t("权限引导", "Permissions")
        case .about: return L10n.t("关于", "About")
        }
    }
}

extension SearchEngineKind {
    @MainActor
    var localizedLabel: String {
        switch self {
        case .bing: return L10n.t("必应", "Bing")
        case .google: return L10n.t("谷歌", "Google")
        }
    }
}

extension ResultFontChoice {
    @MainActor
    var localizedLabel: String {
        switch self {
        case .compact: return L10n.t("紧凑 · 13px", "Compact · 13px")
        case .standard: return L10n.t("标准 · 14px", "Standard · 14px")
        case .large: return L10n.t("大号 · 16px", "Large · 16px")
        }
    }
}

extension TrayClickAction {
    @MainActor
    var localizedLabel: String {
        switch self {
        case .showMenu: return L10n.t("弹出菜单", "Show Menu")
        case .captureOCR: return L10n.t("截图 OCR", "Screenshot OCR")
        case .openControlCenter: return L10n.t("打开控制中心", "Open Control Center")
        case .none: return L10n.t("无操作", "No Action")
        }
    }
}

extension OCREngineKind {
    @MainActor
    var localizedDisplayName: String {
        switch self {
        case .appleVision: return "Apple Vision"
        case .rapidOCR: return "ONNX Runtime"
        case .paddleOCR: return "PaddleOCR"
        }
    }
}

extension ModelTier {
    @MainActor
    var localizedDisplayName: String {
        switch self {
        case .tiny: return "PP-OCRv6 tiny"
        case .small: return "PP-OCRv6 small"
        }
    }
}
