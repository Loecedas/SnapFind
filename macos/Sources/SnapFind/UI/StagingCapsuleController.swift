import AppKit
import Foundation
import QuartzCore

/// 对齐上游 Windows `StagedSnippetsWindow.xaml` 的顶部暂存卡片与同窗内嵌抽屉：
/// - 跟随系统浅色/深色主题的卡片样式（8pt 圆角、1pt 边框、28pt 标准按钮、统一 Lucide SVG 图标）
/// - 点击「查看片段」时在同一个卡片内部向下平滑展开/收起（0.22s 缓动过渡动画）
@MainActor
final class StagingCapsuleController {
    static let shared = StagingCapsuleController()

    private var panel: StagingFloatingPanel?
    var isVisible: Bool { panel?.isVisible == true }
    private var rootCard: NSView?
    private var badgeLabel: NSTextField?
    private var tipLabel: NSTextField?
    private var tipKeycapLabel: NSTextField?
    private var manageButton: ActionButton?
    private var undoButton: ActionButton?
    private var managementWrapper: NSView?
    private var managementHeightConstraint: NSLayoutConstraint?
    private var snippetStack: NSStackView?
    private var snippetScrollView: NSScrollView?
    private var snippetScrollHeightConstraint: NSLayoutConstraint?

    private var isDrawerOpen = false
    private var hotkeyDisplay: String = "⌥D"
    private var onContinueCapture: (() -> Void)?
    private var onRecognizeAll: (() -> Void)?
    private var onCopyAll: (() -> Void)?
    private var onDiscardAll: (() -> Void)?

    private init() {
        CaptureStagingStore.shared.onChanged = { [weak self] in
            self?.handleStoreChanged()
        }
    }

    func show(
        hotkeyDisplay: String,
        openDrawer: Bool = false,
        onContinueCapture: @escaping () -> Void,
        onRecognizeAll: @escaping () -> Void,
        onCopyAll: @escaping () -> Void,
        onDiscardAll: @escaping () -> Void
    ) {
        self.hotkeyDisplay = hotkeyDisplay.isEmpty ? "⌥D" : hotkeyDisplay
        self.onContinueCapture = onContinueCapture
        self.onRecognizeAll = onRecognizeAll
        self.onCopyAll = onCopyAll
        self.onDiscardAll = onDiscardAll

        guard CaptureStagingStore.shared.hasItems else {
            hide()
            return
        }

        if openDrawer {
            isDrawerOpen = true
        }

        if panel == nil {
            buildPanel()
        }
        refreshUI(animated: false)
        panel?.orderFrontRegardless()
    }

    func hideTemporarilyForOverlay() {
        panel?.orderOut(nil)
    }

    func hide() {
        isDrawerOpen = false
        if let p = panel {
            panel = nil
            rootCard = nil
            badgeLabel = nil
            tipLabel = nil
            tipKeycapLabel = nil
            manageButton = nil
            undoButton = nil
            managementWrapper = nil
            managementHeightConstraint = nil
            snippetStack = nil
            snippetScrollView = nil
            snippetScrollHeightConstraint = nil
            p.orderOut(nil)
            p.contentView = nil
            p.close()
        }
    }

    private func handleStoreChanged() {
        guard panel != nil else { return }
        if !CaptureStagingStore.shared.hasItems {
            hide()
            return
        }
        refreshUI(animated: true)
    }

