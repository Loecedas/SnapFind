import Darwin
import AppKit

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem?
    private var pendingSingleClickWorkItem: DispatchWorkItem?
    private var lastStatusClickTime: TimeInterval = 0
    private let state = AppState.shared
    private let isUIWorker = CommandLine.arguments.contains("--ui-worker")
    private var activeOCRCount = 0
    private var idleTickCount = 0
    private var idleWatchdogTimer: DispatchSourceTimer?

    func applicationDidFinishLaunching(_ notification: Notification) {
        UserDefaults.standard.register(defaults: [
            "NSAutomaticTextCompletionEnabled": false,
            "NSAutomaticInlinePredictionEnabled": false
        ])
        NSApp.setActivationPolicy(.accessory)
        ControlCenterController.shared.configure(
            onCapture: { [weak self] in self?.triggerInteractiveCapture() },
            onClipboard: { [weak self] in self?.triggerClipboardOCR() }
        )

        if isUIWorker {
            setupUIWorkerIPC()
            startUIWorkerIdleWatchdog()
            if let cmdIdx = CommandLine.arguments.firstIndex(of: "--cmd"),
               cmdIdx + 1 < CommandLine.arguments.count {
                handleUIWorkerCommand(CommandLine.arguments[cmdIdx + 1])
            } else {
                openControlCenter()
            }
            return
        }

        setupStatusItem()
        setupHotKeys()

        if ProcessInfo.processInfo.arguments.contains("--settings") || !PermissionHelper.hasScreenCapturePermission() {
            openControlCenter()
        }

        if state.checkUpdatesOnLaunch {
            let source = state.updateSource
            DispatchQueue.main.asyncAfter(deadline: .now() + 8.0) {
                UpdateManager.shared.checkForUpdates(source: source, silent: true)
            }
        }
    }

    private func setupUIWorkerIPC() {
        DistributedNotificationCenter.default().addObserver(
            forName: TrayIPC.uiCommandNotification,
            object: nil,
            queue: .main
        ) { [weak self] note in
            let cmd = note.userInfo?["cmd"] as? String ?? ""
            Task { @MainActor in
                self?.handleUIWorkerCommand(cmd)
            }
        }
    }

    private func handleUIWorkerCommand(_ cmd: String) {
        idleTickCount = 0
        switch cmd {
        case "capture":
            triggerInteractiveCapture()
        case "clipboard":
            triggerClipboardOCR()
        case "settings":
            openControlCenter()
        case "silentUpdate":
            UpdateManager.shared.checkForUpdates(source: state.updateSource, silent: true)
        case "quit":
            menuQuit()
        default:
            if cmd.hasPrefix("plugin:") {
                let parts = cmd.dropFirst("plugin:".count).split(separator: ":", maxSplits: 1).map(String.init)
                if parts.count == 2 {
                    triggerPluginCommand(pluginId: parts[0], commandId: parts[1])
                }
            }
        }
    }

    private func startUIWorkerIdleWatchdog() {
        let timer = DispatchSource.makeTimerSource(queue: .main)
        timer.schedule(deadline: .now() + 1.0, repeating: 1.0)
        timer.setEventHandler { [weak self] in
            MainActor.assumeIsolated {
                guard let self else { return }
                let busy = ControlCenterController.shared.isVisible
                    || ResultPanelController.shared.isVisible
                    || CaptureOverlayController.shared.isActive
                    || CaptureManager.shared.isActive
                    || StagingCapsuleController.shared.isVisible
                    || DesktopToastController.shared.isVisible
                    || CaptureStagingStore.shared.hasItems
                    || ModelDownloadManager.shared.hasActiveDownloads
                    || UpdateManager.shared.isBusy
                    || self.activeOCRCount > 0
                if busy {
                    self.idleTickCount = 0
                } else {
                    self.idleTickCount += 1
                    if self.idleTickCount >= 3 {
                        self.idleWatchdogTimer?.cancel()
                        self.idleWatchdogTimer = nil
                        PluginHostRuntime.shared.shutdownAll()
                        VisionOCREngine.shutdown()
                        Darwin.exit(0)
                    }
                }
            }
        }
        timer.resume()
        idleWatchdogTimer = timer
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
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

        let singleAction = state.traySingleClickAction
        let doubleAction = state.trayDoubleClickAction

        if doubleAction == .none {
            lastStatusClickTime = 0
            executeTrayAction(singleAction)
            return
        }

        let now = ProcessInfo.processInfo.systemUptime
        let isDoubleClick = lastStatusClickTime > 0 && now - lastStatusClickTime < 0.32
        lastStatusClickTime = isDoubleClick ? 0 : now

        if isDoubleClick {
            pendingSingleClickWorkItem?.cancel()
            pendingSingleClickWorkItem = nil
            executeTrayAction(doubleAction)
            return
        }

        pendingSingleClickWorkItem?.cancel()
        let work = DispatchWorkItem { [weak self] in
            self?.pendingSingleClickWorkItem = nil
            self?.lastStatusClickTime = 0
            self?.executeTrayAction(singleAction)
        }
        pendingSingleClickWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.26, execute: work)
    }

    private func executeTrayAction(_ action: TrayClickAction) {
        switch action {
        case .none:
            break
        case .captureOCR:
            triggerInteractiveCapture()
        case .openControlCenter:
            openControlCenter()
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

        let captureTitle = L10n.t("截图 OCR", "Screenshot OCR")
        let captureItem = NSMenuItem(title: captureTitle, action: #selector(menuCapture), keyEquivalent: "")
        captureItem.target = self
        captureItem.image = nil
        captureItem.attributedTitle = makeMenuIconTitle(captureTitle, icon: .scan)
        applyHotKey(state.captureHotKey, to: captureItem)
        menu.addItem(captureItem)

        let clipTitle = L10n.t("识别剪贴板图片", "Recognize Clipboard Image")
        let clipItem = NSMenuItem(title: clipTitle, action: #selector(menuClipboardOCR), keyEquivalent: "")
        clipItem.target = self
        clipItem.image = nil
        clipItem.attributedTitle = makeMenuIconTitle(clipTitle, icon: .clipboard)
        menu.addItem(clipItem)

        menu.addItem(.separator())

        let settingsTitle = L10n.t("打开控制中心", "Open Control Center")
        let settingsItem = NSMenuItem(title: settingsTitle, action: #selector(menuOpenControl), keyEquivalent: ",")
        settingsItem.target = self
        settingsItem.image = nil
        settingsItem.attributedTitle = makeMenuIconTitle(settingsTitle, icon: .settings)
        menu.addItem(settingsItem)

        let quitTitle = L10n.t("退出 SnapFind", "Quit SnapFind")
        let quitItem = NSMenuItem(title: quitTitle, action: #selector(menuQuit), keyEquivalent: "q")
        quitItem.target = self
        quitItem.image = nil
        quitItem.attributedTitle = makeMenuIconTitle(quitTitle, icon: .power)
        menu.addItem(quitItem)
        return menu
    }

    private func setupHotKeys() {
        HotKeyManager.shared.onCapture = { [weak self] in
            Task { @MainActor in self?.triggerInteractiveCapture() }
        }
        HotKeyManager.shared.onControl = { [weak self] in
            Task { @MainActor in self?.openControlCenter() }
        }
        HotKeyManager.shared.onPluginCommand = { [weak self] pluginId, commandId in
            Task { @MainActor in
                self?.triggerPluginCommand(pluginId: pluginId, commandId: commandId)
            }
        }
        state.applyHotKeys()
        PluginManager.shared.syncHotKeys()
    }

    private func triggerPluginCommand(pluginId: String, commandId: String) {
        Task { @MainActor in
            let (pluginName, directives) = await PluginHostRuntime.shared.invokeCommand(pluginId: pluginId, commandId: commandId)
            if directives.isEmpty {
                DesktopToastController.shared.show(
                    title: pluginName,
                    message: L10n.t("已触发扩展插件快捷键", "Extension hotkey triggered")
                )
                return
            }
            for d in directives where d.type == "toast" {
                DesktopToastController.shared.show(title: d.title, message: d.body)
            }
            let inlineCards = directives.filter { $0.type == "inline_card" }
            if !inlineCards.isEmpty {
                if ResultPanelController.shared.isVisible {
                    ResultPanelController.shared.applyPluginDirectives(inlineCards)
                } else if let first = inlineCards.first {
                    DesktopToastController.shared.show(title: first.title, message: first.body)
                }
            }
        }
    }

    @objc private func menuCapture() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) { [weak self] in
            self?.triggerInteractiveCapture()
        }
    }

    @objc private func menuClipboardOCR() { triggerClipboardOCR() }
    @objc private func menuOpenControl() { openControlCenter() }
    @objc private func menuQuit() {
        StagingCapsuleController.shared.hide()
        CaptureStagingStore.shared.clearAll()
        HotKeyManager.shared.unregisterAll()
        PluginHostRuntime.shared.shutdownAll()
        VisionOCREngine.shutdown()
        NSApp.terminate(nil)
    }

    func openControlCenter() {
        state.refreshSystemStatus()
        ControlCenterController.shared.show()
    }

    private func resolveOCRDispatch() -> (engine: String, modelDir: String?, recModelDir: String?, tierLabel: String?) {
        guard state.selectedEngine == .rapidOCR else {
            return ("vision", nil, nil, nil)
        }
        let dm = ModelDownloadManager.shared
        guard dm.isOnnxRuntimeAvailable,
              dm.isTierInstalled(engine: .rapidOCR, tier: state.selectedTier) else {
            return ("vision", nil, nil, nil)
        }
        let dir = dm.tierDirectory(engine: .rapidOCR, tier: state.selectedTier).path
        var recDir: String? = nil
        var label = "PP-OCRv6 \(state.selectedTier.rawValue)"
        let packID = state.selectedLanguagePackID
        if !packID.isEmpty && dm.isPackInstalled(packID: packID, engine: .rapidOCR) {
            recDir = dm.languagePackDirectory(packID: packID, engine: .rapidOCR).path
            if let pack = dm.catalog?.packs.first(where: { $0.id == packID }) {
                label += " · \(L10n.t(pack.nameZh, pack.nameEn))"
            }
        }
        return ("onnx", dir, recDir, label)
    }

    private func showStagingCapsule(openDrawer: Bool = false) {
        StagingCapsuleController.shared.show(
            hotkeyDisplay: state.captureHotKey.display,
            openDrawer: openDrawer,
            onContinueCapture: { [weak self] in
                self?.triggerInteractiveCapture()
            },
            onRecognizeAll: { [weak self] in
                self?.triggerRecognizeStagedClips(copyOnly: false)
            },
            onCopyAll: { [weak self] in
                self?.triggerRecognizeStagedClips(copyOnly: true)
            },
            onDiscardAll: {
                CaptureStagingStore.shared.clearAll()
            }
        )
    }

    func triggerRecognizeStagedClips(copyOnly: Bool = false) {
        let urls = CaptureStagingStore.shared.items.map(\.imageURL)
        guard !urls.isEmpty else { return }
        let dispatch = resolveOCRDispatch()
        activeOCRCount += 1
        Task { @MainActor in
            defer { self.activeOCRCount = max(0, self.activeOCRCount - 1) }
            do {
                let mergedURL: URL? = try await withCheckedThrowingContinuation { continuation in
                    DispatchQueue.global(qos: .userInteractive).async {
                        autoreleasepool {
                            do {
                                let out = try CaptureStagingStore.stitch(stagedURLs: urls)
                                continuation.resume(returning: out)
                            } catch {
                                continuation.resume(throwing: error)
                            }
                        }
                    }
                }
                CaptureStagingStore.shared.clearAll()
                guard let imageURL = mergedURL else { return }
                defer { try? FileManager.default.removeItem(at: imageURL) }
                let ocr = try await VisionOCREngine.recognize(
                    imageURL: imageURL,
                    detectBarcodes: self.state.detectBarcodes,
                    engine: dispatch.engine,
                    modelDir: dispatch.modelDir,
                    recModelDir: dispatch.recModelDir,
                    tierLabel: dispatch.tierLabel
                )
                if copyOnly {
                    if !ocr.text.isEmpty {
                        NSPasteboard.general.clearContents()
                        NSPasteboard.general.setString(ocr.text, forType: .string)
                    }
                    let count = ocr.text.unicodeScalars.filter { !CharacterSet.whitespacesAndNewlines.contains($0) }.count
                    DesktopToastController.shared.show(
                        title: L10n.t("已复制全部暂存文本", "Copied Staged Text"),
                        message: count > 0
                            ? L10n.t("共复制 \(count) 字到剪贴板", count == 1 ? "Copied \(count) char to clipboard" : "Copied \(count) chars to clipboard")
                            : L10n.t("未检测到可识别文字", "No text detected")
                    )
                } else {
                    self.presentOCRResult(ocr)
                }
            } catch {
                let title = L10n.t("无法识别暂存片段", "Couldn't recognize staged snippets")
                let message = L10n.t("请重试，或减少片段数量后再试。", "Try again, or select fewer snippets.")
                self.state.lastCaptureError = L10n.t("无法识别暂存片段。请重试，或减少片段数量后再试。", "Couldn't recognize staged snippets. Try again, or select fewer snippets.")
                DesktopToastController.shared.show(title: title, message: message, isError: true)
            }
        }
    }

    func triggerInteractiveCapture() {
        state.lastCaptureError = nil
        if !PermissionHelper.hasScreenCapturePermission() {
            state.refreshSystemStatus()
            state.selectedTab = .permissions
            openControlCenter()
            return
        }

        ControlCenterController.shared.trimCachesForCapture()
        StagingCapsuleController.shared.hideTemporarilyForOverlay()
        let stagedCount = CaptureStagingStore.shared.count

        CaptureManager.shared.captureInteractiveSelection(
            multiRegion: state.multiRegionMode,
            stagedCount: stagedCount
        ) { [weak self] result in
            guard let self else { return }
            switch result {
            case .success(let overlayResult):
                if overlayResult.stagedForSwitch {
                    self.showStagingCapsule(openDrawer: overlayResult.openDrawerAfterStage)
                    return
                }
                guard let imageURL = overlayResult.imageURL else {
                    // User pressed Esc on overlay; if clips are still staged, restore floating capsule.
                    if CaptureStagingStore.shared.hasItems {
                        self.showStagingCapsule()
                    }
                    return
                }
                StagingCapsuleController.shared.hide()
                let dispatch = self.resolveOCRDispatch()
                self.activeOCRCount += 1
                Task { @MainActor in
                    defer {
                        self.activeOCRCount = max(0, self.activeOCRCount - 1)
                        try? FileManager.default.removeItem(at: imageURL)
                    }
                    do {
                        let ocr = try await VisionOCREngine.recognize(
                            imageURL: imageURL,
                            detectBarcodes: self.state.detectBarcodes,
                            engine: dispatch.engine,
                            modelDir: dispatch.modelDir,
                            recModelDir: dispatch.recModelDir,
                            tierLabel: dispatch.tierLabel
                        )
                        self.presentOCRResult(ocr)
                    } catch {
                        let title = L10n.t("无法识别文字", "Couldn't recognize text")
                        let message = L10n.t("请重试，或切换识别引擎后再试。", "Try again, or switch OCR engines and retry.")
                        self.state.lastCaptureError = L10n.t("无法识别文字。请重试，或切换识别引擎后再试。", "Couldn't recognize text. Try again, or switch OCR engines and retry.")
                        DesktopToastController.shared.show(title: title, message: message, isError: true)
                    }
                }
            case .failure(_):
                let title = L10n.t("无法截取屏幕", "Couldn't capture the screen")
                let message = L10n.t("请重试；仍失败时，请检查「屏幕录制」权限。", "Try again. If it still fails, check Screen Recording permission.")
                self.state.lastCaptureError = L10n.t("无法截取屏幕。请重试；仍失败时，请检查「屏幕录制」权限。", "Couldn't capture the screen. Try again. If it still fails, check Screen Recording permission.")
                if CaptureStagingStore.shared.hasItems {
                    self.showStagingCapsule()
                }
                if !PermissionHelper.hasScreenCapturePermission() {
                    self.state.selectedTab = .permissions
                    self.openControlCenter()
                } else {
                    DesktopToastController.shared.show(
                        title: title,
                        message: message,
                        isError: true
                    )
                }
            }
        }
    }

    func triggerClipboardOCR() {
        state.lastCaptureError = nil
        guard let cgImage = CaptureManager.shared.captureFromClipboard() else {
            DesktopToastController.shared.show(
                title: L10n.t("剪贴板里没有图片", "No image in clipboard"),
                message: L10n.t("先复制一张图片，再试一次。", "Copy an image first, then try again."),
                isError: true
            )
            return
        }
        let dispatch = resolveOCRDispatch()
        activeOCRCount += 1
        Task { @MainActor in
            defer { self.activeOCRCount = max(0, self.activeOCRCount - 1) }
            do {
                let ocr = try await VisionOCREngine.recognize(
                    cgImage: cgImage,
                    detectBarcodes: self.state.detectBarcodes,
                    engine: dispatch.engine,
                    modelDir: dispatch.modelDir,
                    recModelDir: dispatch.recModelDir,
                    tierLabel: dispatch.tierLabel
                )
                self.presentOCRResult(ocr)
            } catch {
                let title = L10n.t("无法识别剪贴板图片", "Couldn't recognize clipboard image")
                let message = L10n.t("请重新复制图片后重试。", "Copy the image again, then try again.")
                self.state.lastCaptureError = L10n.t("无法识别剪贴板图片。请重新复制图片后重试。", "Couldn't recognize clipboard image. Copy the image again, then try again.")
                DesktopToastController.shared.show(title: title, message: message, isError: true)
            }
        }
    }

    private func presentOCRResult(_ result: OCRResult) {
        if state.autoCopyAfterOCR && !result.text.isEmpty {
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(result.text, forType: .string)
        }
        if state.silentMode {
            let count = result.text.unicodeScalars.filter { !CharacterSet.whitespacesAndNewlines.contains($0) }.count
            DesktopToastController.shared.show(
                title: L10n.t("静默识别完成", "Silent OCR Complete"),
                message: count > 0
                    ? L10n.t("已复制 \(count) 字到剪贴板", count == 1 ? "Copied \(count) char to clipboard" : "Copied \(count) chars to clipboard")
                    : L10n.t("未检测到可识别文字", "No text detected")
            )
            return
        }
        ResultPanelController.shared.show(result: result) { [weak self] in
            self?.openControlCenter()
        }
        if !result.text.isEmpty && PluginManager.shared.enabledCount > 0 {
            let capturedText = result.text
            Task { @MainActor in
                let directives = await PluginHostRuntime.shared.runOnOCRText(capturedText)
                guard !directives.isEmpty else { return }
                for toast in directives where toast.type == "toast" {
                    DesktopToastController.shared.show(title: toast.title, message: toast.body)
                }
                let inlineCards = directives.filter { $0.type == "inline_card" }
                if !inlineCards.isEmpty {
                    ResultPanelController.shared.applyPluginDirectives(inlineCards)
                }
            }
        }
    }
}
