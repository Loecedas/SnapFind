import AppKit
import Darwin.malloc
import QuartzCore
import UniformTypeIdentifiers

@MainActor
final class ControlCenterController: NSObject, NSWindowDelegate {
    static let shared = ControlCenterController()

    private let state = AppState.shared
    private var downloader: ModelDownloadManager { ModelDownloadManager.shared }
    private var window: NSWindow?
    var isVisible: Bool { window?.isVisible == true }
    private struct ProgressBinding {
        weak var statusLabel: NSTextField?
        weak var track: NSView?
        weak var fill: NSView?
        var fillWidth: NSLayoutConstraint?
    }
    private var progressBindings: [String: ProgressBinding] = [:]
    private weak var runtimeBannerSubtitle: NSTextField?
    private var lastDownloadSignature: String = ""
    private var sidebarButtons: [SidebarButton] = []
    private var pageStack: NSStackView?
    private var contentScrollView: NSScrollView?
    private var contentWidthLock: NSLayoutConstraint?
    private var isDevDrawerExpanded = false
    private var pluginManager: PluginManager { PluginManager.shared }

    var onTriggerCapture: (() -> Void)?
    var onTriggerClipboardOCR: (() -> Void)?

    private override init() {
        super.init()
    }

    /// Triggered right before interactive capture so caches do not stack with overlay + OCR peak RAM.
    func trimCachesForCapture() {
        LucideImage.clearCache()
        AppBrandIcon.clearCache()
        URLCache.shared.removeAllCachedResponses()
        malloc_zone_pressure_relief(nil, 0)
    }

    func configure(onCapture: @escaping () -> Void, onClipboard: @escaping () -> Void) {
        onTriggerCapture = onCapture
        onTriggerClipboardOCR = onClipboard
    }

    func show(tab: SidebarTab? = nil) {
        if let tab { state.selectedTab = tab }
        state.refreshSystemStatus()
        if let window {
            NSApp.unhide(nil)
            window.orderFrontRegardless()
            window.makeKey()
            NSApp.activate(ignoringOtherApps: true)
            rebuildPage(animated: false)
            return
        }
        buildWindow()
        NSApp.unhide(nil)
        window?.orderFrontRegardless()
        window?.makeKey()
        NSApp.activate(ignoringOtherApps: true)
        DispatchQueue.main.async { [weak self] in self?.layoutContent() }
    }

    private func buildWindow() {
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 880, height: 590),
            styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.title = L10n.t("SnapFind 设置", "SnapFind Settings")
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.isMovableByWindowBackground = true
        window.minSize = NSSize(width: 820, height: 540)
        window.isOpaque = true
        window.displaysWhenScreenProfileChanges = false
        NSWindow.allowsAutomaticWindowTabbing = false
        window.center()
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.backgroundColor = Theme.page

        let root = NSView()

        let sidebar = buildSidebar()
        let divider = NSView()
        divider.translatesAutoresizingMaskIntoConstraints = false
        divider.wantsLayer = true
        divider.layer?.backgroundColor = Theme.line.cgColor

        let content = buildContent()
        root.addSubview(sidebar)
        root.addSubview(divider)
        root.addSubview(content)
        NSLayoutConstraint.activate([
            sidebar.leadingAnchor.constraint(equalTo: root.leadingAnchor),
            sidebar.topAnchor.constraint(equalTo: root.topAnchor),
            sidebar.bottomAnchor.constraint(equalTo: root.bottomAnchor),
            sidebar.widthAnchor.constraint(equalToConstant: 196),
            divider.leadingAnchor.constraint(equalTo: sidebar.trailingAnchor),
            divider.topAnchor.constraint(equalTo: root.topAnchor),
            divider.bottomAnchor.constraint(equalTo: root.bottomAnchor),
            divider.widthAnchor.constraint(equalToConstant: 1),
            content.leadingAnchor.constraint(equalTo: divider.trailingAnchor),
            content.trailingAnchor.constraint(equalTo: root.trailingAnchor),
            content.topAnchor.constraint(equalTo: root.topAnchor),
            content.bottomAnchor.constraint(equalTo: root.bottomAnchor)
        ])