    private func buildPanel() {
        let dragGrip = makeIconView(.grip, size: 14, color: .secondaryLabelColor)
        dragGrip.translatesAutoresizingMaskIntoConstraints = false
        let gripWrap = NSView()
        gripWrap.translatesAutoresizingMaskIntoConstraints = false
        gripWrap.addSubview(dragGrip)
        gripWrap.toolTip = L10n.t("按住拖动位置", "Drag to move")
        NSLayoutConstraint.activate([
            gripWrap.widthAnchor.constraint(equalToConstant: 16),
            gripWrap.heightAnchor.constraint(equalToConstant: 28),
            dragGrip.centerXAnchor.constraint(equalTo: gripWrap.centerXAnchor),
            dragGrip.centerYAnchor.constraint(equalTo: gripWrap.centerYAnchor)
        ])

        let scanIcon = makeIconView(.scan, size: 14, color: .secondaryLabelColor)
        let badgeLbl = makeLabel("", size: 11.5, weight: .medium, color: .labelColor)
        badgeLbl.setContentCompressionResistancePriority(.required, for: .horizontal)
        badgeLbl.setContentHuggingPriority(.required, for: .horizontal)
        self.badgeLabel = badgeLbl
        let badgeRow = makeHStack([scanIcon, badgeLbl], spacing: 6, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 0, left: 9, bottom: 0, right: 9))
        let badgeBox = NSView()
        badgeBox.translatesAutoresizingMaskIntoConstraints = false
        badgeBox.wantsLayer = true
        badgeBox.layer?.cornerRadius = 6
        badgeBox.layer?.cornerCurve = .continuous
        badgeBox.layer?.backgroundColor = Theme.subtle.cgColor
        badgeBox.layer?.borderWidth = 1
        badgeBox.layer?.borderColor = Theme.line.cgColor
        badgeBox.addSubview(badgeRow)
        NSLayoutConstraint.activate([
            badgeBox.heightAnchor.constraint(equalToConstant: 28),
            badgeRow.leadingAnchor.constraint(equalTo: badgeBox.leadingAnchor),
            badgeRow.trailingAnchor.constraint(equalTo: badgeBox.trailingAnchor),
            badgeRow.centerYAnchor.constraint(equalTo: badgeBox.centerYAnchor)
        ])

        let tipLbl = makeLabel(L10n.t("切换窗口后按", "Switch window, press"), size: 12, weight: .regular, color: .secondaryLabelColor)
        tipLbl.setContentCompressionResistancePriority(.required, for: .horizontal)
        tipLbl.setContentHuggingPriority(.required, for: .horizontal)
        self.tipLabel = tipLbl

        let kbdLbl = NSTextField(labelWithString: hotkeyDisplay)
        kbdLbl.font = .monospacedSystemFont(ofSize: 10.5, weight: .semibold)
        kbdLbl.textColor = .labelColor
        kbdLbl.alignment = .center
        kbdLbl.translatesAutoresizingMaskIntoConstraints = false
        kbdLbl.setContentCompressionResistancePriority(.required, for: .horizontal)
        kbdLbl.setContentHuggingPriority(.required, for: .horizontal)
        self.tipKeycapLabel = kbdLbl

        let kbdBox = NSView()
        kbdBox.translatesAutoresizingMaskIntoConstraints = false
        kbdBox.wantsLayer = true
        kbdBox.layer?.cornerRadius = 4
        kbdBox.layer?.cornerCurve = .continuous
        kbdBox.layer?.backgroundColor = Theme.subtle.cgColor
        kbdBox.layer?.borderWidth = 1
        kbdBox.layer?.borderColor = Theme.line.cgColor
        kbdBox.addSubview(kbdLbl)
        NSLayoutConstraint.activate([
            kbdBox.heightAnchor.constraint(equalToConstant: 19),
            kbdBox.widthAnchor.constraint(greaterThanOrEqualToConstant: 24),
            kbdLbl.leadingAnchor.constraint(equalTo: kbdBox.leadingAnchor, constant: 6),
            kbdLbl.trailingAnchor.constraint(equalTo: kbdBox.trailingAnchor, constant: -6),
            kbdLbl.centerYAnchor.constraint(equalTo: kbdBox.centerYAnchor)
        ])
        let tipGroup = makeHStack([tipLbl, kbdBox], spacing: 5, alignment: .centerY)

        let manageBtn = ActionButton(L10n.t("查看片段", "Show snippets"), icon: .eye, style: .secondary, height: 28)
        manageBtn.toolTip = L10n.t("展开或收起已暂存片段列表", "Toggle staged snippets list")
        manageBtn.onClick = { [weak self] in
            self?.toggleDrawer()
        }
        self.manageButton = manageBtn

