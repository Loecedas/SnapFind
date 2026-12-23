import AppKit
import Foundation

private enum TrayAction: String {
    case showMenu = "menu"
    case captureOCR = "capture"
    case openControlCenter = "control"
    case none = "none"
}

/// 独立超轻常驻托盘壳二进制（Contents/MacOS/SnapFind）。
/// 仅链接 AppKit + Carbon + CoreGraphics，不链接 JavaScriptCore / QuartzCore / CryptoKit / UI 控制器；
/// 按快捷键或点击菜单项时按需拉起独立的 `Contents/MacOS/SnapFindUI` 子进程，关窗 3 秒后自动退出，
/// 使常驻内存长期稳定在 10 MB 左右。
@MainActor
final class TrayShellDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem?
    private var pendingSingleClickWorkItem: DispatchWorkItem?
    private var lastStatusClickTime: TimeInterval = 0
    private var uiWorkerProcess: Process?

    private var captureHotKey: HotKeyBinding = .defaultCapture
    private var controlHotKey: HotKeyBinding = .defaultControl
    private var singleClickAction: TrayAction = .none
    private var doubleClickAction: TrayAction = .captureOCR

    private static var isEnglish: Bool {
        UserDefaults.standard.string(forKey: "uiLanguage") == "English"
    }

    private static func t(_ zh: String, _ en: String) -> String {
        isEnglish ? en : zh
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        terminateStaleInstances()
        NSApp.setActivationPolicy(.accessory)
        reloadLightweightPreferences()
        setupStatusItem()
        setupHotKeys()
        setupNotifications()

        if CommandLine.arguments.contains("--settings") || !PermissionHelper.hasScreenCapturePermission() {
            dispatchToUIWorker("settings")
        }
    }

    /// 确保系统中仅保留当前一个 SnapFind 托盘壳，清理旧版本或异常残留进程。
    private func terminateStaleInstances() {
        guard let bundleID = Bundle.main.bundleIdentifier else { return }
        let myPID = ProcessInfo.processInfo.processIdentifier
        for app in NSRunningApplication.runningApplications(withBundleIdentifier: bundleID) {
            if app.processIdentifier != myPID {
                app.forceTerminate()
            }
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    func applicationWillTerminate(_ notification: Notification) {
        HotKeyManager.shared.unregisterAll()
        terminateUIWorkerIfNeeded()
    }

    private func reloadLightweightPreferences() {
        let d = UserDefaults.standard
        if let raw = d.string(forKey: "traySingleClickAction"), let act = TrayAction(rawValue: raw) {
            singleClickAction = act
        } else {
            singleClickAction = .none
        }
        if let raw = d.string(forKey: "trayDoubleClickAction"), let act = TrayAction(rawValue: raw) {
            doubleClickAction = act
        } else {
            doubleClickAction = .captureOCR
        }
        captureHotKey = loadHotKey("hk_capture") ?? .defaultCapture
        controlHotKey = loadHotKey("hk_control") ?? .defaultControl
    }

    private func loadHotKey(_ key: String) -> HotKeyBinding? {
        guard let data = UserDefaults.standard.data(forKey: key) else { return nil }
        return try? JSONDecoder().decode(HotKeyBinding.self, from: data)
    }

    private func setupStatusItem() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = item.button {
            button.image = MenuBarIcon.image()
            button.target = self
            button.action = #selector(handleStatusBarClick(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
            button.toolTip = "SnapFind"
        }
        self.statusItem = item
    }

    private func setupHotKeys() {
        HotKeyManager.shared.onCapture = { [weak self] in
            Task { @MainActor in self?.dispatchToUIWorker("capture") }
        }
        HotKeyManager.shared.onControl = { [weak self] in
            Task { @MainActor in self?.dispatchToUIWorker("settings") }
        }
        HotKeyManager.shared.onPluginCommand = { [weak self] pluginId, commandId in
            Task { @MainActor in self?.dispatchToUIWorker("plugin:\(pluginId):\(commandId)") }
        }
        HotKeyManager.shared.registerAll(capture: captureHotKey, control: controlHotKey)
        HotKeyManager.shared.syncSavedPluginHotKeys()
    }

    private func setupNotifications() {
        DistributedNotificationCenter.default().addObserver(
            forName: TrayIPC.settingsChangedNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                guard let self else { return }
                self.reloadLightweightPreferences()
                HotKeyManager.shared.registerAll(capture: self.captureHotKey, control: self.controlHotKey)
                HotKeyManager.shared.syncSavedPluginHotKeys()
            }
        }
    }

    private func uiWorkerExecutableURL() -> URL? {
        let candidate = Bundle.main.bundleURL.appendingPathComponent("Contents/MacOS/SnapFindUI")
        if FileManager.default.isExecutableFile(atPath: candidate.path) {
            return candidate
        }
        return nil
    }

    private func dispatchToUIWorker(_ cmd: String) {
        if let proc = uiWorkerProcess, proc.isRunning {
            DistributedNotificationCenter.default().postNotificationName(
                TrayIPC.uiCommandNotification,
                object: nil,
                userInfo: ["cmd": cmd],
                deliverImmediately: true
            )
            return
        }

        guard let execURL = uiWorkerExecutableURL() else { return }
        let proc = Process()
        proc.executableURL = execURL
        proc.arguments = ["--ui-worker", "--cmd", cmd]
        proc.terminationHandler = { [weak self] finished in
            DispatchQueue.main.async {
                if self?.uiWorkerProcess === finished {
                    self?.uiWorkerProcess = nil
                }
            }
        }
        do {
            try proc.run()
            uiWorkerProcess = proc
        } catch {
            uiWorkerProcess = nil
        }
    }

    private func terminateUIWorkerIfNeeded() {
        if let proc = uiWorkerProcess, proc.isRunning {
            DistributedNotificationCenter.default().postNotificationName(
                TrayIPC.uiCommandNotification,
                object: nil,
                userInfo: ["cmd": "quit"],
                deliverImmediately: true
            )
            proc.terminate()
        }
        uiWorkerProcess = nil
    }

    @objc private func handleStatusBarClick(_ sender: Any?) {
        guard let event = NSApp.currentEvent else {
            showStatusMenu()
            return
        }

        if event.type == .rightMouseUp || event.modifierFlags.contains(.control) {
            pendingSingleClickWorkItem?.cancel()
            pendingSingleClickWorkItem = nil
            lastStatusClickTime = 0
            showStatusMenu()
            return
        }

        if doubleClickAction == .none {
            lastStatusClickTime = 0
            executeTrayAction(singleClickAction)
            return
        }

        let now = ProcessInfo.processInfo.systemUptime
        let isDoubleClick = lastStatusClickTime > 0 && now - lastStatusClickTime < 0.32
        lastStatusClickTime = isDoubleClick ? 0 : now

        if isDoubleClick {
            pendingSingleClickWorkItem?.cancel()
            pendingSingleClickWorkItem = nil
            executeTrayAction(doubleClickAction)
            return
        }

        pendingSingleClickWorkItem?.cancel()
        let act = singleClickAction
        let work = DispatchWorkItem { [weak self] in
            self?.pendingSingleClickWorkItem = nil
            self?.lastStatusClickTime = 0
            self?.executeTrayAction(act)
        }
        pendingSingleClickWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.26, execute: work)
    }

    private func executeTrayAction(_ action: TrayAction) {
        switch action {
        case .none:
            break
        case .captureOCR:
            dispatchToUIWorker("capture")
        case .openControlCenter:
            dispatchToUIWorker("settings")
        case .showMenu:
            showStatusMenu()
        }
    }

    private func showStatusMenu() {
        guard let item = statusItem else { return }
        let menu = buildStatusMenu()
        item.menu = menu
        item.button?.performClick(nil)
        item.menu = nil
    }

    private func makeMenuIconTitle(_ title: String, icon: LucideIcon) -> NSAttributedString {
        let font = NSFont.menuFont(ofSize: 0)
        let result = NSMutableAttributedString()
        let iconSize: CGFloat = 14
        let img = LucideImage.image(icon, size: iconSize, color: nil, strokeWidth: 2.0)
        img.isTemplate = true
        let attachment = NSTextAttachment()
        attachment.image = img
        let yOffset = round((font.capHeight - iconSize) / 2.0) - 0.5
        attachment.bounds = NSRect(x: 0, y: yOffset, width: iconSize, height: iconSize)
        result.append(NSAttributedString(attachment: attachment))
        result.append(NSAttributedString(string: "  ", attributes: [.font: font]))
        result.append(NSAttributedString(string: title, attributes: [.font: font]))
        return result
    }

    private func applyHotKey(_ binding: HotKeyBinding, to item: NSMenuItem) {
        guard !binding.isEmpty else { return }
        let modifierGlyphs: Set<Character> = ["⌃", "⌥", "⇧", "⌘"]
        let keyPart = String(binding.display.drop(while: { modifierGlyphs.contains($0) }))
        guard keyPart.count == 1 else { return }
        item.keyEquivalent = keyPart.lowercased()
        var mask: NSEvent.ModifierFlags = []
        if (binding.modifiers & 4096) != 0 { mask.insert(.control) }
        if (binding.modifiers & 2048) != 0 { mask.insert(.option) }
        if (binding.modifiers & 512) != 0 { mask.insert(.shift) }
        if (binding.modifiers & 256) != 0 { mask.insert(.command) }
        item.keyEquivalentModifierMask = mask
    }

    private func buildStatusMenu() -> NSMenu {
        let menu = NSMenu()
        menu.minimumWidth = 178

        let captureTitle = Self.t("截图 OCR", "Screenshot OCR")
        let captureItem = NSMenuItem(title: captureTitle, action: #selector(menuCapture), keyEquivalent: "")
        captureItem.target = self
        captureItem.image = nil
        captureItem.attributedTitle = makeMenuIconTitle(captureTitle, icon: .scan)
        applyHotKey(captureHotKey, to: captureItem)
        menu.addItem(captureItem)

        let clipTitle = Self.t("识别剪贴板图片", "Recognize Clipboard Image")
        let clipItem = NSMenuItem(title: clipTitle, action: #selector(menuClipboardOCR), keyEquivalent: "")
        clipItem.target = self
        clipItem.image = nil
        clipItem.attributedTitle = makeMenuIconTitle(clipTitle, icon: .clipboard)
        menu.addItem(clipItem)

        menu.addItem(.separator())

        let settingsTitle = Self.t("打开控制中心", "Open Control Center")
        let settingsItem = NSMenuItem(title: settingsTitle, action: #selector(menuOpenControl), keyEquivalent: ",")
        settingsItem.target = self
        settingsItem.image = nil
        settingsItem.attributedTitle = makeMenuIconTitle(settingsTitle, icon: .settings)
        menu.addItem(settingsItem)

        let quitTitle = Self.t("退出 SnapFind", "Quit SnapFind")
        let quitItem = NSMenuItem(title: quitTitle, action: #selector(menuQuit), keyEquivalent: "q")
        quitItem.target = self
        quitItem.image = nil
        quitItem.attributedTitle = makeMenuIconTitle(quitTitle, icon: .power)
        menu.addItem(quitItem)
        return menu
    }

    @objc private func menuCapture() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { [weak self] in
            self?.dispatchToUIWorker("capture")
        }
    }

    @objc private func menuClipboardOCR() {
        dispatchToUIWorker("clipboard")
    }

    @objc private func menuOpenControl() {
        dispatchToUIWorker("settings")
    }

    @objc private func menuQuit() {
        HotKeyManager.shared.unregisterAll()
        terminateUIWorkerIfNeeded()
        NSApp.terminate(nil)
    }
}