        window.contentView = root
        self.window = window
        // Observers are attached lazily when visiting .ocr / .plugins / .about so opening
        // Control Center on General does not eagerly allocate model catalogs or scan plugins.
        rebuildPage(animated: false)
    }

    private func buildSidebar() -> NSView {
        let sidebar = NSView()
        sidebar.translatesAutoresizingMaskIntoConstraints = false
        sidebar.wantsLayer = true
        sidebar.layer?.backgroundColor = Theme.sidebar.cgColor

        sidebarButtons = SidebarTab.allCases.map { tab in
            let button = SidebarButton(tab: tab)
            button.onClick = { [weak self] tab in self?.select(tab) }
            return button
        }

        // 44pt top inset leaves breathing room below macOS traffic-light buttons in fullSizeContentView mode.
        let stack = makeVStack(sidebarButtons, spacing: 2, fill: true, edgeInsets: NSEdgeInsets(top: 44, left: 8, bottom: 16, right: 8))
        sidebar.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: sidebar.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: sidebar.trailingAnchor),
            stack.topAnchor.constraint(equalTo: sidebar.topAnchor),
            stack.bottomAnchor.constraint(lessThanOrEqualTo: sidebar.bottomAnchor)
        ])
        updateSidebarSelection()
        return sidebar
    }

    private func buildContent() -> NSScrollView {
        let scroll = ThinScrollView()
        scroll.translatesAutoresizingMaskIntoConstraints = false
        scroll.drawsBackground = false
        scroll.automaticallyAdjustsContentInsets = false
        scroll.contentInsets = NSEdgeInsets(top: 0, left: 0, bottom: 0, right: 0)
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.scrollerStyle = .overlay
        scroll.borderType = .noBorder

        let document = FlippedDocumentView()
        document.translatesAutoresizingMaskIntoConstraints = true
        document.frame = NSRect(x: 0, y: 0, width: 1, height: 1)
        let stack = makeVStack([], spacing: 16, alignment: .leading)
        stack.translatesAutoresizingMaskIntoConstraints = true
        stack.frame = NSRect(x: 36, y: 36, width: 1, height: 1)
        document.addSubview(stack)
        scroll.documentView = document
        self.pageStack = stack
        self.contentScrollView = scroll
        return scroll
    }

    private func layoutContent(preserveScroll: Bool = false) {
        guard let scroll = contentScrollView, let document = scroll.documentView, let stack = pageStack else { return }
        let clip = scroll.contentView.bounds.size
        guard clip.width > 80 else { return }
        let topInset: CGFloat = 24
        let savedOrigin = scroll.contentView.bounds.origin
        stack.frame.size.width = max(320, clip.width - 72)
        stack.layoutSubtreeIfNeeded()
        let stackHeight = max(1, stack.fittingSize.height)
        stack.frame = NSRect(x: 36, y: topInset, width: max(320, clip.width - 72), height: stackHeight)
        stack.layoutSubtreeIfNeeded()
        let docHeight = max(clip.height, stackHeight + topInset + 32)
        document.frame = NSRect(x: 0, y: 0, width: clip.width, height: docHeight)
        if preserveScroll {
            let maxY = max(0, docHeight - clip.height)
            scroll.contentView.scroll(to: NSPoint(x: 0, y: min(savedOrigin.y, maxY)))
        } else {
            scroll.contentView.scroll(to: .zero)
        }
        scroll.reflectScrolledClipView(scroll.contentView)
        let scrollable = docHeight > clip.height + 1
        scroll.hasVerticalScroller = scrollable
        if let thin = scroll as? ThinScrollView, scrollable {
            thin.ensureThinScroller()
            if !preserveScroll {
                scroll.flashScrollers()
            }
        }
    }

    private func select(_ tab: SidebarTab) {
        guard state.selectedTab != tab else { return }
        HotKeyRecorderController.shared.stop(state: state)
        state.selectedTab = tab
        if tab == .permissions {
            state.refreshSystemStatus()
        }
        updateSidebarSelection()
        rebuildPage(animated: true)
    }

    private func updateSidebarSelection() {
        for button in sidebarButtons {
            button.setTitle(button.tab.localizedTitle)
            button.setActive(button.tab == state.selectedTab)
        }
        let thirdPartyCount = state.plugins.filter { !$0.builtin }.count
        sidebarButtons.first(where: { $0.tab == .plugins })?.setBadge(thirdPartyCount)
    }

    private func downloadStructureSignature() -> String {
        downloader.activeDownloads
            .map { "\($0.id)|\($0.isFailed ? 1 : 0)|\($0.isCompleted ? 1 : 0)" }
            .joined(separator: ";")
    }

    private func updateActiveDownloadProgressInPlace() {
        for task in downloader.activeDownloads where !task.isCompleted && !task.isFailed {
            if task.id == ModelDownloadManager.onnxRuntimeDownloadTaskID {
                runtimeBannerSubtitle?.stringValue = task.statusText
                continue
            }
            guard var binding = progressBindings[task.id] else { continue }
            let pct = min(99, max(0, Int(floor(task.progress * 100))))
            binding.statusLabel?.stringValue = task.statusText.contains("%") ? task.statusText : "\(task.statusText) · \(pct)%"
            if let track = binding.track, let fill = binding.fill {
                binding.fillWidth?.isActive = false
                let fraction = CGFloat(min(0.99, max(0.02, task.progress)))
                let nextWidth = fill.widthAnchor.constraint(equalTo: track.widthAnchor, multiplier: fraction)
                nextWidth.isActive = true
                binding.fillWidth = nextWidth
                progressBindings[task.id] = binding
            }
        }
    }

    private func rebuildPage(animated: Bool = false) {
        guard let pageStack else { return }
        progressBindings.removeAll(keepingCapacity: false)
        runtimeBannerSubtitle = nil
        lastDownloadSignature = downloadStructureSignature()
        for view in pageStack.arrangedSubviews {
            pageStack.removeArrangedSubview(view)
            view.removeFromSuperview()
        }
        let views: [NSView]
        switch state.selectedTab {
        case .general:
            views = generalPage()
        case .shortcuts:
            views = shortcutsPage()
        case .capture:
            views = capturePage()
        case .ocr:
            if downloader.onInstalledKeysChanged == nil {
                downloader.onInstalledKeysChanged = { [weak self] in
                    guard let self, self.state.selectedTab == .ocr, self.window?.isVisible == true else { return }
                    self.rebuildPage(animated: false)
                }
                downloader.onDownloadsChanged = { [weak self] in
                    guard let self, self.state.selectedTab == .ocr, self.window?.isVisible == true else { return }
                    let sig = self.downloadStructureSignature()
                    if sig == self.lastDownloadSignature {
                        self.updateActiveDownloadProgressInPlace()
                    } else {
                        self.rebuildPage(animated: false)
                    }
                }
            }
            views = ocrPage()
        case .plugins:
            if PluginManager.shared.onStateChanged == nil {
                PluginManager.shared.onStateChanged = { [weak self] in
                    guard let self, self.state.selectedTab == .plugins, self.window?.isVisible == true else { return }
                    self.rebuildPage(animated: false)
                }
            }
            views = pluginsPage()
        case .permissions:
            views = permissionsPage()
        case .about:
            if UpdateManager.shared.onStateChanged == nil {
                UpdateManager.shared.onStateChanged = { [weak self] in
                    guard let self, self.state.selectedTab == .about, self.window?.isVisible == true else { return }
                    self.rebuildPage(animated: false)
                }
            }
            views = aboutPage()
        }
        for view in views {
            pageStack.addArrangedSubview(view)
            view.widthAnchor.constraint(equalTo: pageStack.widthAnchor).isActive = true
        }
        layoutContent()
        updateSidebarSelection()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
            LucideImage.clearCache()
            malloc_zone_pressure_relief(nil, 0)
        }

    }


    private func pageHeader(_ title: String, _ subtitle: String, accessory: NSView? = nil) -> NSView {
        let text = makeVStack([
            makeLabel(title, size: 22, weight: .semibold),
            makeLabel(subtitle, size: 12.5, color: .secondaryLabelColor, lines: 0)
        ], spacing: 4, fill: true)
        if let accessory {
            return accessoryRow(text: text, accessories: [accessory], spacing: 12, verticalPadding: 0, accessoryAlignment: .centerY)
        }
        return text
    }

    private func sectionTitle(_ title: String, _ desc: String) -> NSView {
        makeVStack([
            makeLabel(title, size: 14, weight: .semibold),
            makeLabel(desc, size: 12, color: .secondaryLabelColor, lines: 0)
        ], spacing: 3, fill: true)
    }

    private func card(_ views: [NSView], spacing: CGFloat = 12) -> NSView {
        let content = makeVStack(views, spacing: spacing, fill: true)
        return CardView(content: content)
    }

    private func pinNaturalWidth(_ view: NSView) {
        view.setContentHuggingPriority(.init(751), for: .horizontal)
        let width = view.fittingSize.width
        guard width > 0 else { return }
        let constraint = view.widthAnchor.constraint(equalToConstant: width)
        constraint.priority = .init(751)
        constraint.isActive = true
    }

    private func accessoryRow(
        leading: NSView? = nil,
        text: NSView,
        accessories: [NSView] = [],
        spacing: CGFloat = 12,
        verticalPadding: CGFloat = 10,
        minHeight: CGFloat = 0,
        accessoryAlignment: NSLayoutConstraint.Attribute = .centerY
    ) -> NSView {
        let row = NSView()
        row.translatesAutoresizingMaskIntoConstraints = false
        text.translatesAutoresizingMaskIntoConstraints = false
        row.addSubview(text)

        var constraints: [NSLayoutConstraint] = [
            text.topAnchor.constraint(greaterThanOrEqualTo: row.topAnchor, constant: verticalPadding),
            text.bottomAnchor.constraint(lessThanOrEqualTo: row.bottomAnchor, constant: -verticalPadding),
            text.centerYAnchor.constraint(equalTo: row.centerYAnchor)
        ]

        if let leading {
            leading.translatesAutoresizingMaskIntoConstraints = false
            row.addSubview(leading)
            constraints += [
                leading.leadingAnchor.constraint(equalTo: row.leadingAnchor),
                leading.centerYAnchor.constraint(equalTo: row.centerYAnchor),
                leading.topAnchor.constraint(greaterThanOrEqualTo: row.topAnchor),
                leading.bottomAnchor.constraint(lessThanOrEqualTo: row.bottomAnchor),
                text.leadingAnchor.constraint(equalTo: leading.trailingAnchor, constant: spacing)
            ]
        } else {
            constraints.append(text.leadingAnchor.constraint(equalTo: row.leadingAnchor))
        }

        var previous = text
        for accessory in accessories {
            pinNaturalWidth(accessory)
            accessory.translatesAutoresizingMaskIntoConstraints = false
            row.addSubview(accessory)
            constraints += [
                accessory.leadingAnchor.constraint(equalTo: previous.trailingAnchor, constant: spacing),
                accessory.topAnchor.constraint(greaterThanOrEqualTo: row.topAnchor, constant: verticalPadding),
                accessory.bottomAnchor.constraint(lessThanOrEqualTo: row.bottomAnchor, constant: -verticalPadding)
            ]
            switch accessoryAlignment {
            case .top:
                constraints.append(accessory.topAnchor.constraint(equalTo: row.topAnchor, constant: verticalPadding))
            case .bottom:
                constraints.append(accessory.bottomAnchor.constraint(equalTo: row.bottomAnchor, constant: -verticalPadding))
            default:
                constraints.append(accessory.centerYAnchor.constraint(equalTo: row.centerYAnchor))
            }
            previous = accessory
        }
        constraints.append(previous.trailingAnchor.constraint(equalTo: row.trailingAnchor))
        if minHeight > 0 {
            constraints.append(row.heightAnchor.constraint(greaterThanOrEqualToConstant: minHeight))
        }
        NSLayoutConstraint.activate(constraints)
        return row
    }

    private func settingRow(_ title: String, hint: String, control: NSView, divider: Bool = true) -> NSView {
        let text = makeVStack([
            makeLabel(title, size: 13.5, weight: .medium),
            makeLabel(hint, size: 12, color: .secondaryLabelColor, lines: 0)
        ], spacing: 2, fill: true)
        let row = accessoryRow(text: text, accessories: [control], spacing: 16, verticalPadding: 12, minHeight: 40)
        if divider {
            return makeVStack([row, DividerLine()], spacing: 0, fill: true)
        }
        return row
    }

    private func toggleRow(_ title: String, hint: String, isOn: Bool, enabled: Bool = true, divider: Bool = true, toggleOut: ((SwitchControl) -> Void)? = nil, onChange: @escaping (Bool) -> Void) -> NSView {
        let toggle = SwitchControl(isOn: isOn)
        toggle.onChange = onChange
        toggle.alphaValue = enabled ? 1 : 0.45
        toggle.isEnabled = enabled
        toggleOut?(toggle)
        return settingRow(title, hint: hint, control: toggle, divider: divider)
    }

    private func note(_ text: String, icon: LucideIcon = .shield, color: NSColor = Theme.accent) -> NSView {
        let label = makeLabel(text, size: 12, color: .secondaryLabelColor, lines: 0)
        let row = makeHStack([makeIconView(icon, size: 16, color: color), label], spacing: 8, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 10, left: 12, bottom: 10, right: 12))
        let view = RoundedBoxView(radius: 8, fillColor: Theme.subtle, strokeColor: Theme.line, borderWidth: 1)
        view.addSubview(row)
        NSLayoutConstraint.activate([
            row.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            row.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            row.topAnchor.constraint(equalTo: view.topAnchor),
            row.bottomAnchor.constraint(equalTo: view.bottomAnchor)
        ])
        return view
    }

    private func alert(title: String, message: String, confirmTitle: String? = nil, onConfirm: @escaping () -> Void) {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        alert.addButton(withTitle: confirmTitle ?? L10n.t("确定", "OK"))
        alert.addButton(withTitle: L10n.t("取消", "Cancel"))
        if alert.runModal() == .alertFirstButtonReturn { onConfirm() }
    }

    private func handleEngineSelection(_ newEngine: OCREngineKind) {
        state.selectedEngine = (newEngine == .rapidOCR) ? .rapidOCR : .appleVision
        rebuildPage(animated: false)
    }

    private func handleTierSelection(_ newTier: ModelTier) {
        state.selectedTier = newTier
        if !downloader.isTierInstalled(engine: .rapidOCR, tier: newTier) {
            downloader.downloadTier(engine: .rapidOCR, tier: newTier)
        }
        rebuildPage(animated: false)
    }


    private func generalPage() -> [NSView] {
        let language = DropdownControl(items: ["简体中文", "English"], selectedIndex: state.uiLanguage == "English" ? 1 : 0, width: 200)
        language.onSelect = { [weak self] index in
            guard let self else { return }
            let nextLang = index == 1 ? "English" : "简体中文"
            guard self.state.uiLanguage != nextLang else { return }
            self.state.uiLanguage = nextLang
            self.window?.title = L10n.t("SnapFind 设置", "SnapFind Settings")
            self.rebuildPage(animated: false)
        }

        let engineIndex = SearchEngineKind.allCases.firstIndex(of: state.searchEngine) ?? 0
        let search = DropdownControl(items: SearchEngineKind.allCases.map(\.localizedLabel), selectedIndex: engineIndex, width: 200)
        search.onSelect = { [weak self] index in
            self?.state.searchEngine = SearchEngineKind.allCases[index]
        }

        let fontIndex = ResultFontChoice.allCases.firstIndex(of: state.resultFontSize) ?? 1
        let font = DropdownControl(items: ResultFontChoice.allCases.map(\.localizedLabel), selectedIndex: fontIndex, width: 200)
        font.onSelect = { [weak self] index in
            self?.state.resultFontSize = ResultFontChoice.allCases[index]
        }

        let singleIndex = TrayClickAction.allCases.firstIndex(of: state.traySingleClickAction) ?? 0
        let single = DropdownControl(items: TrayClickAction.allCases.map(\.localizedLabel), selectedIndex: singleIndex, width: 200)
        single.onSelect = { [weak self] index in
            self?.state.traySingleClickAction = TrayClickAction.allCases[index]
        }

        let doubleIndex = TrayClickAction.allCases.firstIndex(of: state.trayDoubleClickAction) ?? 1
        let double = DropdownControl(items: TrayClickAction.allCases.map(\.localizedLabel), selectedIndex: doubleIndex, width: 200)
        double.onSelect = { [weak self] index in
            self?.state.trayDoubleClickAction = TrayClickAction.allCases[index]
        }

        let appearance = card([
            sectionTitle(
                L10n.t("界面与默认行为", "Interface & Defaults"),
                L10n.t("这些设置只影响本机上的 SnapFind，不会上传或同步。", "These settings apply locally to SnapFind on this Mac and are never uploaded.")
            ),
            settingRow(
                L10n.t("界面语言", "Interface Language"),
                hint: L10n.t("切换后界面立即更新，无需重启。", "Updates all menus and settings immediately without restarting."),
                control: language
            ),
            settingRow(
                L10n.t("默认搜索引擎", "Default Search Engine"),
                hint: L10n.t("在结果卡片中按 Enter 时使用，默认必应。", "Used when pressing Enter in the result panel."),
                control: search
            ),
            settingRow(
                L10n.t("结果字号", "Result Font Size"),
                hint: L10n.t("仅作用于结果卡片，不改变 OCR 文本。", "Applies only to the result panel preview."),
                control: font
            ),
            settingRow(
                L10n.t("单击菜单栏图标", "Menu Bar Single Click"),
                hint: L10n.t("左键单击菜单栏图标时的操作。", "Action triggered by single-clicking the menu bar icon."),
                control: single
            ),
            settingRow(
                L10n.t("双击菜单栏图标", "Menu Bar Double Click"),
                hint: L10n.t("左键双击菜单栏图标时的操作，默认截图 OCR。", "Action triggered by double-clicking the menu bar icon."),
                control: double,
                divider: false
            )
        ])

        let startup = card([
            sectionTitle(
                L10n.t("启动与更新", "Startup & Updates"),
                L10n.t("后台运行与更新检查保持安静：不收集使用数据，更新检查只读取公开版本信息。", "Quiet background behavior with zero telemetry; update checks read public release metadata only.")
            ),
            toggleRow(
                L10n.t("开机自动启动", "Launch at Login"),
                hint: L10n.t("登录 macOS 后自动运行，可随时用快捷键呼出。", "Start SnapFind automatically when you sign in to macOS."),
                isOn: state.launchAtLogin
            ) { [weak self] value in
                self?.state.setLaunchAtLogin(value)
            },
            toggleRow(
                L10n.t("启动时检查更新", "Check for Updates on Launch"),
                hint: L10n.t("只连接 GitHub 检查新版本。", "Connects only to GitHub Releases to check for newer builds."),
                isOn: state.checkUpdatesOnLaunch,
                divider: false
            ) { [weak self] value in
                self?.state.checkUpdatesOnLaunch = value
            },
            note(L10n.t("截图、识别文本和设置仅保存在本机；更新检查不会携带识别文本。", "Captures, recognized text, and preferences stay strictly on your Mac."))
        ])

        return [
            pageHeader(
                L10n.t("通用", "General"),
                L10n.t("设置界面语言、默认搜索引擎和结果字号，修改会自动保存。", "Configure language, default search engine, and menu bar actions. Changes save automatically.")
            ),
            appearance,
            startup
        ]
    }

    private func shortcutsPage() -> [NSView] {
        let reset = ActionButton(L10n.t("恢复默认", "Reset Defaults"), icon: .rotate, style: .secondary, height: 30)
        reset.onClick = { [weak self] in
            self?.state.resetAllHotKeys()
            self?.rebuildPage(animated: false)
            DesktopToastController.shared.show(
                title: L10n.t("快捷键", "Hotkeys"),
                message: L10n.t("已恢复全部默认快捷键", "Restored all default hotkeys")
            )
        }

        let headerRow = accessoryRow(
            text: sectionTitle(
                L10n.t("全局快捷键", "Global Hotkeys"),
                L10n.t("点击按键槽录制组合键（需含 ⌘、⌥ 或 ⌃），再次点击或按 Esc 取消，Backspace 清除。", "Click a slot to record (requires ⌘, ⌥, or ⌃). Click again or press Esc to cancel; Backspace clears.")
            ),
            accessories: [reset],
            spacing: 12,
            verticalPadding: 0
        )

        let capture = HotKeyRecorderButton(id: "capture", state: state, binding: state.captureHotKey)
        capture.onRecord = { [weak self] binding in
            self?.state.captureHotKey = binding
            self?.rebuildPage(animated: false)
        }
        capture.onReset = { [weak self] in
            self?.state.captureHotKey = .defaultCapture
            self?.rebuildPage(animated: false)
        }

        let control = HotKeyRecorderButton(id: "control", state: state, binding: state.controlHotKey)
        control.onRecord = { [weak self] binding in
            self?.state.controlHotKey = binding
            self?.rebuildPage(animated: false)
        }
        control.onReset = { [weak self] in
            self?.state.controlHotKey = .defaultControl
            self?.rebuildPage(animated: false)
        }

        let activeBindings = [state.captureHotKey, state.controlHotKey].filter { !$0.isEmpty }
        let hasDuplicate = Set(activeBindings.map { "\($0.modifiers)-\($0.keyCode)" }).count < activeBindings.count

        var globalViews: [NSView] = [
            headerRow,
            makeDivider(),
            hotkeyRow(L10n.t("截图 OCR", "Screenshot OCR"), hint: L10n.t("从任意窗口框选并识别文字。", "Select any region on screen to recognize text."), button: capture, divider: true),
            hotkeyRow(L10n.t("控制中心", "Control Center"), hint: L10n.t("打开或切回设置窗口。", "Open or bring forward the settings window."), button: control, divider: false)
        ]

        if hasDuplicate {
            globalViews.append(
                note(
                    L10n.t("检测到重复的全局快捷键组合，请修改其中一项以确保正常触发。", "Duplicate global hotkey detected. Change one of the conflicting bindings so both can trigger."),
                    icon: .warning,
                    color: Theme.warning
                )
            )
        } else {
            globalViews.append(
                note(
                    L10n.t("如果组合键被其他软件占用，macOS 会阻止注册，建议避开系统常用快捷键。", "If a combination is already claimed by another app, macOS blocks registration—pick an unused combo."),
                    icon: .info
                )
            )
        }

        let globalCard = card(globalViews, spacing: 10)

        // Keep strictly the original 2 result window shortcuts (Copy + Search).
        let shortcutPreview = makeHStack([
            shortcutCard(keys: ["⌘", "C"], title: L10n.t("复制", "Copy"), desc: L10n.t("复制当前文字并关闭结果卡片", "Copy recognized text and close the result panel")),
            shortcutCard(keys: ["Enter"], title: L10n.t("搜索", "Search"), desc: L10n.t("使用默认搜索引擎检索当前文字", "Search the recognized text using your default engine"))
        ], spacing: 12, alignment: .top)
        shortcutPreview.distribution = .fillEqually

        let resultCard = card([
            sectionTitle(
                L10n.t("结果窗口快捷键", "Result Window Shortcuts"),
                L10n.t("仅在结果窗口内生效，不占用全局快捷键。", "Active only inside the OCR result panel; does not claim global hotkeys.")
            ),
            makeDivider(),
            shortcutPreview
        ])

        return [
            pageHeader(
                L10n.t("快捷键", "Hotkeys"),
                L10n.t("点击按键槽后直接按下组合键即生效；再次点击可取消录制。", "Click any hotkey slot and press your desired combination; click again to cancel.")
            ),
            globalCard,
            resultCard
        ]
    }

    private func hotkeyRow(_ title: String, hint: String, button: HotKeyRecorderButton, divider: Bool) -> NSView {
        let text = makeVStack([
            makeLabel(title, size: 13.5, weight: .medium),
            makeLabel(hint, size: 12, color: .secondaryLabelColor, lines: 0)
        ], spacing: 2, fill: true)
        let reset = ActionButton("", icon: .rotate, style: .secondary, height: 34, minWidth: 34)
        reset.toolTip = L10n.t("恢复默认", "Reset Defaults")
        reset.onClick = { [weak button] in button?.onReset?() }
        let row = accessoryRow(text: text, accessories: [button, reset], spacing: 10, verticalPadding: 10, minHeight: 48)
        if divider {
            return makeVStack([row, DividerLine()], spacing: 0, fill: true)
        }
        return row
    }

    private func shortcutCard(keys: [String], title: String, desc: String) -> NSView {
        let keyRow = makeHStack(keys.map { KeycapView($0) }, spacing: 5, alignment: .centerY)
        pinNaturalWidth(keyRow)
        let content = makeVStack([
            makeHStack([keyRow, makeLabel(title, size: 12.5, weight: .medium, color: .labelColor)], spacing: 8, alignment: .centerY),
            makeLabel(desc, size: 12, color: .secondaryLabelColor, lines: 0)
        ], spacing: 7, fill: true)
        let box = CardView(content: content, padding: NSEdgeInsets(top: 12, left: 14, bottom: 12, right: 14), radius: 8, fillColor: Theme.subtle)
        return box
    }

    private func capturePage() -> [NSView] {
        var views: [NSView] = [
            pageHeader(
                L10n.t("截图与识别", "Capture & OCR"),
                L10n.t("控制框选后的自动复制、静默模式、连续框选与二维码识别，并保留原文的行序与列表排版。", "Configure post-capture copy, silent mode, multi-region selection, and barcode detection.")
            )
        ]

        if let error = state.lastCaptureError {
            let clear = ActionButton(L10n.t("清除", "Dismiss"), style: .secondary, height: 26)
            clear.onClick = { [weak self] in
                self?.state.lastCaptureError = nil
                self?.rebuildPage(animated: false)
            }
            let row = makeHStack([makeIconView(.warning, size: 16, color: Theme.warning), makeLabel(error, size: 12, color: .labelColor, lines: 0), makeFlexibleSpacer(), clear], spacing: 10, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 10, left: 12, bottom: 10, right: 12))
            let box = RoundedBoxView(radius: 8, fillColor: Theme.dangerSoft, strokeColor: Theme.danger.withAlphaComponent(0.2), borderWidth: 1)
            box.addSubview(row)
            NSLayoutConstraint.activate([
                row.leadingAnchor.constraint(equalTo: box.leadingAnchor),
                row.trailingAnchor.constraint(equalTo: box.trailingAnchor),
                row.topAnchor.constraint(equalTo: box.topAnchor),
                row.bottomAnchor.constraint(equalTo: box.bottomAnchor)
            ])
            views.append(box)
        }

        weak var silentToggleRef: SwitchControl?
        let autoCopyRow = toggleRow(
            L10n.t("识别后自动复制", "Auto-Copy After OCR"),
            hint: L10n.t("松开鼠标并识别完成后自动写入剪贴板。", "Automatically copy recognized text to the clipboard."),
            isOn: state.autoCopyAfterOCR
        ) { [weak self] value in
            self?.state.autoCopyAfterOCR = value
            silentToggleRef?.isEnabled = value
            silentToggleRef?.alphaValue = value ? 1 : 0.45
            if !value {
                silentToggleRef?.isOn = false
            }
        }

        let silentRow = toggleRow(
            L10n.t("框选后直接复制（静默模式）", "Silent Mode (Skip Result Panel)"),
            hint: L10n.t("文字直接写入剪贴板，不显示结果卡片。", "Copy straight to clipboard without opening the result window."),
            isOn: state.silentMode,
            enabled: state.autoCopyAfterOCR,
            toggleOut: { silentToggleRef = $0 }
        ) { [weak self] value in
            self?.state.silentMode = value
        }

        let behavior = card([
            sectionTitle(
                L10n.t("框选与识别行为", "Capture & Recognition Behavior"),
                L10n.t("不显示结果卡片依赖自动复制；关闭自动复制后会同步停用。", "Silent mode requires Auto-Copy and turns off automatically when Auto-Copy is disabled.")
            ),
            autoCopyRow,
            silentRow,
            toggleRow(
                L10n.t("连续框选", "Multi-Region Selection"),
                hint: L10n.t("支持同屏连续框选，以及点击「切换界面」跨窗口暂存与胶囊抽屉排序合并。", "Select multiple regions on screen or click Switch Window to stage clips across apps."),
                isOn: state.multiRegionMode
            ) { [weak self] value in
                self?.state.multiRegionMode = value
            },
            toggleRow(
                L10n.t("同时识别二维码 / 条形码", "Detect QR Codes & Barcodes"),
                hint: L10n.t("使用系统原生 Vision 引擎自动检测选区内的条码内容。", "Uses Apple Vision to decode QR codes and barcodes within your selection."),
                isOn: state.detectBarcodes,
                divider: false
            ) { [weak self] value in
                self?.state.detectBarcodes = value
            }
        ])

        let sampleBody = L10n.t("功能清单\n1. 截图 OCR\n2. 多段框选\n3. 本地识别", "Feature List\n1. Screenshot OCR\n2. Multi-Region\n3. Local Vision")
        let previewSource = sampleBox(title: L10n.t("框选内容", "Selected Region"), body: sampleBody, inner: true)
        let previewResult = sampleBox(title: L10n.t("识别结果", "Recognized Output"), body: sampleBody, inner: true)
        let previewRow = accessoryRow(
            text: previewSource,
            accessories: [makeIconView(.arrowRight, size: 16), previewResult],
            spacing: 8,
            verticalPadding: 0,
            accessoryAlignment: .centerY
        )
        previewSource.widthAnchor.constraint(equalTo: previewResult.widthAnchor).isActive = true

        let layout = card([
            accessoryRow(
                text: sectionTitle(
                    L10n.t("多行与列表排版", "Multiline & List Layout"),
                    L10n.t("识别结果遵循原文行序：两行仍是两行，列表项不会被合并。", "Preserves original line breaks and numbered/bulleted lists without collapsing lines.")
                ),
                accessories: [BadgeView(text: L10n.t("始终开启", "Always On"), icon: .check)],
                spacing: 12,
                verticalPadding: 0,
                accessoryAlignment: .top
            ),
            makeDivider(),
            previewRow,
            greenNote(L10n.t("行序、换行和列表编号由排版后处理保留；只有原文实际折行时才会换行。", "Line order and list indentation are preserved automatically during post-processing."))
        ])

        let region = card([
            accessoryRow(
                text: sectionTitle(
                    L10n.t("多区框选预览", "Multi-Region Preview"),
                    L10n.t("选区按添加顺序编号，识别前可继续追加或按 ⌘Z 撤销。", "Regions are numbered in order; draw more or press ⌘Z to undo before confirming.")
                ),
                accessories: [BadgeView(text: L10n.t("已选 3 段", "3 Regions"), color: .secondaryLabelColor, background: Theme.subtle, border: Theme.line)],
                spacing: 12,
                verticalPadding: 0,
                accessoryAlignment: .top
            ),
            makeDivider(),
            RegionPreviewView(),
            makeHStack([
                makeLabel(L10n.t("当前框选 3 段，识别顺序为 1 → 2 → 3。", "3 regions selected; OCR order is 1 → 2 → 3."), size: 12, color: .secondaryLabelColor),
                makeFlexibleSpacer(),
                makeLabel(L10n.t("拖动可继续追加 · ⌘Z 撤销 · Esc 取消", "Drag to add · ⌘Z Undo · Esc Cancel"), size: 12, color: .secondaryLabelColor)
            ], spacing: 8, alignment: .centerY)
        ])

        views.append(contentsOf: [behavior, layout, region])
        return views
    }

    private func sampleBox(title: String, body: String, inner: Bool) -> NSView {
        let label = makeLabel(title, size: 11, weight: .semibold, color: .secondaryLabelColor)
        let text = makeLabel(body, size: 12, color: .secondaryLabelColor, lines: 0)
        let content: NSView
        if inner {
            let innerBox = CardView(content: text, padding: NSEdgeInsets(top: 8, left: 10, bottom: 8, right: 10), radius: 6, fillColor: Theme.card)
            content = makeVStack([label, innerBox], spacing: 6, fill: true)
        } else {
            content = makeVStack([label, text], spacing: 5, fill: true)
        }
        let box = CardView(content: content, padding: NSEdgeInsets(top: 10, left: 10, bottom: 10, right: 10), radius: 8, fillColor: Theme.subtle)
        return box
    }

    private func greenNote(_ text: String) -> NSView {
        let label = makeLabel(text, size: 12, color: Theme.success, lines: 0)
        let row = makeHStack([makeIconView(.check, size: 13, color: Theme.success), label], spacing: 7, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 8, left: 10, bottom: 8, right: 10))
        let view = RoundedBoxView(radius: 8, fillColor: Theme.successSoft, strokeColor: Theme.successBorder, borderWidth: 1)
        view.addSubview(row)
        NSLayoutConstraint.activate([
            row.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            row.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            row.topAnchor.constraint(equalTo: view.topAnchor),
            row.bottomAnchor.constraint(equalTo: view.bottomAnchor)
        ])
        return view
    }

    private func ocrPage() -> [NSView] {
        let selectable = OCREngineKind.selectableCases
        let engineLabels = selectable.map(\.localizedDisplayName)
        let engineIndex = selectable.firstIndex(of: state.selectedEngine) ?? 0
        let engine = DropdownControl(items: engineLabels, selectedIndex: engineIndex, width: 200)
        engine.onSelect = { [weak self] index in
            guard index < selectable.count else { return }
            self?.handleEngineSelection(selectable[index])
        }

        let isVision = state.selectedEngine == .appleVision
        let runtimeReady = downloader.isOnnxRuntimeAvailable
        let selectedTierInstalled = downloader.isTierInstalled(engine: .rapidOCR, tier: state.selectedTier)
        let tags = isVision
            ? [
                L10n.t("简体中文", "Simplified Chinese"),
                L10n.t("繁体中文", "Traditional Chinese"),
                L10n.t("英语", "English"),
                L10n.t("日语", "Japanese"),
                L10n.t("韩语", "Korean"),
                L10n.t("拉丁语系", "Latin")
            ]
            : [
                L10n.t("PP-OCRv6 架构", "PP-OCRv6"),
                L10n.t("CPU 2 线程", "CPU 2-Thread"),
                L10n.t("识别完即刻释放", "Instant Exit Release"),
                L10n.t("一键下载运行库与模型", "One-Click Setup")
            ]
        let tagRow = makeHStack(tags.map { tagChip($0) }, spacing: 6, alignment: .centerY)

        let bannerTitle: String
        let bannerSubtitle: String
        if isVision {
            bannerTitle = L10n.t("Apple Vision 原生识别", "Apple Vision Native OCR")
            bannerSubtitle = L10n.t("macOS 系统内置 · 免下载 · 快捷键即刻响应", "Built into macOS · Zero downloads · Instant hotkey response")
        } else if runtimeReady && selectedTierInstalled {
            bannerTitle = L10n.t("ONNX Runtime · PP-OCRv6 \(state.selectedTier.rawValue) 已就绪", "ONNX Runtime · PP-OCRv6 \(state.selectedTier.rawValue) Ready")
            bannerSubtitle = L10n.t("本地离线推理 · 识别完成后子进程立即退出归零", "Local offline inference · Helper exits immediately (0 MB) after OCR")
        } else if let rtTask = downloader.activeDownload(for: ModelDownloadManager.onnxRuntimeDownloadTaskID) {
            bannerTitle = rtTask.isFailed
                ? L10n.t("ONNX Runtime 下载失败", "ONNX Runtime Download Failed")
                : L10n.t("正在准备 ONNX 运行库…", "Preparing ONNX Runtime…")
            bannerSubtitle = rtTask.statusText
        } else {
            bannerTitle = L10n.t("请选择下方 PP-OCRv6 模型下载", "Select a PP-OCRv6 Model Below")
            bannerSubtitle = runtimeReady
                ? L10n.t("未下载模型前，截图将自动使用 Apple Vision", "Captures automatically use Apple Vision until a model is downloaded")
                : L10n.t("点击下方模型的「下载」将自动补齐运行库；未下载前自动使用 Apple Vision", "Clicking Download below fetches the runtime automatically; uses Apple Vision until ready")
        }

        let bannerAccessories: [NSView] = []

        let bannerHeader = accessoryRow(
            leading: iconBox(.cpu, size: 20, box: 38),
            text: {
                let subLbl = makeLabel(bannerSubtitle, size: 12, color: .secondaryLabelColor, lines: 0)
                if !isVision { self.runtimeBannerSubtitle = subLbl }
                return makeVStack([
                    makeLabel(bannerTitle, size: 13, weight: .semibold),
                    subLbl
                ], spacing: 2, fill: true)
            }(),
            accessories: bannerAccessories,
            spacing: 14,
            verticalPadding: 0,
            minHeight: 38
        )
        let banner = CardView(content: makeVStack([bannerHeader, tagRow], spacing: 10, fill: true), padding: NSEdgeInsets(top: 14, left: 14, bottom: 14, right: 14), radius: 10, fillColor: Theme.accentSoft, strokeColor: Theme.accentBorder)

        var engineViews: [NSView] = [
            sectionTitle(
                L10n.t("识别引擎", "Recognition Engine"),
                L10n.t("默认使用系统自带 Apple Vision；如需使用本地开源模型，可切换至 ONNX Runtime。", "Uses macOS Apple Vision by default. Switch to ONNX Runtime for local PP-OCRv6 models.")
            ),
            settingRow(
                L10n.t("当前使用", "Active Engine"),
                hint: isVision
                    ? L10n.t("系统内置高精度识别，无需下载任何模型", "Native high-accuracy OCR with zero model downloads")
                    : L10n.t("本地离线推理，支持 tiny 与 small 两档模型", "Local offline inference with tiny and small models"),
                control: engine,
                divider: false
            ),
            banner
        ]

        if isVision {
            engineViews.append(
                note(
                    L10n.t("如需使用本地开源模型，可在上方下拉框随时切换至 ONNX Runtime 并下载 PP-OCRv6 模型。", "Switch to ONNX Runtime above anytime to download and use local PP-OCRv6 models."),
                    icon: .info
                )
            )
        }

        var views: [NSView] = [
            pageHeader(
                L10n.t("OCR 与语言", "OCR & Languages"),
                L10n.t("默认使用系统原生 Apple Vision，也可按需下载 PP-OCRv6 本地离线模型。", "Uses native macOS Apple Vision by default, or download local PP-OCRv6 models on demand.")
            ),
            card(engineViews)
        ]

        if !isVision {
            let open = ActionButton(L10n.t("打开目录", "Open Folder"), icon: .folder, style: .secondary, height: 28)
            open.onClick = { [weak self] in self?.downloader.openModelsFolder() }
            let header = accessoryRow(
                text: sectionTitle(
                    L10n.t("PP-OCRv6 模型", "PP-OCRv6 Models"),
                    L10n.t("选择适合的离线模型下载到本地，随时可切换或删除。", "Download an offline model locally. Switch or delete it anytime.")
                ),
                accessories: [open],
                spacing: 10,
                verticalPadding: 0
            )
            var tierViews: [NSView] = [header, makeDivider()]
            for (idx, tier) in ModelTier.allCases.enumerated() {
                tierViews.append(onnxTierRow(tier))
                if idx != ModelTier.allCases.count - 1 {
                    tierViews.append(DividerLine())
                }
            }
            views.append(card(tierViews))

            if let packs = downloader.catalog?.packs.filter({ !$0.files(for: .rapidOCR).isEmpty }), !packs.isEmpty {
                let resetDefault = ActionButton(
                    state.selectedLanguagePackID.isEmpty ? L10n.t("当前：默认多语言", "Active: Default Multilingual") : L10n.t("恢复默认多语言", "Use Default Multilingual"),
                    style: state.selectedLanguagePackID.isEmpty ? .tinted : .secondary,
                    height: 28
                )
                resetDefault.isEnabled = !state.selectedLanguagePackID.isEmpty
                resetDefault.onClick = { [weak self] in
                    self?.state.selectedLanguagePackID = ""
                    self?.rebuildPage(animated: false)
                }
                let packHeader = accessoryRow(
                    text: sectionTitle(
                        L10n.t("小语种专项增强包（可选）", "Script-Specific Packs (Optional)"),
                        L10n.t("PP-OCRv6 原生多语言（small 支持 50 种语言，tiny 为轻量多语言）；按需下载以下专项包以增强特定文字识别。", "PP-OCRv6 is natively multilingual (small supports 50 languages, tiny is lightweight multilingual). Download optional packs to boost specific scripts.")
                    ),
                    accessories: [resetDefault],
                    spacing: 10,
                    verticalPadding: 0
                )
                var packViews: [NSView] = [packHeader, makeDivider()]
                for (idx, pack) in packs.enumerated() {
                    packViews.append(onnxLanguagePackRow(pack))
                    if idx != packs.count - 1 {
                        packViews.append(DividerLine())
                    }
                }
                views.append(card(packViews))
            }
        }
        return views
    }

    private func onnxLanguagePackRow(_ pack: LanguagePackSpec) -> NSView {
        let installed = downloader.isPackInstalled(packID: pack.id, engine: .rapidOCR)
        let isActive = installed && state.selectedLanguagePackID == pack.id
        let downloadKey = "pack_rapid_\(pack.id)"
        let activeTask = downloader.activeDownload(for: downloadKey)
        let sizeText = ModelDownloadManager.formatBytes(pack.totalBytes(for: .rapidOCR))
        let isDownloading = (activeTask != nil && activeTask?.isCompleted == false && activeTask?.isFailed == false)

        let title = L10n.t(pack.nameZh, pack.nameEn)
        let coverage = L10n.t(pack.coverageZh, pack.coverageEn)
        let subline: String
        if let task = activeTask, !task.isCompleted {
            if task.isFailed {
                subline = task.statusText
            } else {
                let pct = min(99, max(0, Int(floor(task.progress * 100))))
                subline = task.statusText.contains("%") ? task.statusText : "\(task.statusText) · \(pct)%"
            }
        } else {
            subline = coverage
        }

        let nameRow = makeHStack([
            makeLabel(title, size: 13.5, weight: .medium),
            makeLabel(sizeText, size: 11.5, color: .secondaryLabelColor)
        ], spacing: 8, alignment: .centerY)
        let statusLabel = makeLabel(subline, size: 12, color: (activeTask?.isFailed == true) ? Theme.danger : .secondaryLabelColor, lines: 0)
        var textItems: [NSView] = [nameRow, statusLabel]

        if isDownloading, let task = activeTask {
            let progressTrack = NSView()
            progressTrack.translatesAutoresizingMaskIntoConstraints = false
            progressTrack.wantsLayer = true
            progressTrack.layer?.cornerRadius = 1.5
            progressTrack.layer?.backgroundColor = Theme.line.cgColor
            progressTrack.heightAnchor.constraint(equalToConstant: 3).isActive = true

            let progressFill = NSView()
            progressFill.translatesAutoresizingMaskIntoConstraints = false
            progressFill.wantsLayer = true
            progressFill.layer?.cornerRadius = 1.5
            progressFill.layer?.backgroundColor = Theme.accent.cgColor
            progressTrack.addSubview(progressFill)
            let fraction = CGFloat(min(0.99, max(0.02, task.progress)))
            let widthConstraint = progressFill.widthAnchor.constraint(equalTo: progressTrack.widthAnchor, multiplier: fraction)
            NSLayoutConstraint.activate([
                progressFill.leadingAnchor.constraint(equalTo: progressTrack.leadingAnchor),
                progressFill.topAnchor.constraint(equalTo: progressTrack.topAnchor),
                progressFill.bottomAnchor.constraint(equalTo: progressTrack.bottomAnchor),
                widthConstraint
            ])
            progressBindings[downloadKey] = ProgressBinding(statusLabel: statusLabel, track: progressTrack, fill: progressFill, fillWidth: widthConstraint)
            textItems.append(progressTrack)
        }

        var accessories: [NSView] = []
        if isDownloading {
            let cancelBtn = ActionButton(L10n.t("取消", "Cancel"), style: .secondary, height: 28)
            cancelBtn.onClick = { [weak self] in self?.downloader.cancelDownload(id: downloadKey) }
            accessories.append(cancelBtn)
        } else if installed {
            if isActive {
                let badge = BadgeView(text: L10n.t("使用中", "Active"), icon: .check)
                accessories.append(badge)
            } else {
                let useBtn = ActionButton(L10n.t("切换使用", "Use"), style: .secondary, height: 28)
                useBtn.onClick = { [weak self] in
                    self?.state.selectedLanguagePackID = pack.id
                    self?.rebuildPage(animated: false)
                }
                accessories.append(useBtn)
            }
            let delBtn = ActionButton("", icon: .trash, style: .secondary, height: 28)
            delBtn.toolTip = L10n.t("删除语种包", "Delete pack")
            delBtn.onClick = { [weak self] in
                guard let self else { return }
                if self.state.selectedLanguagePackID == pack.id {
                    self.state.selectedLanguagePackID = ""
                }
                self.downloader.removeLanguagePack(pack, engine: .rapidOCR)
            }
            accessories.append(delBtn)
        } else {
            let dlBtn = ActionButton(L10n.t("下载", "Download"), icon: .download, style: .secondary, height: 28)
            dlBtn.onClick = { [weak self] in
                self?.downloader.downloadLanguagePack(pack, engine: .rapidOCR)
            }
            accessories.append(dlBtn)
        }

        let glyphMap: [String: String] = [
            "cyrillic": "Ж",
            "arabic": "ع",
            "korean": "한",
            "devanagari": "अ",
            "thai": "ไ",
            "greek": "Ω",
            "latin": "À",
            "eslav": "Я",
            "tamil": "த",
            "telugu": "త"
        ]
        let glyphText = glyphMap[pack.id] ?? String(pack.id.prefix(2)).uppercased()
        let glyphBox = RoundedBoxView(radius: 8, fillColor: isActive ? Theme.accentSoft : Theme.subtle, strokeColor: isActive ? Theme.accent.withAlphaComponent(0.45) : Theme.line, borderWidth: 1)
        let glyphLabel = makeLabel(glyphText, size: 13.5, weight: .semibold, color: isActive ? Theme.accent : .secondaryLabelColor)
        glyphLabel.alignment = .center
        glyphBox.addSubview(glyphLabel)
        NSLayoutConstraint.activate([
            glyphBox.widthAnchor.constraint(equalToConstant: 32),
            glyphBox.heightAnchor.constraint(equalToConstant: 32),
            glyphLabel.centerXAnchor.constraint(equalTo: glyphBox.centerXAnchor),
            glyphLabel.centerYAnchor.constraint(equalTo: glyphBox.centerYAnchor)
        ])

        let leftStack = makeHStack([glyphBox, makeVStack(textItems, spacing: 3, fill: true)], spacing: 12, alignment: .centerY)
        return accessoryRow(
            text: leftStack,
            accessories: accessories,
            spacing: 8,
            verticalPadding: 6
        )
    }

    private func onnxTierRow(_ tier: ModelTier) -> NSView {
        let installed = downloader.isTierInstalled(engine: .rapidOCR, tier: tier)
        let isSelected = (state.selectedTier == tier)
        let downloadKey = downloader.tierKey(engine: .rapidOCR, tier: tier)
        let activeTask = downloader.activeDownload(for: downloadKey)
        let sizeText = ModelDownloadManager.formatBytes(downloader.tierTotalBytes(engine: .rapidOCR, tier: tier))

        let glyphText = tier == .tiny ? "T" : "S"
        let glyph = makeLabel(glyphText, size: 12.5, weight: .bold, color: isSelected && installed ? Theme.accent : .secondaryLabelColor)
        let glyphBox = RoundedBoxView(radius: 8, fillColor: isSelected && installed ? Theme.accentSoft : Theme.subtle, strokeColor: isSelected && installed ? Theme.accentBorder : Theme.line, borderWidth: 1)
        glyphBox.widthAnchor.constraint(equalToConstant: 34).isActive = true
        glyphBox.heightAnchor.constraint(equalToConstant: 34).isActive = true
        glyph.translatesAutoresizingMaskIntoConstraints = false
        glyphBox.addSubview(glyph)
        NSLayoutConstraint.activate([glyph.centerXAnchor.constraint(equalTo: glyphBox.centerXAnchor), glyph.centerYAnchor.constraint(equalTo: glyphBox.centerYAnchor)])

        let title = tier.localizedDisplayName
        let desc = tier == .tiny
            ? L10n.t("超轻量多语言快速版，适合日常截屏与低内存场景。", "Ultra-lightweight multilingual model; ideal for everyday screenshots.")
            : L10n.t("高精度多语言增强版，单模型支持 50 种语言及密集小字场景。", "High-accuracy multilingual model supporting 50 languages and dense small text.")

        let isDownloading = (activeTask != nil && activeTask?.isCompleted == false && activeTask?.isFailed == false)
        let subline: String
        if let task = activeTask, !task.isCompleted {
            if task.isFailed {
                subline = task.statusText
            } else {
                let pct = min(99, max(0, Int(floor(task.progress * 100))))
                subline = task.statusText.contains("%") ? task.statusText : "\(task.statusText) · \(pct)%"
            }
        } else {
            subline = desc
        }

        let nameRow = makeHStack([
            makeLabel(title, size: 14, weight: .medium),
            makeLabel(sizeText, size: 11.5, color: .secondaryLabelColor)
        ], spacing: 8, alignment: .centerY)
        let statusLabel = makeLabel(subline, size: 12, color: (activeTask?.isFailed == true) ? Theme.danger : .secondaryLabelColor, lines: 0)
        var textItems: [NSView] = [nameRow, statusLabel]

        if isDownloading, let task = activeTask {
            let progressTrack = NSView()
            progressTrack.translatesAutoresizingMaskIntoConstraints = false
            progressTrack.wantsLayer = true
            progressTrack.layer?.cornerRadius = 1.5
            progressTrack.layer?.backgroundColor = Theme.line.cgColor
            progressTrack.heightAnchor.constraint(equalToConstant: 3).isActive = true

            let progressFill = NSView()
            progressFill.translatesAutoresizingMaskIntoConstraints = false
            progressFill.wantsLayer = true
            progressFill.layer?.cornerRadius = 1.5
            progressFill.layer?.backgroundColor = Theme.accent.cgColor
            progressTrack.addSubview(progressFill)
            let fraction = CGFloat(min(0.99, max(0.02, task.progress)))
            let widthConstraint = progressFill.widthAnchor.constraint(equalTo: progressTrack.widthAnchor, multiplier: fraction)
            NSLayoutConstraint.activate([
                progressFill.leadingAnchor.constraint(equalTo: progressTrack.leadingAnchor),
                progressFill.topAnchor.constraint(equalTo: progressTrack.topAnchor),
                progressFill.bottomAnchor.constraint(equalTo: progressTrack.bottomAnchor),
                widthConstraint
            ])
            progressBindings[downloadKey] = ProgressBinding(statusLabel: statusLabel, track: progressTrack, fill: progressFill, fillWidth: widthConstraint)
            textItems.append(progressTrack)
        }

        let textCol = makeVStack(textItems, spacing: 3, fill: true)
        if isDownloading {
            textCol.setCustomSpacing(6, after: statusLabel)
        }

        let action: NSView
        if let task = activeTask, !task.isCompleted {
            if task.isFailed {
                let retry = ActionButton(L10n.t("重试", "Retry"), icon: .rotate, style: .secondary, height: 28, minWidth: 64)
                retry.onClick = { [weak self] in
                    self?.downloader.downloadTier(engine: .rapidOCR, tier: tier)
                    self?.rebuildPage(animated: false)
                }
                action = retry
            } else {
                let cancel = ActionButton(L10n.t("取消", "Cancel"), icon: .close, style: .secondary, height: 28, minWidth: 64)
                cancel.onClick = { [weak self] in
                    self?.downloader.cancelDownload(id: downloadKey)
                    self?.rebuildPage(animated: false)
                }
                action = cancel
            }
        } else if installed {
            var buttons: [NSView] = []
            if isSelected {
                buttons.append(BadgeView(text: L10n.t("当前使用", "Active"), icon: .check, height: 28))
            } else {
                let useBtn = ActionButton(L10n.t("使用", "Use"), style: .prominent, height: 28, minWidth: 64)
                useBtn.onClick = { [weak self] in
                    self?.state.selectedTier = tier
                    self?.rebuildPage(animated: false)
                }
                buttons.append(useBtn)
            }
            let remove = ActionButton(L10n.t("删除", "Delete"), icon: .trash, style: .destructive, height: 28, minWidth: 64)
            remove.onClick = { [weak self] in
                self?.downloader.removeTier(engine: .rapidOCR, tier: tier)
                self?.rebuildPage(animated: false)
            }
            buttons.append(remove)
            action = makeHStack(buttons, spacing: 8, alignment: .centerY)
        } else {
            let download = ActionButton(L10n.t("下载", "Download"), icon: .download, style: .prominent, height: 28, minWidth: 74)
            download.onClick = { [weak self] in
                self?.handleTierSelection(tier)
            }
            action = download
        }

        return accessoryRow(leading: glyphBox, text: textCol, accessories: [action], spacing: 13, verticalPadding: 12, minHeight: 58)
    }

    private func tagChip(_ text: String) -> NSView {
        let label = makeLabel(text, size: 11.5, color: .secondaryLabelColor)
        let view = RoundedBoxView(radius: 5, fillColor: Theme.card, strokeColor: Theme.accentBorder, borderWidth: 1)
        view.addSubview(label)
        label.translatesAutoresizingMaskIntoConstraints = false
        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: view.leadingAnchor, constant: 8),
            label.trailingAnchor.constraint(equalTo: view.trailingAnchor, constant: -8),
            label.topAnchor.constraint(equalTo: view.topAnchor, constant: 2),
            label.bottomAnchor.constraint(equalTo: view.bottomAnchor, constant: -2)
        ])
        return view
    }

    private func iconBox(_ icon: LucideIcon, size: CGFloat = 20, box: CGFloat = 38) -> NSView {
        let view = RoundedBoxView(radius: 8, fillColor: Theme.card, strokeColor: Theme.line, borderWidth: 1)
        view.widthAnchor.constraint(equalToConstant: box).isActive = true
        view.heightAnchor.constraint(equalToConstant: box).isActive = true
        let iconView = makeIconView(icon, size: size, color: Theme.accent)
        view.addSubview(iconView)
        NSLayoutConstraint.activate([iconView.centerXAnchor.constraint(equalTo: view.centerXAnchor), iconView.centerYAnchor.constraint(equalTo: view.centerYAnchor)])
        return view
    }

    private func packRow(_ pack: LanguagePackSpec) -> NSView {
        let installed = downloader.isPackInstalled(packID: pack.id, engine: state.selectedEngine)
        let glyph = makeLabel(String(pack.id.prefix(2)).uppercased(), size: 12, weight: .bold, color: .secondaryLabelColor)
        let glyphBox = RoundedBoxView(radius: 8, fillColor: Theme.subtle, strokeColor: Theme.line, borderWidth: 1)
        glyphBox.widthAnchor.constraint(equalToConstant: 34).isActive = true
        glyphBox.heightAnchor.constraint(equalToConstant: 34).isActive = true
        glyph.translatesAutoresizingMaskIntoConstraints = false
        glyphBox.addSubview(glyph)
        NSLayoutConstraint.activate([glyph.centerXAnchor.constraint(equalTo: glyphBox.centerXAnchor), glyph.centerYAnchor.constraint(equalTo: glyphBox.centerYAnchor)])

        let size = ModelDownloadManager.formatBytes(pack.totalBytes(for: state.selectedEngine))
        let name = makeHStack([makeLabel(pack.nameZh, size: 14), makeLabel(size, size: 11, color: .secondaryLabelColor)], spacing: 8, alignment: .centerY)
        let text = makeVStack([name, makeLabel(pack.coverageZh, size: 12, color: .secondaryLabelColor, lines: 0)], spacing: 2, fill: true)

        let action: NSView
        if installed {
            let remove = ActionButton(L10n.t("删除", "Delete"), icon: .trash, style: .destructive, height: 28, minWidth: 64)
            remove.onClick = { [weak self] in
                guard let self else { return }
                self.downloader.removeLanguagePack(pack, engine: self.state.selectedEngine)
                self.rebuildPage(animated: false)
            }
            action = makeHStack([BadgeView(text: L10n.t("已就绪", "Ready"), icon: .check), remove], spacing: 8, alignment: .centerY)
        } else {
            let download = ActionButton(L10n.t("下载", "Download"), icon: .download, style: .secondary, height: 28, minWidth: 64)
            download.onClick = { [weak self] in
                guard let self else { return }
                self.downloader.downloadLanguagePack(pack, engine: self.state.selectedEngine)
                self.rebuildPage(animated: false)
            }
            action = download
        }

        return accessoryRow(leading: glyphBox, text: text, accessories: [action], spacing: 13, verticalPadding: 12, minHeight: 58)
    }

    private func pluginsPage() -> [NSView] {
        let plugins = pluginManager.plugins
        let loaded = pluginManager.loadedCount
        let enabled = pluginManager.enabledCount

        let get = ActionButton(L10n.t("获取扩展插件", "Browse extensions"), icon: .external, style: .tinted, height: 30)
        get.onClick = {
            if let url = URL(string: "https://github.com/Loecedas/SnapFind.Plugin/releases") {
                NSWorkspace.shared.open(url)
            }
        }

        let checkTitle = pluginManager.isCheckingUpdates
            ? L10n.t("检查中…", "Checking…")
            : L10n.t("检查更新", "Check for updates")
        let check = ActionButton(checkTitle, icon: .rotate, style: .secondary, height: 30)
        check.isEnabled = !plugins.isEmpty && !pluginManager.isCheckingUpdates
        check.onClick = { [weak self] in
            self?.pluginManager.checkUpdates()
        }

        let importButton = ActionButton(L10n.t("导入扩展插件", "Import extension"), icon: .download, style: .prominent, height: 30)
        importButton.onClick = { [weak self] in
            self?.presentPluginImportPanel()
        }

        let open = ActionButton(L10n.t("打开扩展插件目录", "Open extensions folder"), icon: .folder, style: .secondary, height: 30)
        open.onClick = { [weak self] in self?.downloader.openPluginsFolder() }

        let refresh = ActionButton(L10n.t("刷新", "Refresh"), icon: .rotate, style: .secondary, height: 30)
        refresh.onClick = { [weak self] in
            guard let self else { return }
            self.pluginManager.lastStatusMessage = ""
            self.pluginManager.reload()
        }

        let toolbar = makeHStack([get, check, makeFlexibleSpacer(), importButton, open, refresh], spacing: 8, alignment: .centerY)
        pinNaturalWidth(get); pinNaturalWidth(check); pinNaturalWidth(importButton); pinNaturalWidth(open); pinNaturalWidth(refresh)

        let statusText = L10n.t("已加载 \(loaded) 个扩展插件 · 已启用 \(enabled) 个", "\(loaded) extensions loaded · \(enabled) enabled")
        let status = makeLabel(statusText, size: 12, color: .tertiaryLabelColor)

        let headerGroup = makeVStack([
            pageHeader(
                L10n.t("扩展插件", "Extensions"),
                L10n.t("扩展插件为可选功能，导入后立即加载，可随时停用或移除；基础截图与 OCR 不依赖扩展插件。", "Extensions are optional, load right after import, and can be disabled or removed at any time. Core capture and OCR work without them.")
            ),
            status
        ], spacing: 6, fill: true)

        if plugins.isEmpty {
            let dropZone = PluginDropZoneView(isCompact: false) { [weak self] urls in
                self?.importPluginFiles(urls)
            }
            dropZone.onClickSelect = { [weak self] in
                self?.presentPluginImportPanel()
            }
            return [headerGroup, toolbar, dropZone]
        }

        let listRows = plugins.map { pluginCardView(for: $0) }
        let listStack = makeVStack(listRows, spacing: 12, fill: true)
        let dropWrapper = PluginListDropContainer(content: listStack) { [weak self] urls in
            self?.importPluginFiles(urls)
        }
        return [headerGroup, toolbar, dropWrapper]
    }

    private func localizedPermissionName(_ raw: String) -> String {
        switch raw.lowercased() {
        case "network", "internet", "http":
            return L10n.t("网络访问", "Network")
        case "clipboard":
            return L10n.t("剪贴板", "Clipboard")
        case "screen", "screencapture", "capture", "screenshot":
            return L10n.t("屏幕截图", "Screen Capture")
        case "filesystem", "storage", "file":
            return L10n.t("本地文件", "Local Files")
        case "hotkey", "hotkeys":
            return L10n.t("全局快捷键", "Global Hotkeys")
        case "ocr":
            return L10n.t("OCR 引擎", "OCR Engine")
        case "config", "settings":
            return L10n.t("扩展插件配置", "Extension settings")
        case "ui":
            return L10n.t("界面扩展", "UI Extension")
        case "notifications", "notification":
            return L10n.t("系统通知", "Notifications")
        default:
            return raw
        }
    }

    private func pluginCardView(for plugin: InstalledPlugin) -> NSView {
        let isActive = plugin.isEnabled && plugin.isRunnableOnMacOS

        let iconBox = RoundedBoxView(radius: 10, fillColor: isActive ? Theme.accentSoft : Theme.subtle, strokeColor: isActive ? Theme.accentBorder : Theme.line, borderWidth: 1)
        iconBox.widthAnchor.constraint(equalToConstant: 40).isActive = true
        iconBox.heightAnchor.constraint(equalToConstant: 40).isActive = true
        let iconView = makeIconView(.plug, size: 20, color: isActive ? Theme.accent : .secondaryLabelColor)
        iconBox.addSubview(iconView)
        NSLayoutConstraint.activate([
            iconView.centerXAnchor.constraint(equalTo: iconBox.centerXAnchor),
            iconView.centerYAnchor.constraint(equalTo: iconBox.centerYAnchor)
        ])

        let nameLabel = makeLabel(plugin.displayName, size: 14.5, weight: .semibold, color: .labelColor)
        nameLabel.setContentCompressionResistancePriority(.required, for: .horizontal)
        nameLabel.setContentHuggingPriority(.defaultLow, for: .horizontal)

        var metaParts: [String] = ["v\(plugin.manifest.version)"]
        if let author = plugin.manifest.author, !author.isEmpty {
            metaParts.append(author)
        }
        let metaLabel = makeLabel(metaParts.joined(separator: " · "), size: 12, color: .tertiaryLabelColor)
        metaLabel.setContentCompressionResistancePriority(.defaultHigh, for: .horizontal)

        let titleMetaStack = makeVStack([nameLabel, metaLabel], spacing: 3, fill: true)
        titleMetaStack.setContentCompressionResistancePriority(.defaultHigh, for: .horizontal)

        let leftGroup = makeHStack([iconBox, titleMetaStack], spacing: 14, alignment: .centerY)
        leftGroup.setContentHuggingPriority(.defaultLow, for: .horizontal)

        var rightItems: [NSView] = []
        if plugin.hasUpdate, let remoteVer = plugin.latestRemoteVersion {
            let upd = ActionButton(L10n.t("有新版 v\(remoteVer)", "Update v\(remoteVer)"), icon: .external, style: .tinted, height: 26)
            pinNaturalWidth(upd)
            upd.onClick = {
                if let urlStr = plugin.latestDownloadURL, let url = URL(string: urlStr) {
                    NSWorkspace.shared.open(url)
                }
            }
            rightItems.append(upd)
        }

        let stateStr: String
        let stateColor: NSColor
        if !plugin.isRunnableOnMacOS {
            stateStr = L10n.t("暂不支持 macOS", "Windows Only")
            stateColor = Theme.warning
        } else if isActive {
            stateStr = L10n.t("已启用", "Enabled")
            stateColor = Theme.success
        } else {
            stateStr = L10n.t("已停用", "Disabled")
            stateColor = .tertiaryLabelColor
        }
        let stateLabel = makeLabel(stateStr, size: 12, weight: .semibold, color: stateColor)
        stateLabel.setContentCompressionResistancePriority(.required, for: .horizontal)
        rightItems.append(stateLabel)

        let toggle = SwitchControl(isOn: isActive)
        toggle.isEnabled = plugin.isRunnableOnMacOS
        if !plugin.isRunnableOnMacOS {
            toggle.alphaValue = 0.42
            toggle.toolTip = L10n.t("该扩展插件仅包含 Windows .NET DLL，暂无法在 macOS 上启用", "This extension only contains a Windows .NET DLL and cannot run on macOS yet")
        }
        toggle.onChange = { [weak self] enabled in
            self?.pluginManager.setEnabled(plugin.id, enabled: enabled)
        }
        rightItems.append(toggle)

        let rightGroup = makeHStack(rightItems, spacing: 10, alignment: .centerY)
        rightGroup.setContentHuggingPriority(.required, for: .horizontal)
        rightGroup.setContentCompressionResistancePriority(.required, for: .horizontal)

        let topRow = makeHStack([leftGroup, makeFlexibleSpacer(), rightGroup], spacing: 12, alignment: .centerY)

        var cardChildren: [NSView] = [topRow]

        if !plugin.displayDescription.isEmpty {
            let descLabel = makeLabel(plugin.displayDescription, size: 12, color: .secondaryLabelColor, lines: 0)
            cardChildren.append(descLabel)
        }

        if let perms = plugin.manifest.permissions, !perms.isEmpty {
            let permText = L10n.t("权限：", "Permissions: ") + perms.map { localizedPermissionName($0) }.joined(separator: " · ")
            let permLabel = makeLabel(permText, size: 11.5, color: .tertiaryLabelColor, lines: 0)
            cardChildren.append(permLabel)
        }

        if case .windowsOnly = plugin.runtimeKind {
            let winNote = makeLabel(
                L10n.t("该扩展插件当前仅包含 Windows .NET DLL，暂无法在 macOS 启用；待上游发布跨平台包后重新导入即可。", "This extension currently only contains a Windows .NET DLL; re-import once a cross-platform build is released."),
                size: 11.5,
                color: Theme.warning,
                lines: 0
            )
            cardChildren.append(winNote)
        }

        cardChildren.append(DividerLine())

        let folderBtn = ActionButton(L10n.t("目录", "Folder"), icon: .folder, style: .secondary, height: 28)
        pinNaturalWidth(folderBtn)
        folderBtn.onClick = {
            NSWorkspace.shared.open(plugin.directoryURL)
        }

        let deleteBtn = ActionButton(L10n.t("删除", "Delete"), icon: .trash, style: .destructive, height: 28)
        pinNaturalWidth(deleteBtn)
        deleteBtn.onClick = { [weak self] in
            guard let self else { return }
            self.alert(
                title: L10n.t("删除扩展插件「\(plugin.displayName)」？", "Delete “\(plugin.displayName)”?"),
                message: L10n.t("将删除本机的该扩展插件文件，此操作无法撤销。基础截图与 OCR 不受影响。", "This deletes the extension files from your Mac. You can’t undo this. Core capture and OCR are unaffected."),
                confirmTitle: L10n.t("删除", "Delete")
            ) {
                do {
                    try self.pluginManager.remove(id: plugin.id)
                } catch {
                    DesktopToastController.shared.show(
                        title: L10n.t("无法删除扩展插件", "Couldn't delete the extension"),
                        message: L10n.t("请关闭占用它的程序后重试。", "Close any app using it, then try again."),
                        isError: true
                    )
                }
            }
        }

        var footerList: [NSView] = [makeFlexibleSpacer()]
        if let settingsSchema = plugin.manifest.settings, !settingsSchema.isEmpty {
            let settingsBtn = ActionButton(L10n.t("设置", "Settings"), icon: .settings, style: .prominent, height: 28)
            pinNaturalWidth(settingsBtn)
            settingsBtn.onClick = { [weak self] in
                self?.presentPluginSettingsModal(for: plugin)
            }
            footerList.append(settingsBtn)
        }
        footerList.append(folderBtn)
        footerList.append(deleteBtn)

        let footerButtons = makeHStack(footerList, spacing: 8, alignment: .centerY)
        cardChildren.append(footerButtons)

        let body = makeVStack(cardChildren, spacing: 10, fill: true)
        return CardView(content: body, padding: NSEdgeInsets(top: 16, left: 20, bottom: 16, right: 20))
    }

    private func presentPluginSettingsModal(for plugin: InstalledPlugin) {
        guard let schema = plugin.manifest.settings, !schema.isEmpty else { return }

        let panel = NSPanel(
            contentRect: NSRect(x: 0, y: 0, width: 560, height: 500),
            styleMask: [.titled, .closable],
            backing: .buffered,
            defer: false
        )
        panel.title = "\(plugin.displayName) · " + L10n.t("设置", "Settings")
        panel.isFloatingPanel = true
        panel.center()

        let currentValues = pluginManager.loadSettings(for: plugin.id, schema: schema)
        var sections: [NSView] = []
        var textCollectors: [() -> Void] = []

        func buildSettingRow(_ desc: PluginSettingDescriptor) -> NSView {
            let descType = desc.type.lowercased()
            let rowTitle = descType == "action" ? desc.displayTitle : desc.displayLabel
            let titleLbl = makeLabel(rowTitle, size: 12.5, weight: .medium, lines: 2)
            var leftViews: [NSView] = [titleLbl]
            if let sub = desc.displayDescription, !sub.isEmpty {
                leftViews.append(makeLabel(sub, size: 11, color: .secondaryLabelColor, lines: 3))
            }
            let leftCol = makeVStack(leftViews, spacing: 2, fill: true)

            var accessories: [NSView] = []
            switch descType {
            case "bool":
                let isOn = (currentValues[desc.key] as? Bool) ?? false
                let sw = SwitchControl(isOn: isOn)
                sw.onChange = { [weak self] newVal in
                    self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: newVal)
                }
                accessories = [sw]

            case "enum":
                let vals = desc.values ?? []
                let labels = desc.displayValueLabels
                let curStr = currentValues[desc.key] as? String ?? (vals.first ?? "")
                let selIdx = vals.firstIndex(of: curStr) ?? 0
                let dd = DropdownControl(items: labels.isEmpty ? vals : labels, selectedIndex: selIdx, width: 190)
                dd.onSelect = { [weak self] idx in
                    guard idx >= 0 && idx < vals.count else { return }
                    self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: vals[idx])
                }
                accessories = [dd]

            case "action":
                let btnStyle: ActionButtonStyle
                switch (desc.buttonStyle ?? "").lowercased() {
                case "primary": btnStyle = .prominent
                case "danger": btnStyle = .destructive
                default: btnStyle = .secondary
                }
                let actionBtn = ActionButton(desc.displayLabel, style: btnStyle, height: 28)
                pinNaturalWidth(actionBtn)
                let actionKey = desc.actionId ?? desc.key
                actionBtn.onClick = {
                    guard case .macOSNative = plugin.runtimeKind else {
                        DesktopToastController.shared.show(
                            title: plugin.displayName,
                            message: L10n.t("此操作需等待该扩展插件完整适配 macOS 后启用", "Requires full macOS native support from the extension")
                        )
                        return
                    }
                    Task { @MainActor in
                        let directives = await PluginHostRuntime.shared.runAction(for: plugin, actionId: actionKey)
                        if directives.isEmpty {
                            DesktopToastController.shared.show(
                                title: plugin.displayName,
                                message: L10n.t("已触发「\(desc.displayLabel)」", "Triggered \"\(desc.displayLabel)\"")
                            )
                        } else {
                            for d in directives where d.type == "toast" {
                                DesktopToastController.shared.show(title: d.title, message: d.body)
                            }
                        }
                    }
                }
                accessories = [actionBtn]

            case "path":
                let curPath = currentValues[desc.key] as? String ?? ""
                let field = NSTextField(string: curPath)
                field.font = .systemFont(ofSize: 12)
                field.translatesAutoresizingMaskIntoConstraints = false
                field.widthAnchor.constraint(equalToConstant: 180).isActive = true
                textCollectors.append { [weak self] in
                    self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: field.stringValue)
                }
                let browseBtn = ActionButton(L10n.t("选择", "Browse"), icon: .folder, style: .secondary, height: 28)
                pinNaturalWidth(browseBtn)
                browseBtn.onClick = { [weak self] in
                    let openPanel = NSOpenPanel()
                    openPanel.canChooseFiles = false
                    openPanel.canChooseDirectories = true
                    openPanel.allowsMultipleSelection = false
                    if openPanel.runModal() == .OK, let url = openPanel.url {
                        field.stringValue = url.path
                        self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: url.path)
                    }
                }
                accessories = [field, browseBtn]

            case "hotkey":
                let fallback = currentValues[desc.key] as? String ?? ""
                let initialBinding = pluginManager.loadPluginHotKey(pluginId: plugin.id, key: desc.key, fallback: fallback)
                let recorder = HotKeyRecorderButton(id: "plugin.\(plugin.id).\(desc.key)", state: state, binding: initialBinding)
                recorder.onRecord = { [weak self, weak recorder] newBinding in
                    guard let self else { return }
                    self.pluginManager.savePluginHotKey(pluginId: plugin.id, key: desc.key, binding: newBinding)
                    recorder?.binding = newBinding
                }
                recorder.onReset = { [weak self, weak recorder] in
                    guard let self else { return }
                    self.pluginManager.savePluginHotKey(pluginId: plugin.id, key: desc.key, binding: nil)
                    recorder?.binding = self.pluginManager.loadPluginHotKey(pluginId: plugin.id, key: desc.key, fallback: fallback)
                }
                let resetBtn = ActionButton("", icon: .rotate, style: .secondary, height: 32, minWidth: 32)
                resetBtn.toolTip = L10n.t("恢复默认", "Reset Defaults")
                resetBtn.onClick = { [weak recorder] in recorder?.onReset?() }
                accessories = [recorder, resetBtn]

            case "secret":
                let field = NSSecureTextField(string: currentValues[desc.key] as? String ?? "")
                field.font = .systemFont(ofSize: 12)
                field.translatesAutoresizingMaskIntoConstraints = false
                field.widthAnchor.constraint(equalToConstant: 210).isActive = true
                textCollectors.append { [weak self] in
                    self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: field.stringValue)
                }
                accessories = [field]

            default:
                let rawVal: String
                if let s = currentValues[desc.key] as? String { rawVal = s }
                else if let n = currentValues[desc.key] as? Int { rawVal = "\(n)" }
                else if let d = currentValues[desc.key] as? Double { rawVal = "\(d)" }
                else { rawVal = "" }
                let field = NSTextField(string: rawVal)
                field.font = .systemFont(ofSize: 12)
                field.translatesAutoresizingMaskIntoConstraints = false
                field.widthAnchor.constraint(equalToConstant: 210).isActive = true
                textCollectors.append { [weak self] in
                    let txt = field.stringValue
                    if descType == "int", let num = Int(txt) {
                        self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: num)
                    } else {
                        self?.pluginManager.saveSetting(pluginId: plugin.id, key: desc.key, value: txt)
                    }
                }
                accessories = [field]
            }

            return accessoryRow(text: leftCol, accessories: accessories, spacing: 10, verticalPadding: 4, minHeight: 34)
        }

        var ungroupedRows: [NSView] = []
        for item in schema {
            if item.type.lowercased() == "group", let subItems = item.items, !subItems.isEmpty {
                if !ungroupedRows.isEmpty {
                    sections.append(CardView(content: makeVStack(ungroupedRows, spacing: 10, fill: true), padding: NSEdgeInsets(top: 12, left: 16, bottom: 12, right: 16)))
                    ungroupedRows.removeAll()
                }
                sections.append(makeLabel(item.displayLabel, size: 12, weight: .semibold, color: .secondaryLabelColor))
                var rows: [NSView] = []
                for (idx, sub) in subItems.enumerated() {
                    if idx > 0 { rows.append(DividerLine()) }
                    rows.append(buildSettingRow(sub))
                }
                sections.append(CardView(content: makeVStack(rows, spacing: 10, fill: true), padding: NSEdgeInsets(top: 12, left: 16, bottom: 12, right: 16)))
            } else {
                if !ungroupedRows.isEmpty { ungroupedRows.append(DividerLine()) }
                ungroupedRows.append(buildSettingRow(item))
            }
        }
        if !ungroupedRows.isEmpty {
            sections.append(CardView(content: makeVStack(ungroupedRows, spacing: 10, fill: true), padding: NSEdgeInsets(top: 12, left: 16, bottom: 12, right: 16)))
        }

        let contentStack = makeVStack(sections, spacing: 10, fill: true, edgeInsets: NSEdgeInsets(top: 16, left: 20, bottom: 16, right: 20))
        let docView = FlippedDocumentView()
        docView.translatesAutoresizingMaskIntoConstraints = false
        docView.addSubview(contentStack)
        NSLayoutConstraint.activate([
            contentStack.topAnchor.constraint(equalTo: docView.topAnchor),
            contentStack.leadingAnchor.constraint(equalTo: docView.leadingAnchor),
            contentStack.trailingAnchor.constraint(equalTo: docView.trailingAnchor),
            contentStack.bottomAnchor.constraint(equalTo: docView.bottomAnchor)
        ])

        let scroll = ThinScrollView()
        scroll.translatesAutoresizingMaskIntoConstraints = false
        scroll.hasVerticalScroller = true
        scroll.drawsBackground = false
        scroll.documentView = docView
        docView.widthAnchor.constraint(equalTo: scroll.contentView.widthAnchor).isActive = true

        let doneBtn = ActionButton(L10n.t("完成", "Done"), style: .prominent, height: 28, minWidth: 74)
        var savedOnClose = false
        let finishModal: () -> Void = {
            guard !savedOnClose else { return }
            savedOnClose = true
            for save in textCollectors { save() }
            NSApp.stopModal()
        }
        let closeObserver = NotificationCenter.default.addObserver(
            forName: NSWindow.willCloseNotification,
            object: panel,
            queue: .main
        ) { _ in
            finishModal()
        }
        doneBtn.onClick = {
            finishModal()
            panel.close()
        }
        let footer = makeHStack([makeLabel(L10n.t("修改自动保存", "Changes auto-saved"), size: 11, color: .secondaryLabelColor), makeFlexibleSpacer(), doneBtn], spacing: 8, alignment: .centerY)

        let root = NSView(frame: NSRect(x: 0, y: 0, width: 560, height: 500))
        root.wantsLayer = true
        root.layer?.backgroundColor = Theme.page.cgColor
        scroll.translatesAutoresizingMaskIntoConstraints = false
        footer.translatesAutoresizingMaskIntoConstraints = false
        root.addSubview(scroll)
        root.addSubview(footer)
        NSLayoutConstraint.activate([
            scroll.topAnchor.constraint(equalTo: root.topAnchor),
            scroll.leadingAnchor.constraint(equalTo: root.leadingAnchor),
            scroll.trailingAnchor.constraint(equalTo: root.trailingAnchor),
            scroll.bottomAnchor.constraint(equalTo: footer.topAnchor, constant: -10),
            footer.leadingAnchor.constraint(equalTo: root.leadingAnchor, constant: 20),
            footer.trailingAnchor.constraint(equalTo: root.trailingAnchor, constant: -20),
            footer.bottomAnchor.constraint(equalTo: root.bottomAnchor, constant: -14)
        ])
        panel.contentView = root
        NSApp.runModal(for: panel)
        NotificationCenter.default.removeObserver(closeObserver)
    }

    private func presentPluginImportPanel() {
        let panel = NSOpenPanel()
        panel.title = L10n.t("选择 SnapFind 扩展插件包", "Select SnapFind extension package")
        panel.message = L10n.t("支持 .sfplugin 或 .zip 扩展插件包（如 Loecedas/SnapFind.Plugin Releases）", "Choose a .sfplugin or .zip extension package")
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = true
        var types: [UTType] = [.zip]
        if let sfType = UTType(filenameExtension: "sfplugin") {
            types.append(sfType)
        }
        panel.allowedContentTypes = types

        let completion: (NSApplication.ModalResponse) -> Void = { [weak self] response in
            guard response == .OK else { return }
            self?.importPluginFiles(panel.urls)
        }
        if let window {
            panel.beginSheetModal(for: window, completionHandler: completion)
        } else {
            completion(panel.runModal())
        }
    }

    private func importPluginFiles(_ urls: [URL]) {
        guard !urls.isEmpty else { return }
        var importedNames: [String] = []
        var hadImportError = false

        for url in urls {
            do {
                let installed = try pluginManager.importPackage(from: url)
                importedNames.append(installed.displayName)
            } catch {
                hadImportError = true
            }
        }

        if hadImportError {
            DesktopToastController.shared.show(
                title: L10n.t("无法导入扩展插件", "Couldn't import the extension"),
                message: L10n.t("请确认文件是有效的 .sfplugin 或 .zip 包后重试。", "Check that the file is a valid .sfplugin or .zip package, then try again."),
                isError: true
            )
        } else if !importedNames.isEmpty {
            DesktopToastController.shared.show(
                title: L10n.t("已导入扩展插件", "Extension imported"),
                message: importedNames.joined(separator: "、")
            )
        }
        rebuildPage(animated: false)
    }
    private func permissionsPage() -> [NSView] {
        let allGranted = state.hasScreenCapturePermission && state.hasAccessibilityPermission
        let refreshButton = ActionButton(L10n.t("刷新状态", "Refresh"), icon: .rotate, style: .secondary, height: 30)
        refreshButton.onClick = { [weak self] in
            self?.state.refreshSystemStatus()
            self?.rebuildPage(animated: false)
        }
        var actionButtons: [NSView] = []
        if !allGranted {
            let relaunchButton = ActionButton(L10n.t("重启以生效", "Relaunch"), icon: .rotate, style: .tinted, height: 30)
            relaunchButton.onClick = {
                PermissionHelper.relaunchApp()
            }
            actionButtons.append(relaunchButton)
        }
        actionButtons.append(refreshButton)
        let headerActions = makeHStack(actionButtons, spacing: 8, alignment: .centerY)

        let subtitle = allGranted
            ? L10n.t("系统权限已全部就绪，可随时使用截图识别与全局快捷键。", "All system permissions are ready for capture and global hotkeys.")
            : L10n.t("开启下方权限即可使用截图与快捷键，授权后可点右侧重启生效。", "Grant permissions below, then click Relaunch to apply.")

        let header = pageHeader(
            L10n.t("权限引导", "Permissions"),
            subtitle,
            accessory: headerActions
        )

        let screenRow = permissionRow(
            icon: .scan,
            title: L10n.t("屏幕录制", "Screen Recording"),
            tagText: L10n.t("必需", "Required"),
            granted: state.hasScreenCapturePermission,
            desc: L10n.t("用于框选屏幕区域并进行本地 Vision OCR 识别。", "Required to capture screen regions for offline Vision OCR."),
            pathHint: L10n.t("系统设置 → 隐私与安全性 → 录屏与系统录音", "System Settings → Privacy & Security → Screen & System Audio Recording"),
            buttonTitle: state.hasScreenCapturePermission ? L10n.t("打开系统设置", "Open System Settings") : L10n.t("去授权", "Grant Access"),
            prominent: !state.hasScreenCapturePermission
        ) { [weak self] in
            PermissionHelper.openScreenCaptureSettings()
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) {
                self?.state.refreshSystemStatus()
                self?.rebuildPage(animated: false)
            }
        }

        let axRow = permissionRow(
            icon: .keyboard,
            title: L10n.t("辅助功能", "Accessibility"),
            tagText: L10n.t("推荐", "Recommended"),
            granted: state.hasAccessibilityPermission,
            desc: L10n.t("用于稳定监听全局快捷键与快捷键录制。", "Recommended for reliable global hotkeys and hotkey recording."),
            pathHint: L10n.t("系统设置 → 隐私与安全性 → 辅助功能", "System Settings → Privacy & Security → Accessibility"),
            buttonTitle: L10n.t("打开系统设置", "Open System Settings"),
            prominent: !state.hasAccessibilityPermission
        ) { [weak self] in
            PermissionHelper.openAccessibilitySettings()
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) {
                self?.state.refreshSystemStatus()
                self?.rebuildPage(animated: false)
            }
        }

        let permissionsCard = CardView(content: makeVStack([screenRow, DividerLine(), axRow], spacing: 0, fill: true), padding: NSEdgeInsets(top: 6, left: 20, bottom: 6, right: 20), radius: 10)

        var views: [NSView] = [header]
        if PermissionHelper.isRunningOutsideApplications {
            views.append(
                note(
                    L10n.t("检测到当前从「下载/构建目录」运行：每次重编译会改变签名哈希，建议先将 SnapFind.app 拖入「应用程序」文件夹后再授权。", "Running outside /Applications: local rebuilds change ad-hoc code signatures. Move SnapFind.app to /Applications before granting permissions."),
                    icon: .warning,
                    color: Theme.warning
                )
            )
        }
        views.append(permissionsCard)

        let draggableIcon = DraggableAppIconView(size: 44)
        let dragText = makeVStack([
            makeLabel(
                L10n.t("拖拽极速授权", "Drag-to-Authorize Shortcut"),
                size: 13.5,
                weight: .semibold
            ),
            makeLabel(
                L10n.t("打开「系统设置」后，鼠标左键按住左侧图标直接拖入权限列表即可添加。", "Open System Settings, then left-click and drag the icon on the left into the list."),
                size: 12,
                color: .secondaryLabelColor,
                lines: 0
            )
        ], spacing: 3, fill: true)

        let openSettingsBtn = ActionButton(L10n.t("打开系统设置", "Open System Settings"), icon: .external, style: .tinted, height: 30, minWidth: 112)
        openSettingsBtn.onClick = {
            PermissionHelper.openScreenCaptureSettings()
        }

        let dragRow = accessoryRow(
            leading: draggableIcon,
            text: dragText,
            accessories: [openSettingsBtn],
            spacing: 14,
            verticalPadding: 2,
            minHeight: 48
        )

        let stepsRow = makeHStack([
            permissionStepCard(
                number: "1",
                title: L10n.t("打开权限列表", "Open Permission List"),
                desc: L10n.t("点击上方按钮跳转至「录屏与系统录音」或「辅助功能」。", "Click above to open Screen Recording or Accessibility.")
            ),
            permissionStepCard(
                number: "2",
                title: L10n.t("拖入应用图标", "Drag App Icon"),
                desc: L10n.t("按住左侧 SnapFind 图标直接拖入权限列表并勾选启用。", "Drag the SnapFind icon into the list and toggle it on.")
            ),
            permissionStepCard(
                number: "3",
                title: L10n.t("重启即可生效", "Relaunch to Apply"),
                desc: L10n.t("授权完成后点击右上角「重启以生效」或重新打开应用。", "Click Relaunch in the top right to activate permissions.")
            )
        ], spacing: 10, alignment: .top)
        stepsRow.distribution = .fillEqually

        views.append(card([dragRow, DividerLine(), stepsRow], spacing: 14))

        let cmdLabel = makeLabel(PermissionHelper.tccResetCommand, size: 12, weight: .medium, color: .labelColor)
        cmdLabel.font = .monospacedSystemFont(ofSize: 12, weight: .medium)

        let copyCmd = ActionButton(L10n.t("复制命令", "Copy command"), icon: .copy, style: .secondary, height: 28)
        copyCmd.onClick = {
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(PermissionHelper.tccResetCommand, forType: .string)
            DesktopToastController.shared.show(
                title: L10n.t("权限重置命令", "TCC Reset Command"),
                message: L10n.t("已复制到剪贴板，请在终端粘贴执行", "Copied to clipboard — paste in Terminal")
            )
        }

        let cmdRow = accessoryRow(text: cmdLabel, accessories: [copyCmd], spacing: 12, verticalPadding: 8, minHeight: 36)
        let cmdBox = NSView()
        cmdBox.translatesAutoresizingMaskIntoConstraints = false
        cmdBox.wantsLayer = true
        cmdBox.layer?.cornerRadius = 8
        cmdBox.layer?.cornerCurve = .continuous
        cmdBox.layer?.borderWidth = 1
        cmdBox.layer?.backgroundColor = Theme.subtle.cgColor
        cmdBox.layer?.borderColor = Theme.line.cgColor
        cmdBox.addSubview(cmdRow)
        NSLayoutConstraint.activate([
            cmdRow.leadingAnchor.constraint(equalTo: cmdBox.leadingAnchor, constant: 12),
            cmdRow.trailingAnchor.constraint(equalTo: cmdBox.trailingAnchor, constant: -10),
            cmdRow.topAnchor.constraint(equalTo: cmdBox.topAnchor, constant: 2),
            cmdRow.bottomAnchor.constraint(equalTo: cmdBox.bottomAnchor, constant: -2)
        ])

        let drawerInner = makeVStack([DividerLine(), cmdBox], spacing: 12, fill: true)
        drawerInner.translatesAutoresizingMaskIntoConstraints = false

        let drawerContainer = NSView()
        drawerContainer.translatesAutoresizingMaskIntoConstraints = false
        drawerContainer.wantsLayer = true
        drawerContainer.layer?.masksToBounds = true
        drawerContainer.addSubview(drawerInner)
        NSLayoutConstraint.activate([
            drawerInner.leadingAnchor.constraint(equalTo: drawerContainer.leadingAnchor),
            drawerInner.trailingAnchor.constraint(equalTo: drawerContainer.trailingAnchor),
            drawerInner.topAnchor.constraint(equalTo: drawerContainer.topAnchor, constant: 12)
        ])

        let initialExpandedHeight: CGFloat = 68
        let drawerHeightConstraint = drawerContainer.heightAnchor.constraint(equalToConstant: isDevDrawerExpanded ? initialExpandedHeight : 0)
        drawerHeightConstraint.isActive = true
        drawerContainer.alphaValue = isDevDrawerExpanded ? 1 : 0

        let toggleDrawerBtn = ActionButton(
            isDevDrawerExpanded ? L10n.t("收起排查", "Collapse") : L10n.t("展开排查", "Expand"),
            style: .secondary,
            height: 28
        )
        toggleDrawerBtn.onClick = { [weak self, weak toggleDrawerBtn, weak drawerContainer, weak drawerInner] in
            guard let self, let drawerContainer, let drawerInner else { return }
            self.isDevDrawerExpanded.toggle()
            toggleDrawerBtn?.setTitle(self.isDevDrawerExpanded ? L10n.t("收起排查", "Collapse") : L10n.t("展开排查", "Expand"))

            drawerInner.layoutSubtreeIfNeeded()
            let measured = drawerInner.fittingSize.height
            let expandedHeight = max(60, measured + 12)
            let currentHeight = drawerHeightConstraint.constant
            let targetHeight: CGFloat = self.isDevDrawerExpanded ? expandedHeight : 0
            let delta = targetHeight - currentHeight

            NSAnimationContext.runAnimationGroup({ context in
                context.duration = 0.24
                context.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
                context.allowsImplicitAnimation = true
                drawerHeightConstraint.animator().constant = targetHeight
                drawerContainer.animator().alphaValue = self.isDevDrawerExpanded ? 1 : 0
                if let stack = self.pageStack {
                    var frame = stack.frame
                    frame.size.height = max(1, frame.size.height + delta)
                    stack.animator().frame = frame
                }
                self.pageStack?.layoutSubtreeIfNeeded()
            }, completionHandler: { [weak self] in
                Task { @MainActor in
                    self?.layoutContent(preserveScroll: true)
                }
            })
        }

        let devHeader = accessoryRow(
            text: sectionTitle(
                L10n.t("权限异常处理", "Permission Troubleshooting"),
                L10n.t("如果更新或重装后系统权限反复失效，可展开此处复制命令重置权限缓存。", "If permissions stop working after an update, expand below to copy the TCC reset command.")
            ),
            accessories: [toggleDrawerBtn],
            spacing: 12,
            verticalPadding: 0
        )

        views.append(card([devHeader, drawerContainer], spacing: 0))
        return views
    }

    private func permissionStepCard(number: String, title: String, desc: String) -> NSView {
        let numLabel = makeLabel(number, size: 11, weight: .bold, color: Theme.accent)
        numLabel.alignment = .center
        let numBadge = NSView()
        numBadge.translatesAutoresizingMaskIntoConstraints = false
        numBadge.wantsLayer = true
        numBadge.layer?.cornerRadius = 10
        numBadge.layer?.backgroundColor = Theme.accentSoft.cgColor
        numBadge.layer?.borderWidth = 1
        numBadge.layer?.borderColor = Theme.accentBorder.cgColor
        numBadge.widthAnchor.constraint(equalToConstant: 20).isActive = true
        numBadge.heightAnchor.constraint(equalToConstant: 20).isActive = true
        numBadge.addSubview(numLabel)
        NSLayoutConstraint.activate([
            numLabel.centerXAnchor.constraint(equalTo: numBadge.centerXAnchor),
            numLabel.centerYAnchor.constraint(equalTo: numBadge.centerYAnchor)
        ])

        let header = makeHStack([numBadge, makeLabel(title, size: 12.5, weight: .semibold, color: .labelColor)], spacing: 7, alignment: .centerY)
        let content = makeVStack([
            header,
            makeLabel(desc, size: 11.5, color: .secondaryLabelColor, lines: 0)
        ], spacing: 6, fill: true)
        let box = CardView(content: content, padding: NSEdgeInsets(top: 11, left: 12, bottom: 11, right: 12), radius: 8, fillColor: Theme.subtle)
        return box
    }

    private func permissionRow(
        icon: LucideIcon,
        title: String,
        tagText: String,
        granted: Bool,
        desc: String,
        pathHint: String,
        buttonTitle: String,
        prominent: Bool,
        onAction: @escaping () -> Void
    ) -> NSView {
        let statusBadge = BadgeView(
            text: granted ? L10n.t("已授权", "Granted") : L10n.t("未授权", "Not Granted"),
            color: granted ? Theme.success : Theme.warning,
            background: granted ? Theme.successSoft : Theme.warning.withAlphaComponent(0.12),
            border: granted ? Theme.successBorder : Theme.warning.withAlphaComponent(0.25),
            icon: granted ? .check : .warning
        )
        let roleBadge = BadgeView(
            text: tagText,
            color: .secondaryLabelColor,
            background: Theme.subtle,
            border: Theme.line
        )
        pinNaturalWidth(statusBadge)
        pinNaturalWidth(roleBadge)

        let titleLine = makeHStack([
            makeLabel(title, size: 14, weight: .semibold),
            roleBadge,
            statusBadge
        ], spacing: 7, alignment: .centerY)

        let text = makeVStack([
            titleLine,
            makeLabel(desc, size: 12, color: .secondaryLabelColor, lines: 0),
            makeLabel(pathHint, size: 11, color: .tertiaryLabelColor, lines: 0)
        ], spacing: 3, fill: true)

        let iconBadge = iconBox(icon, size: 20, box: 44)
        iconBadge.layer?.cornerRadius = 10
        iconBadge.layer?.backgroundColor = (granted ? Theme.successSoft : Theme.accentSoft).cgColor
        iconBadge.layer?.borderColor = (granted ? Theme.successBorder : Theme.accentBorder).cgColor

        let button = ActionButton(buttonTitle, style: prominent ? .prominent : .secondary, height: 30, minWidth: 112)
        button.onClick = onAction
        return accessoryRow(
            leading: iconBadge,
            text: text,
            accessories: [button],
            spacing: 14,
            verticalPadding: 12,
            minHeight: 56
        )
    }

    private func aboutPage() -> [NSView] {
        let logo = AppBrandLogoView()
        logo.translatesAutoresizingMaskIntoConstraints = false
        logo.widthAnchor.constraint(equalToConstant: 76).isActive = true
        logo.heightAnchor.constraint(equalToConstant: 76).isActive = true

        let version = BadgeView(text: "v\(UpdateManager.appVersion)", color: .secondaryLabelColor, background: Theme.card, border: Theme.line)
        pinNaturalWidth(version)
        let titleRow = makeHStack([makeLabel("SnapFind", size: 24, weight: .semibold), version], spacing: 10, alignment: .centerY)
        let tags = makeHStack([
            tagView(L10n.t("OCR 本地运行", "Local OCR"), icon: .check),
            tagView(L10n.t("截图不上传", "No Cloud Upload"), icon: .shield),
            tagView(L10n.t("无第三方遥测", "Zero Telemetry"), icon: .eyeOff)
        ], spacing: 14, alignment: .centerY)
        tags.arrangedSubviews.forEach { pinNaturalWidth($0) }
        let heroText = makeVStack([
            titleRow,
            makeLabel(L10n.t("框选、识别、复制与检索，全部在本机完成。", "Capture, recognize, copy, and search—entirely on your Mac."), size: 12.5, color: .secondaryLabelColor),
            tags
        ], spacing: 6, fill: true)
        let heroBody = accessoryRow(leading: logo, text: heroText, spacing: 18, verticalPadding: 0, minHeight: 76)
        let heroTop = NSView()
        heroTop.translatesAutoresizingMaskIntoConstraints = false
        heroTop.addSubview(heroBody)
        NSLayoutConstraint.activate([
            heroBody.leadingAnchor.constraint(equalTo: heroTop.leadingAnchor, constant: 20),
            heroBody.trailingAnchor.constraint(equalTo: heroTop.trailingAnchor, constant: -20),
            heroBody.topAnchor.constraint(equalTo: heroTop.topAnchor, constant: 14),
            heroBody.bottomAnchor.constraint(equalTo: heroTop.bottomAnchor, constant: -14)
        ])

        let github = linkButton(L10n.t("GitHub 仓库", "GitHub Repo"), icon: .github, url: "https://github.com/Loecedas/SnapFind")
        let website = linkButton(L10n.t("官方网站", "Website"), icon: .globe, url: "https://snapfind.baseye.org/")
        let feedback = linkButton(L10n.t("问题反馈", "Report Issue"), icon: .feedback, url: "https://github.com/Loecedas/SnapFind/issues")
        let sep1 = NSView(); sep1.translatesAutoresizingMaskIntoConstraints = false; sep1.wantsLayer = true; sep1.layer?.backgroundColor = Theme.line.cgColor
        let sep2 = NSView(); sep2.translatesAutoresizingMaskIntoConstraints = false; sep2.wantsLayer = true; sep2.layer?.backgroundColor = Theme.line.cgColor

        let linkRow = makeHStack([github, sep1, website, sep2, feedback], spacing: 0, alignment: .centerY)
        linkRow.distribution = .fill
        linkRow.heightAnchor.constraint(equalToConstant: 36).isActive = true
        NSLayoutConstraint.activate([
            github.widthAnchor.constraint(equalTo: website.widthAnchor),
            website.widthAnchor.constraint(equalTo: feedback.widthAnchor),
            sep1.widthAnchor.constraint(equalToConstant: 1),
            sep2.widthAnchor.constraint(equalToConstant: 1),
            sep1.heightAnchor.constraint(equalToConstant: 16),
            sep2.heightAnchor.constraint(equalToConstant: 16)
        ])
        let linkWrap = NSView()
        linkWrap.translatesAutoresizingMaskIntoConstraints = false
        linkWrap.addSubview(linkRow)
        NSLayoutConstraint.activate([
            linkRow.leadingAnchor.constraint(equalTo: linkWrap.leadingAnchor, constant: 6),
            linkRow.trailingAnchor.constraint(equalTo: linkWrap.trailingAnchor, constant: -6),
            linkRow.topAnchor.constraint(equalTo: linkWrap.topAnchor, constant: 4),
            linkRow.bottomAnchor.constraint(equalTo: linkWrap.bottomAnchor, constant: -4)
        ])

        let hero = CardView(content: makeVStack([
            heroTop,
            makeDivider(),
            linkWrap
        ], spacing: 0, fill: true), padding: NSEdgeInsets(top: 0, left: 0, bottom: 0, right: 0))

        let sourceItems = [L10n.t("GitHub 官方源", "GitHub Official"), L10n.t("加速镜像源", "Accelerated Mirror")]
        let source = DropdownControl(items: sourceItems, selectedIndex: state.updateSource.contains("镜像") ? 1 : 0, width: 200)
        source.onSelect = { [weak self] index in
            self?.state.updateSource = index == 1 ? "加速镜像源" : "GitHub 官方源"
        }
        let updater = UpdateManager.shared
        let phase = updater.phase

        let updateLog = ActionButton(L10n.t("更新日志", "Release Notes"), icon: .file, style: .secondary, height: 28)
        updateLog.onClick = {
            let target: String
            if case .available(let info) = UpdateManager.shared.phase {
                target = info.htmlURL
            } else {
                target = "https://github.com/Loecedas/SnapFind/releases"
            }
            if let url = URL(string: target) {
                NSWorkspace.shared.open(url)
            }
        }

        var actionButtons: [NSView] = []
        var progressValue: Double? = nil

        switch phase {
        case .checking:
            let checkingBtn = ActionButton(L10n.t("检查中…", "Checking…"), style: .secondary, height: 30)
            checkingBtn.isEnabled = false
            actionButtons = [checkingBtn]
        case .available(let info):
            let recheck = ActionButton(L10n.t("重新检查", "Recheck"), style: .secondary, height: 30)
            recheck.onClick = { [weak self] in self?.checkForUpdates() }
            if info.hasMacInstallPackage {
                let installBtn = ActionButton(L10n.t("立即更新", "Update Now"), icon: .download, style: .prominent, height: 30)
                installBtn.onClick = { [weak self] in
                    guard let self else { return }
                    UpdateManager.shared.downloadAndInstall(info: info, source: self.state.updateSource)
                }
                actionButtons = [recheck, installBtn]
            } else {
                let openBtn = ActionButton(L10n.t("打开发布页", "Open Release"), icon: .external, style: .prominent, height: 30)
                openBtn.onClick = {
                    if let u = URL(string: info.htmlURL) { NSWorkspace.shared.open(u) }
                }
                actionButtons = [recheck, openBtn]
            }
        case .downloading(_, let progress, _):
            progressValue = progress
            let busyBtn = ActionButton(L10n.t("下载中…", "Downloading…"), style: .secondary, height: 30)
            busyBtn.isEnabled = false
            actionButtons = [busyBtn]
        case .installing:
            progressValue = 0.99
            let busyBtn = ActionButton(L10n.t("安装中…", "Installing…"), style: .secondary, height: 30)
            busyBtn.isEnabled = false
            actionButtons = [busyBtn]
        case .idle, .upToDate, .failed:
            let check = ActionButton(L10n.t("检查更新", "Check for updates"), style: .prominent, height: 30)
            check.onClick = { [weak self] in self?.checkForUpdates() }
            actionButtons = [check]
        }

        var statusTextViews: [NSView] = [
            makeLabel(updater.statusHeadline(), size: 13, weight: .semibold),
            makeLabel(updater.statusSubtitle(), size: 11.5, color: .secondaryLabelColor)
        ]
        if let pct = progressValue {
            let barTrack = NSView()
            barTrack.translatesAutoresizingMaskIntoConstraints = false
            barTrack.wantsLayer = true
            barTrack.layer?.cornerRadius = 1.5
            barTrack.layer?.backgroundColor = NSColor.separatorColor.withAlphaComponent(0.35).cgColor
            barTrack.heightAnchor.constraint(equalToConstant: 3).isActive = true

            let barFill = NSView()
            barFill.translatesAutoresizingMaskIntoConstraints = false
            barFill.wantsLayer = true
            barFill.layer?.cornerRadius = 1.5
            barFill.layer?.backgroundColor = Theme.accent.cgColor
            barTrack.addSubview(barFill)
            let clamped = CGFloat(min(0.99, max(0.05, pct)))
            NSLayoutConstraint.activate([
                barFill.leadingAnchor.constraint(equalTo: barTrack.leadingAnchor),
                barFill.topAnchor.constraint(equalTo: barTrack.topAnchor),
                barFill.bottomAnchor.constraint(equalTo: barTrack.bottomAnchor),
                barFill.widthAnchor.constraint(equalTo: barTrack.widthAnchor, multiplier: clamped)
            ])
            statusTextViews.append(barTrack)
        }

        let updateStatusRow = accessoryRow(
            text: makeVStack(statusTextViews, spacing: 4, fill: true),
            accessories: actionButtons,
            spacing: 8,
            verticalPadding: 0
        )
        let updateCard = card([
            accessoryRow(
                text: sectionTitle(L10n.t("更新", "Updates"), L10n.t("版本来自 GitHub 官方 Release，支持应用内一键下载更新与多源自动切换。", "Releases come from GitHub with one-click in-app updates and automatic mirror fallback.")),
                accessories: [updateLog],
                spacing: 8,
                verticalPadding: 0
            ),
            makeDivider(),
            settingRow(L10n.t("下载源", "Download Source"), hint: L10n.t("官方优先，超时自动切换加速源", "Official first, falls back to mirror on timeout"), control: source),
            updateStatusRow
        ])

        let diagStatus = BadgeView(text: L10n.t("环境正常", "Healthy"), icon: .check)
        let arch = runArchitecture()
        let diagRow1 = makeHStack([diagCell(L10n.t("系统架构", "Architecture"), arch), diagCell(L10n.t("运行时", "Runtime"), "Swift · AppKit")], spacing: 24, alignment: .top)
        diagRow1.distribution = .fillEqually
        let diagRow2 = makeHStack([
            diagCell(L10n.t("识别引擎", "OCR Engine"), state.effectiveEngineDiagnosticLabel(downloader: downloader)),
            diagCell(L10n.t("主进程内存", "Main Process Memory"), String(format: "%.1f MB", MemoryInspector.currentFootprintMB()))
        ], spacing: 24, alignment: .top)
        diagRow2.distribution = .fillEqually

        let openConfig = ActionButton(L10n.t("打开配置目录", "Open Config Folder"), style: .secondary, height: 28)
        openConfig.onClick = {
            let prefs = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Preferences", isDirectory: true)
            NSWorkspace.shared.open(prefs)
        }
        let openModels = ActionButton(L10n.t("打开模型目录", "Open Models Folder"), style: .secondary, height: 28)
        openModels.onClick = { [weak self] in
            self?.downloader.openModelsFolder()
        }

        let diag = card([
            accessoryRow(
                text: sectionTitle(L10n.t("运行环境与诊断", "Environment & Diagnostics"), L10n.t("复制诊断报告以反馈问题（不含截图或识别文本）。", "Copy a diagnostic report for issue reports. It contains no captures or recognized text.")),
                accessories: [diagStatus],
                spacing: 8,
                verticalPadding: 0,
                accessoryAlignment: .top
            ),
            makeDivider(),
            diagRow1,
            diagRow2,
            makeDivider(),
            makeHStack([
                copyDiagButton(),
                openConfig,
                openModels
            ], spacing: 8, alignment: .centerY)
        ])

        return [
            pageHeader(L10n.t("关于", "About"), L10n.t("版本信息、隐私说明、相关链接与运行诊断。", "Version details, privacy guarantees, project links, and diagnostics.")),
            hero,
            updateCard,
            diag
        ]
    }

    private func tagView(_ text: String, icon: LucideIcon) -> NSView {
        makeHStack([makeIconView(icon, size: 14, color: Theme.success), makeLabel(text, size: 12, color: .secondaryLabelColor)], spacing: 5, alignment: .centerY)
    }

    private func linkButton(_ title: String, icon: LucideIcon, url: String) -> NSView {
        let button = ActionButton(title, icon: icon, style: .secondary, height: 34)
        button.layer?.backgroundColor = NSColor.clear.cgColor
        button.layer?.borderWidth = 0
        button.setContentHuggingPriority(.defaultLow, for: .horizontal)
        button.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        button.onClick = {
            if let u = URL(string: url) { NSWorkspace.shared.open(u) }
        }
        return button
    }

    private func diagCell(_ label: String, _ value: String) -> NSView {
        makeVStack([makeLabel(label, size: 12, color: .secondaryLabelColor), makeLabel(value, size: 14)], spacing: 2, fill: true)
    }

    private func copyDiagButton() -> NSView {
        let button = ActionButton(L10n.t("复制诊断报告", "Copy diagnostic report"), icon: .copy, style: .prominent, height: 30)
        button.onClick = { [weak self] in
            guard let self else { return }
            let info = "SnapFind v\(UpdateManager.appVersion)-macOS\nOS: macOS \(ProcessInfo.processInfo.operatingSystemVersionString)\nArch: \(self.runArchitecture())\nRuntime: Swift + AppKit\nEngine: \(self.state.effectiveEngineDiagnosticLabel(downloader: self.downloader))\nMemory: \(String(format: "%.1f MB", MemoryInspector.currentFootprintMB()))"
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(info, forType: .string)
            DesktopToastController.shared.show(
                title: L10n.t("诊断信息", "Diagnostics"),
                message: L10n.t("已复制到剪贴板", "Copied to clipboard")
            )
        }
        return button
    }

    private func checkForUpdates() {
        UpdateManager.shared.checkForUpdates(source: state.updateSource, silent: false)
    }

    private func runArchitecture() -> String {
        #if arch(arm64)
        return "darwin / arm64"
        #else
        return "darwin / x86_64"
        #endif
    }

    func windowDidResize(_ notification: Notification) {
        layoutContent()
    }

    func windowWillResize(_ sender: NSWindow, to frameSize: NSSize) -> NSSize {
        contentWidthLock?.constant = frameSize.width
        return frameSize
    }

    @objc func windowWillStartLiveResize(_ notification: Notification) {
        guard notification.object as? NSWindow === window else { return }
        contentWidthLock?.isActive = false
    }

    func windowDidEndLiveResize(_ notification: Notification) {
        guard notification.object as? NSWindow === window else { return }
        contentWidthLock?.constant = window?.frame.width ?? 0
        contentWidthLock?.isActive = true
    }

    func windowWillUseStandardFrame(_ window: NSWindow, defaultFrame newFrame: NSRect) -> NSRect {
        contentWidthLock?.constant = newFrame.width
        return newFrame
    }

    func windowWillClose(_ notification: Notification) {
        guard let win = notification.object as? NSWindow, win == window else { return }
        HotKeyRecorderController.shared.stop(state: state)
        downloader.onInstalledKeysChanged = nil
        downloader.onDownloadsChanged = nil
        UpdateManager.shared.onStateChanged = nil
        PluginManager.shared.onStateChanged = nil
        win.delegate = nil
        win.orderOut(nil)
        if let stack = pageStack {
            for v in stack.arrangedSubviews {
                stack.removeArrangedSubview(v)
                v.removeFromSuperview()
            }
        }
        win.contentView = nil
        window = nil
        pageStack = nil
        contentScrollView = nil
        contentWidthLock = nil
        sidebarButtons.removeAll()
        LucideImage.clearCache()
        AppBrandIcon.clearCache()
        URLCache.shared.removeAllCachedResponses()
        CATransaction.flush()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) {
            malloc_zone_pressure_relief(nil, 0)
        }
    }
}