        let undoBtn = ActionButton(L10n.t("撤销", "Undo"), icon: .undo, style: .secondary, height: 28)
        undoBtn.toolTip = L10n.t("撤销上一步排序或删除 (⌘Z)", "Undo last reorder or delete (⌘Z)")
        undoBtn.onClick = { CaptureStagingStore.shared.undo() }
        self.undoButton = undoBtn

        let copyBtn = ActionButton(L10n.t("复制", "Copy"), icon: .copy, style: .secondary, height: 28)
        copyBtn.toolTip = L10n.t("识别全部暂存片段并直接复制到剪贴板", "Recognize and copy all staged snippets")
        copyBtn.onClick = { [weak self] in
            self?.hide()
            self?.onCopyAll?()
        }

        let clearBtn = ActionButton(L10n.t("清空", "Clear"), icon: .trash, style: .destructive, height: 28)
        clearBtn.toolTip = L10n.t("清空全部已暂存片段", "Clear all staged snippets")
        clearBtn.onClick = { [weak self] in
            self?.hide()
            self?.onDiscardAll?()
        }

        let continueBtn = ActionButton(L10n.t("继续框选", "Continue"), icon: .plus, style: .secondary, height: 28)
        continueBtn.onClick = { [weak self] in
            self?.hideTemporarilyForOverlay()
            self?.onContinueCapture?()
        }

        let doneBtn = ActionButton(L10n.t("开始识别", "Recognize"), icon: .check, style: .prominent, height: 28)
        doneBtn.onClick = { [weak self] in
            self?.hide()
            self?.onRecognizeAll?()
        }

        let closeBtn = ActionButton("", icon: .close, style: .secondary, height: 28)
        closeBtn.toolTip = L10n.t("取消", "Cancel")
        closeBtn.widthAnchor.constraint(equalToConstant: 28).isActive = true
        closeBtn.onClick = { [weak self] in
            self?.hide()
            self?.onDiscardAll?()
        }

        let topBar = makeHStack(
            [gripWrap, badgeBox, tipGroup, manageBtn, undoBtn, copyBtn, clearBtn, continueBtn, doneBtn, closeBtn],
            spacing: 6,
            alignment: .centerY
        )

        // Inline ManagementPanel inside the SAME card (animates height + opacity smoothly)
        let headerLabel = makeLabel(
            L10n.t("已暂存片段（可排序、删除）", "Staged snippets (reorder or delete)"),
            size: 11.5,
            weight: .regular,
            color: .secondaryLabelColor
        )

        let listStack = NSStackView()
        listStack.orientation = .vertical
        listStack.alignment = .leading
        listStack.spacing = 6
        listStack.translatesAutoresizingMaskIntoConstraints = false
        self.snippetStack = listStack

        let clipDoc = StagingFlippedView()
        clipDoc.translatesAutoresizingMaskIntoConstraints = false
        clipDoc.addSubview(listStack)
        NSLayoutConstraint.activate([
            listStack.leadingAnchor.constraint(equalTo: clipDoc.leadingAnchor),
            listStack.trailingAnchor.constraint(equalTo: clipDoc.trailingAnchor),
            listStack.topAnchor.constraint(equalTo: clipDoc.topAnchor),
            listStack.bottomAnchor.constraint(equalTo: clipDoc.bottomAnchor)
        ])

        let scroll = NSScrollView()
        scroll.translatesAutoresizingMaskIntoConstraints = false
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.documentView = clipDoc
        let scrollH = scroll.heightAnchor.constraint(equalToConstant: 120)
        scrollH.isActive = true
        self.snippetScrollView = scroll
        self.snippetScrollHeightConstraint = scrollH

        let mgmtInner = makeVStack(
            [headerLabel, scroll],
            spacing: 8,
            fill: true,
            edgeInsets: NSEdgeInsets(top: 8, left: 10, bottom: 8, right: 10)
        )
        let mgmtBox = NSView()
        mgmtBox.translatesAutoresizingMaskIntoConstraints = false
        mgmtBox.wantsLayer = true
        mgmtBox.layer?.cornerRadius = 6
        mgmtBox.layer?.cornerCurve = .continuous
        mgmtBox.layer?.backgroundColor = Theme.subtle.cgColor
        mgmtBox.layer?.borderWidth = 1
        mgmtBox.layer?.borderColor = Theme.line.cgColor
        mgmtBox.addSubview(mgmtInner)
        NSLayoutConstraint.activate([
            mgmtInner.leadingAnchor.constraint(equalTo: mgmtBox.leadingAnchor),
            mgmtInner.trailingAnchor.constraint(equalTo: mgmtBox.trailingAnchor),
            mgmtInner.topAnchor.constraint(equalTo: mgmtBox.topAnchor),
            mgmtInner.bottomAnchor.constraint(equalTo: mgmtBox.bottomAnchor),
            clipDoc.widthAnchor.constraint(equalTo: scroll.contentView.widthAnchor)
        ])

        let wrapper = NSView()
        wrapper.translatesAutoresizingMaskIntoConstraints = false
        wrapper.wantsLayer = true
        wrapper.layer?.masksToBounds = true
        wrapper.addSubview(mgmtBox)
        let mgmtH = wrapper.heightAnchor.constraint(equalToConstant: 0)
        mgmtH.isActive = true
        NSLayoutConstraint.activate([
            mgmtBox.leadingAnchor.constraint(equalTo: wrapper.leadingAnchor),
            mgmtBox.trailingAnchor.constraint(equalTo: wrapper.trailingAnchor),
            mgmtBox.topAnchor.constraint(equalTo: wrapper.topAnchor, constant: 10),
            mgmtBox.bottomAnchor.constraint(lessThanOrEqualTo: wrapper.bottomAnchor)
        ])
        self.managementWrapper = wrapper
        self.managementHeightConstraint = mgmtH

        let mainStack = makeVStack(
            [topBar, wrapper],
            spacing: 0,
            fill: true,
            edgeInsets: NSEdgeInsets(top: 8, left: 12, bottom: 8, right: 12)
        )

        let card = StagingCardView()
        card.translatesAutoresizingMaskIntoConstraints = false
        card.addSubview(mainStack)
        NSLayoutConstraint.activate([
            mainStack.leadingAnchor.constraint(equalTo: card.leadingAnchor),
            mainStack.trailingAnchor.constraint(equalTo: card.trailingAnchor),
            mainStack.topAnchor.constraint(equalTo: card.topAnchor),
            mainStack.bottomAnchor.constraint(equalTo: card.bottomAnchor)
        ])
        self.rootCard = card

        let host = NSView()
        host.wantsLayer = true
        host.layer?.backgroundColor = NSColor.clear.cgColor
        host.addSubview(card)
        NSLayoutConstraint.activate([
            card.leadingAnchor.constraint(equalTo: host.leadingAnchor, constant: 10),
            card.trailingAnchor.constraint(equalTo: host.trailingAnchor, constant: -10),
            card.topAnchor.constraint(equalTo: host.topAnchor, constant: 6),
            card.bottomAnchor.constraint(equalTo: host.bottomAnchor, constant: -14)
        ])

        let p = StagingFloatingPanel(
            contentRect: NSRect(x: 0, y: 0, width: 920, height: 64),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        p.level = .floating
        p.isOpaque = false
        p.backgroundColor = .clear
        p.hasShadow = false
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        p.hidesOnDeactivate = false
        p.isMovableByWindowBackground = true
        p.onUndoKey = { CaptureStagingStore.shared.undo() }
        p.contentView = host
        self.panel = p
    }

    private func toggleDrawer() {
        isDrawerOpen.toggle()
        refreshUI(animated: true)
    }