private final class RegionPreviewView: NSView {
    override var isFlipped: Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        let canvasRect = bounds.insetBy(dx: 0, dy: 0)
        let bg = NSBezierPath(roundedRect: canvasRect, xRadius: 8, yRadius: 8)
        Theme.subtle.setFill()
        bg.fill()
        Theme.line.setStroke()
        bg.lineWidth = 1
        bg.stroke()

        let content = canvasRect.insetBy(dx: 10, dy: 10)
        let white = NSBezierPath(roundedRect: content, xRadius: 6, yRadius: 6)
        Theme.card.setFill()
        white.fill()
        Theme.line.setStroke()
        white.stroke()

        let gap: CGFloat = 8
        let leftWidth = content.width * 0.36
        let rightX = content.minX + leftWidth + gap
        let rightWidth = content.width - leftWidth - gap
        let topHeight = (content.height - gap) * 0.5

        func region(_ rect: NSRect, _ number: String) {
            let path = NSBezierPath(roundedRect: rect, xRadius: 4, yRadius: 4)
            Theme.accent.withAlphaComponent(0.08).setFill()
            path.fill()
            Theme.accent.setStroke()
            path.lineWidth = 1.5
            path.stroke()
            let badge = NSRect(x: rect.minX + 1, y: rect.minY + 1, width: 18, height: 14)
            let badgePath = NSBezierPath(roundedRect: badge, xRadius: 3, yRadius: 3)
            Theme.accent.setFill()
            badgePath.fill()
            let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 9, weight: .bold), .foregroundColor: NSColor.white]
            (number as NSString).draw(at: NSPoint(x: badge.minX + 6, y: badge.minY + 2), withAttributes: attrs)
        }

        region(NSRect(x: content.minX, y: content.minY, width: leftWidth, height: content.height), "1")
        region(NSRect(x: rightX, y: content.minY, width: rightWidth, height: topHeight), "2")
        region(NSRect(x: rightX, y: content.minY + topHeight + gap, width: rightWidth, height: topHeight), "3")
    }

    override var intrinsicContentSize: NSSize { NSSize(width: NSView.noIntrinsicMetric, height: 120) }
}