    private func refreshUI(animated: Bool) {
        guard let panel, let card = rootCard, let listStack = snippetStack else { return }
        let store = CaptureStagingStore.shared
        let items = store.items

        badgeLabel?.stringValue = L10n.t("已暂存 \(items.count) 段", "Staged \(items.count)")
        tipLabel?.stringValue = L10n.t("切换窗口后按", "Switch window, press")
        tipKeycapLabel?.stringValue = hotkeyDisplay

        if let undoBtn = undoButton {
            undoBtn.isEnabled = store.canUndo
            undoBtn.alphaValue = store.canUndo ? 1.0 : 0.40
        }

        if let mBtn = manageButton {
            mBtn.setStyle(isDrawerOpen ? .tinted : .secondary)
        }

        for v in listStack.arrangedSubviews {
            listStack.removeArrangedSubview(v)
            v.removeFromSuperview()
        }
        for (index, item) in items.enumerated() {
            let row = buildSnippetRow(item: item, index: index, total: items.count)
            listStack.addArrangedSubview(row)
            row.widthAnchor.constraint(equalTo: listStack.widthAnchor).isActive = true
        }

        let rowHeight: CGFloat = 62
        let listContentHeight = max(rowHeight, CGFloat(items.count) * rowHeight + CGFloat(max(0, items.count - 1)) * 6)
        let scrollHeight = min(240, listContentHeight)
        snippetScrollHeightConstraint?.constant = scrollHeight

        let targetMgmtHeight: CGFloat = isDrawerOpen ? (10 + 16 + 18 + 8 + scrollHeight + 4) : 0

        badgeLabel?.sizeToFit()
        tipLabel?.sizeToFit()
        tipKeycapLabel?.sizeToFit()
        card.layoutSubtreeIfNeeded()
        let baseWidth = max(760, ceil(card.fittingSize.width))
        let topBarCardHeight: CGFloat = 44 // 28pt bar + 16pt vertical padding
        let totalWidth = baseWidth + 20
        let totalHeight = topBarCardHeight + targetMgmtHeight + 20

        let targetFrame: NSRect
        if panel.isVisible {
            let old = panel.frame
            let newX = floor(old.midX - totalWidth / 2)
            let newY = floor(old.maxY - totalHeight)
            targetFrame = NSRect(x: newX, y: newY, width: totalWidth, height: totalHeight)
        } else {
            let mouse = NSEvent.mouseLocation
            let screen = NSScreen.screens.first(where: { NSMouseInRect(mouse, $0.frame, false) }) ?? NSScreen.main
            let visible = screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
            let x = floor(visible.midX - totalWidth / 2)
            let y = floor(visible.maxY - totalHeight - 10)
            targetFrame = NSRect(x: x, y: y, width: totalWidth, height: totalHeight)
        }

        if animated {
            NSAnimationContext.runAnimationGroup { ctx in
                ctx.duration = 0.22
                ctx.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
                ctx.allowsImplicitAnimation = true
                self.managementHeightConstraint?.animator().constant = targetMgmtHeight
                self.managementWrapper?.animator().alphaValue = self.isDrawerOpen ? 1.0 : 0.0
                panel.animator().setFrame(targetFrame, display: true)
            }
        } else {
            managementHeightConstraint?.constant = targetMgmtHeight
            managementWrapper?.alphaValue = isDrawerOpen ? 1.0 : 0.0
            panel.setFrame(targetFrame, display: true)
        }
    }

    private func buildSnippetRow(item: StagedCaptureItem, index: Int, total: Int) -> NSView {
        let idxLabel = makeLabel("#\(index + 1)", size: 11, weight: .bold, color: .white)
        idxLabel.alignment = .center
        idxLabel.translatesAutoresizingMaskIntoConstraints = false
        let idxBox = NSView()
        idxBox.translatesAutoresizingMaskIntoConstraints = false
        idxBox.wantsLayer = true
        idxBox.layer?.cornerRadius = 5
        idxBox.layer?.backgroundColor = Theme.accent.cgColor
        idxBox.addSubview(idxLabel)
        NSLayoutConstraint.activate([
            idxBox.widthAnchor.constraint(equalToConstant: 26),
            idxBox.heightAnchor.constraint(equalToConstant: 22),
            idxLabel.centerXAnchor.constraint(equalTo: idxBox.centerXAnchor),
            idxLabel.centerYAnchor.constraint(equalTo: idxBox.centerYAnchor)
        ])

        let thumb = NSImageView(image: item.thumbnail)
        thumb.translatesAutoresizingMaskIntoConstraints = false
        thumb.imageScaling = .scaleProportionallyUpOrDown
        thumb.wantsLayer = true
        thumb.layer?.cornerRadius = 4
        thumb.layer?.masksToBounds = true
        thumb.layer?.borderWidth = 1
        thumb.layer?.borderColor = Theme.line.cgColor
        thumb.layer?.backgroundColor = Theme.subtle.cgColor
        NSLayoutConstraint.activate([
            thumb.widthAnchor.constraint(equalToConstant: 96),
            thumb.heightAnchor.constraint(equalToConstant: 46)
        ])

        let meta = makeLabel(
            L10n.t("片段 \(index + 1) · \(item.dimensionText)", "Snippet \(index + 1) · \(item.dimensionText)"),
            size: 12,
            weight: .regular,
            color: .secondaryLabelColor
        )

        let upBtn = ActionButton(L10n.t("上移", "Up"), icon: .arrowUp, style: .secondary, height: 24)
        upBtn.isEnabled = index > 0
        upBtn.alphaValue = index > 0 ? 1.0 : 0.38
        upBtn.onClick = { CaptureStagingStore.shared.moveUp(at: index) }

        let downBtn = ActionButton(L10n.t("下移", "Down"), icon: .arrowDown, style: .secondary, height: 24)
        downBtn.isEnabled = index + 1 < total
        downBtn.alphaValue = index + 1 < total ? 1.0 : 0.38
        downBtn.onClick = { CaptureStagingStore.shared.moveDown(at: index) }

        let delBtn = ActionButton(L10n.t("删除", "Delete"), icon: .trash, style: .destructive, height: 24)
        delBtn.onClick = { CaptureStagingStore.shared.remove(at: index) }

        let row = makeHStack(
            [idxBox, thumb, meta, makeFlexibleSpacer(), upBtn, downBtn, delBtn],
            spacing: 8,
            alignment: .centerY,
            edgeInsets: NSEdgeInsets(top: 7, left: 9, bottom: 7, right: 9)
        )
        row.wantsLayer = true
        row.layer?.cornerRadius = 6
        row.layer?.cornerCurve = .continuous
        row.layer?.backgroundColor = Theme.card.cgColor
        row.layer?.borderWidth = 1
        row.layer?.borderColor = Theme.line.cgColor
        row.heightAnchor.constraint(equalToConstant: 60).isActive = true
        return row
    }
}

private final class StagingCardView: NSView {
    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
        layer?.cornerRadius = 8
        layer?.cornerCurve = .continuous
        layer?.borderWidth = 1
        layer?.shadowColor = NSColor.black.cgColor
        layer?.shadowOpacity = 0.12
        layer?.shadowRadius = 8
        layer?.shadowOffset = CGSize(width: 0, height: -2)
        updateColors()
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        updateColors()
    }

    private func updateColors() {
        effectiveAppearance.performAsCurrentDrawingAppearance {
            layer?.backgroundColor = Theme.card.cgColor
            layer?.borderColor = Theme.line.cgColor
        }
    }
}

private final class StagingFloatingPanel: NSPanel {
    var onUndoKey: (() -> Void)?

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        if flags == .command, event.charactersIgnoringModifiers?.lowercased() == "z" {
            onUndoKey?()
            return true
        }
        return super.performKeyEquivalent(with: event)
    }
}

private final class StagingFlippedView: NSView {
    override var isFlipped: Bool { true }
}