private final class FlippedDocumentView: NSView {
    override var isFlipped: Bool { true }
}


@MainActor
private final class PluginDropZoneView: NSView {
    private let isCompact: Bool
    private let onDropFiles: ([URL]) -> Void
    var onClickSelect: (() -> Void)?
    private var isDragHover = false

    init(isCompact: Bool, onDropFiles: @escaping ([URL]) -> Void) {
        self.isCompact = isCompact
        self.onDropFiles = onDropFiles
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 12
        layer?.cornerCurve = .continuous
        layer?.borderWidth = 1.2
        registerForDraggedTypes([.fileURL])
        build()
        refreshStyle()
    }

    required init?(coder: NSCoder) { fatalError() }

    private func build() {
        if isCompact {
            let icon = makeIconView(.download, size: 15, color: Theme.accent)
            let label = makeLabel(
                L10n.t("拖入 .sfplugin / .zip 扩展插件包到此处即可快速导入或覆盖升级", "Drop a .sfplugin or .zip extension package here to install or upgrade"),
                size: 12,
                color: .secondaryLabelColor
            )
            let row = makeHStack([icon, label], spacing: 8, alignment: .centerY)
            row.translatesAutoresizingMaskIntoConstraints = false
            addSubview(row)
            NSLayoutConstraint.activate([
                heightAnchor.constraint(equalToConstant: 44),
                row.centerXAnchor.constraint(equalTo: centerXAnchor),
                row.centerYAnchor.constraint(equalTo: centerYAnchor),
                row.leadingAnchor.constraint(greaterThanOrEqualTo: leadingAnchor, constant: 14),
                row.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -14)
            ])
        } else {
            let iconBox = NSView()
            iconBox.translatesAutoresizingMaskIntoConstraints = false
            iconBox.wantsLayer = true
            iconBox.layer?.cornerRadius = 14
            iconBox.layer?.cornerCurve = .continuous
            iconBox.layer?.borderWidth = 1
            iconBox.layer?.backgroundColor = Theme.subtle.cgColor
            iconBox.layer?.borderColor = Theme.line.cgColor
            iconBox.widthAnchor.constraint(equalToConstant: 56).isActive = true
            iconBox.heightAnchor.constraint(equalToConstant: 56).isActive = true
            let plugIcon = makeIconView(.plug, size: 28, color: .secondaryLabelColor)
            iconBox.addSubview(plugIcon)
            NSLayoutConstraint.activate([
                plugIcon.centerXAnchor.constraint(equalTo: iconBox.centerXAnchor),
                plugIcon.centerYAnchor.constraint(equalTo: iconBox.centerYAnchor)
            ])

            let emptyTitle = makeLabel(L10n.t("暂无扩展插件", "No extensions yet"), size: 14, weight: .semibold)
            emptyTitle.alignment = .center
            let emptyDesc = makeLabel(
                L10n.t("点击「导入扩展插件」或直接将 .sfplugin / .zip 扩展插件包拖入此处。", "Select Import extension or drag a .sfplugin / .zip archive here."),
                size: 12,
                color: .secondaryLabelColor,
                lines: 0
            )
            emptyDesc.alignment = .center
            emptyDesc.preferredMaxLayoutWidth = 460

            let compatHint = makeLabel(
                L10n.t("扩展插件导入后可随时停用或删除；当前支持 universal-js 与 osx-arm64 跨平台包。", "Imported extensions can be disabled or removed at any time. Supports universal-js and osx-arm64 packages."),
                size: 11.5,
                color: .tertiaryLabelColor,
                lines: 0
            )
            compatHint.alignment = .center
            compatHint.preferredMaxLayoutWidth = 460

            let stack = NSStackView(views: [iconBox, emptyTitle, emptyDesc, compatHint])
            stack.orientation = .vertical
            stack.alignment = .centerX
            stack.spacing = 0
            stack.setCustomSpacing(14, after: iconBox)
            stack.setCustomSpacing(6, after: emptyTitle)
            stack.setCustomSpacing(6, after: emptyDesc)
            stack.translatesAutoresizingMaskIntoConstraints = false
            addSubview(stack)
            NSLayoutConstraint.activate([
                stack.topAnchor.constraint(equalTo: topAnchor, constant: 28),
                stack.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -28),
                stack.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 24),
                stack.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -24)
            ])
        }
    }

    override func mouseUp(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        if bounds.contains(pt) {
            onClickSelect?()
        }
    }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        let urls = extractSupportedURLs(from: sender.draggingPasteboard)
        guard !urls.isEmpty else { return [] }
        isDragHover = true
        refreshStyle()
        return .copy
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        isDragHover = false
        refreshStyle()
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        isDragHover = false
        refreshStyle()
        let urls = extractSupportedURLs(from: sender.draggingPasteboard)
        guard !urls.isEmpty else { return false }
        onDropFiles(urls)
        return true
    }

    private func extractSupportedURLs(from pb: NSPasteboard) -> [URL] {
        guard let urls = pb.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] else {
            return []
        }
        return urls.filter {
            let ext = $0.pathExtension.lowercased()
            return ext == "zip" || ext == "sfplugin"
        }
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshStyle()
    }

    private func refreshStyle() {
        effectiveAppearance.performAsCurrentDrawingAppearance {
            if isDragHover {
                layer?.backgroundColor = Theme.accentSoft.cgColor
                layer?.borderColor = Theme.accent.cgColor
            } else {
                layer?.backgroundColor = Theme.card.cgColor
                layer?.borderColor = Theme.line.cgColor
            }
        }
    }
}


@MainActor
private final class PluginListDropContainer: NSView {
    private let onDropFiles: ([URL]) -> Void

    init(content: NSView, onDropFiles: @escaping ([URL]) -> Void) {
        self.onDropFiles = onDropFiles
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        registerForDraggedTypes([.fileURL])
        content.translatesAutoresizingMaskIntoConstraints = false
        addSubview(content)
        NSLayoutConstraint.activate([
            content.leadingAnchor.constraint(equalTo: leadingAnchor),
            content.trailingAnchor.constraint(equalTo: trailingAnchor),
            content.topAnchor.constraint(equalTo: topAnchor),
            content.bottomAnchor.constraint(equalTo: bottomAnchor)
        ])
    }

    required init?(coder: NSCoder) { fatalError() }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        extractSupportedURLs(from: sender.draggingPasteboard).isEmpty ? [] : .copy
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        let urls = extractSupportedURLs(from: sender.draggingPasteboard)
        guard !urls.isEmpty else { return false }
        onDropFiles(urls)
        return true
    }

    private func extractSupportedURLs(from pb: NSPasteboard) -> [URL] {
        guard let urls = pb.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] else {
            return []
        }
        return urls.filter {
            let ext = $0.pathExtension.lowercased()
            return ext == "zip" || ext == "sfplugin"
        }
    }
}
