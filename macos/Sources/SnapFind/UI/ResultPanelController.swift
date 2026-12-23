import Darwin.malloc
import AppKit

private final class ResultPanel: NSPanel {
    var onEscape: (() -> Void)?
    var onTogglePin: (() -> Void)?
    var onSearch: (() -> Void)?
    var onCopy: (() -> Void)?

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }

    override func cancelOperation(_ sender: Any?) {
        onEscape?()
    }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        if flags == .command, let ch = event.charactersIgnoringModifiers?.lowercased() {
            if ch == "p" { onTogglePin?(); return true }
            if ch == "c" {
                if let textView = firstResponder as? NSTextView, textView.selectedRange().length > 0 {
                    return super.performKeyEquivalent(with: event)
                }
                onCopy?()
                return true
            }
        }
        return super.performKeyEquivalent(with: event)
    }
}

private final class ResultTextView: NSTextView {
    var onEscape: (() -> Void)?
    var onSearch: (() -> Void)?
    var onCopy: (() -> Void)?

    override func validRequestor(forSendType sendType: NSPasteboard.PasteboardType?, returnType: NSPasteboard.PasteboardType?) -> Any? {
        nil
    }

    override func mouseDown(with event: NSEvent) {
        if !isEditable {
            isEditable = true
            window?.makeFirstResponder(self)
        }
        super.mouseDown(with: event)
    }

    override func keyDown(with event: NSEvent) {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        if event.keyCode == 53 {
            onEscape?()
            return
        }
        if (event.keyCode == 36 || event.keyCode == 76), flags.isEmpty {
            onSearch?()
            return
        }
        if flags == .command, event.charactersIgnoringModifiers?.lowercased() == "c", selectedRange().length == 0 {
            onCopy?()
            return
        }
        super.keyDown(with: event)
    }
}

private final class ShadowContainerView: NSView {
    private let cornerRadius: CGFloat

    init(cornerRadius: CGFloat) {
        self.cornerRadius = cornerRadius
        super.init(frame: .zero)
    }

    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        layer?.shadowPath = CGPath(roundedRect: bounds, cornerWidth: cornerRadius, cornerHeight: cornerRadius, transform: nil)
    }
}

private final class DraggableHeaderView: NSView {
    override var mouseDownCanMoveWindow: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) {
        window?.performDrag(with: event)
    }
}

private final class IconButton: NSControl {
    private let iconView = NSImageView()
    private let isDestructive: Bool
    private var trackingArea: NSTrackingArea?
    private var isHovered = false
    private var isActive = false
    var onClick: (() -> Void)?
    var tooltip: String? {
        didSet { toolTip = tooltip }
    }

    init(icon: LucideIcon, size: CGFloat = 13, isDestructive: Bool = false) {
        self.isDestructive = isDestructive
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 6
        layer?.cornerCurve = .continuous
        widthAnchor.constraint(equalToConstant: 26).isActive = true
        heightAnchor.constraint(equalToConstant: 26).isActive = true
        iconView.image = LucideImage.image(icon, size: size)
        iconView.contentTintColor = .secondaryLabelColor
        iconView.translatesAutoresizingMaskIntoConstraints = false
        iconView.widthAnchor.constraint(equalToConstant: size).isActive = true
        iconView.heightAnchor.constraint(equalToConstant: size).isActive = true
        addSubview(iconView)
        NSLayoutConstraint.activate([iconView.centerXAnchor.constraint(equalTo: centerXAnchor), iconView.centerYAnchor.constraint(equalTo: centerYAnchor)])
        refresh()
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
    }

    func setActive(_ active: Bool) {
        isActive = active
        refresh()
    }

    override var mouseDownCanMoveWindow: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        // Track locally so click never bubbles to window drag/resize and fires reliably on first click.
        var inside = true
        while let next = window?.nextEvent(matching: [.leftMouseDragged, .leftMouseUp]) {
            let pt = convert(next.locationInWindow, from: nil)
            inside = bounds.contains(pt)
            if next.type == .leftMouseUp {
                if inside { onClick?() }
                break
            }
        }
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseEntered(with event: NSEvent) { isHovered = true; refresh() }
    override func mouseExited(with event: NSEvent) { isHovered = false; refresh() }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refresh()
    }

    private func refresh() {
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        if isDestructive && isHovered {
            layer?.backgroundColor = NSColor(srgbRed: 0.898, green: 0.282, blue: 0.302, alpha: 1.0).cgColor
            iconView.contentTintColor = .white
        } else {
            layer?.backgroundColor = (isActive ? Theme.accentSoft : (isHovered ? Theme.subtle : NSColor.clear)).cgColor
            iconView.contentTintColor = isActive ? Theme.accent : .secondaryLabelColor
        }
    }
}

@MainActor
private final class ResultPanelView: NSView, NSTextViewDelegate {
    let session: ResultSession
    private let state = AppState.shared
    private let searchEngine: SearchEngineKind
    private let onClose: () -> Void
    private let onOpenSettings: () -> Void
    private let onHeightChange: () -> Void

    private let header = NSView()
    private let pinButton = IconButton(icon: .pin)
    private let inputContainer = NSView()
    private let textScroll = ThinScrollView()
    private let textView = ResultTextView()
    private let charPill = NSView()
    private let charLabel = makeLabel("", size: 10.5, weight: .medium, color: .secondaryLabelColor)
    private let copyButton = ActionButton(L10n.t("复制", "Copy"), icon: .copy, style: .secondary, height: 30)
    private let pluginCardsStack = NSStackView()
    private var pluginCardsTopConstraint: NSLayoutConstraint!
    private var extraPluginHeight: CGFloat = 0
    private var textHeightConstraint: NSLayoutConstraint!
    private var lastMeasuredWidth: CGFloat = 0

    private let initialTextHeight: CGFloat
    private let initialNeedsScroll: Bool
    private let initialInnerWidth: CGFloat

    override var acceptsFirstResponder: Bool { true }

    init(session: ResultSession, fontSize: CGFloat, engine: SearchEngineKind, initialInnerWidth: CGFloat, initialTextHeight: CGFloat, initialNeedsScroll: Bool, onClose: @escaping () -> Void, onOpenSettings: @escaping () -> Void, onHeightChange: @escaping () -> Void) {
        self.session = session
        self.searchEngine = engine
        self.initialInnerWidth = initialInnerWidth
        self.initialTextHeight = initialTextHeight
        self.initialNeedsScroll = initialNeedsScroll
        self.onClose = onClose
        self.onOpenSettings = onOpenSettings
        self.onHeightChange = onHeightChange
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 12
        layer?.cornerCurve = .continuous
        layer?.borderWidth = 1.0
        layer?.masksToBounds = true
        layer?.backgroundColor = Theme.card.cgColor
        let darkInit = NSApp.effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        layer?.borderColor = (darkInit ? NSColor(white: 1, alpha: 0.22) : NSColor(white: 0, alpha: 0.22)).cgColor
        build(fontSize: fontSize)
    }

    required init?(coder: NSCoder) { fatalError() }

    override func keyDown(with event: NSEvent) {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        if event.keyCode == 53 {
            onClose()
            return
        }
        if (event.keyCode == 36 || event.keyCode == 76), flags.isEmpty {
            performSearch()
            return
        }
        super.keyDown(with: event)
    }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        let scale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        layer?.contentsScale = scale
        inputContainer.layer?.contentsScale = scale
    }

    private func build(fontSize: CGFloat) {
        header.translatesAutoresizingMaskIntoConstraints = false
        addSubview(header)

        let drag = DraggableHeaderView()
        drag.translatesAutoresizingMaskIntoConstraints = false

        let fileIcon = makeIconView(.file, size: 14)
        let title = makeLabel(L10n.t("识别结果", "OCR Result"), size: 12.5, weight: .semibold)
        charPill.translatesAutoresizingMaskIntoConstraints = false
        charPill.wantsLayer = true
        charPill.layer?.cornerRadius = 10
        charPill.layer?.cornerCurve = .continuous
        charPill.layer?.borderWidth = 1
        charLabel.stringValue = L10n.t("\(session.charCount) 字", "\(session.charCount) chars")
        charLabel.alignment = .center
        charLabel.translatesAutoresizingMaskIntoConstraints = false
        charPill.addSubview(charLabel)
        NSLayoutConstraint.activate([
            charPill.heightAnchor.constraint(equalToConstant: 20),
            charPill.widthAnchor.constraint(greaterThanOrEqualToConstant: 46),
            charLabel.centerXAnchor.constraint(equalTo: charPill.centerXAnchor),
            charLabel.centerYAnchor.constraint(equalTo: charPill.centerYAnchor),
            charLabel.leadingAnchor.constraint(greaterThanOrEqualTo: charPill.leadingAnchor, constant: 8),
            charLabel.trailingAnchor.constraint(lessThanOrEqualTo: charPill.trailingAnchor, constant: -8)
        ])

        pinButton.toolTip = L10n.t("置顶窗口 (⌘P)", "Pin Window (⌘P)")
        pinButton.onClick = { [weak self] in
            guard let self else { return }
            self.session.isPinned.toggle()
            self.pinButton.setActive(self.session.isPinned)
            self.window?.level = self.session.isPinned ? .statusBar : .floating
        }

        let minimize = IconButton(icon: .minus)
        minimize.toolTip = L10n.t("最小化", "Minimize")
        minimize.onClick = { [weak self] in self?.window?.miniaturize(nil) }

        let close = IconButton(icon: .close, isDestructive: true)
        close.toolTip = L10n.t("关闭 (Esc)", "Close (Esc)")
        close.onClick = { [weak self] in self?.onClose() }

        let titleStack = makeHStack([fileIcon, title, charPill], spacing: 6, alignment: .centerY)
        let buttons = makeHStack([pinButton, minimize, close], spacing: 3, alignment: .centerY)
        header.addSubview(titleStack)
        header.addSubview(drag)
        header.addSubview(buttons)
        NSLayoutConstraint.activate([
            drag.leadingAnchor.constraint(equalTo: header.leadingAnchor),
            drag.trailingAnchor.constraint(equalTo: header.trailingAnchor),
            drag.topAnchor.constraint(equalTo: header.topAnchor),
            drag.bottomAnchor.constraint(equalTo: header.bottomAnchor),
            header.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 14),
            header.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -14),
            header.topAnchor.constraint(equalTo: topAnchor, constant: 10),
            header.heightAnchor.constraint(equalToConstant: 30),
            titleStack.leadingAnchor.constraint(equalTo: header.leadingAnchor),
            titleStack.centerYAnchor.constraint(equalTo: header.centerYAnchor),
            buttons.trailingAnchor.constraint(equalTo: header.trailingAnchor),
            buttons.centerYAnchor.constraint(equalTo: header.centerYAnchor)
        ])

        inputContainer.translatesAutoresizingMaskIntoConstraints = false
        inputContainer.wantsLayer = true
        inputContainer.layer?.cornerRadius = 8
        inputContainer.layer?.cornerCurve = .continuous
        inputContainer.layer?.borderWidth = 1
        inputContainer.layer?.masksToBounds = true

        textScroll.translatesAutoresizingMaskIntoConstraints = false
        textScroll.drawsBackground = false
        textScroll.borderType = .noBorder
        textScroll.hasVerticalScroller = initialNeedsScroll
        textScroll.autohidesScrollers = true
        textScroll.scrollerStyle = .overlay
        if initialNeedsScroll { textScroll.ensureThinScroller() }

        textView.delegate = self
        // Keep selectable-only on open so macOS AutoFill XPC is not spawned unless user clicks to edit.
        textView.isEditable = false
        textView.isSelectable = true
        textView.isRichText = false
        textView.allowsUndo = true
        textView.isContinuousSpellCheckingEnabled = false
        textView.isGrammarCheckingEnabled = false
        textView.isAutomaticTextCompletionEnabled = false
        textView.isAutomaticSpellingCorrectionEnabled = false
        textView.isAutomaticQuoteSubstitutionEnabled = false
        textView.isAutomaticDashSubstitutionEnabled = false
        textView.isAutomaticTextReplacementEnabled = false
        textView.isAutomaticDataDetectionEnabled = false
        textView.isAutomaticLinkDetectionEnabled = false
        textView.smartInsertDeleteEnabled = false
        if #available(macOS 15.0, *) {
            textView.writingToolsBehavior = .none
        }
        textView.drawsBackground = false
        textView.font = .systemFont(ofSize: fontSize)
        textView.textColor = .labelColor
        textView.insertionPointColor = .labelColor
        textView.textContainerInset = NSSize(width: 8, height: 9)
        textView.isVerticallyResizable = true
        textView.isHorizontallyResizable = false
        textView.autoresizingMask = [.width]
        textView.textContainer?.widthTracksTextView = true
        textView.textContainer?.containerSize = NSSize(width: initialInnerWidth, height: CGFloat.greatestFiniteMagnitude)
        textView.frame = NSRect(x: 0, y: 0, width: initialInnerWidth, height: initialTextHeight)
        textView.minSize = NSSize(width: 0, height: 56)
        textView.maxSize = NSSize(width: .greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        textView.string = session.text
        textView.onEscape = { [weak self] in self?.onClose() }
        textView.onSearch = { [weak self] in self?.performSearch() }
        textView.onCopy = { [weak self] in self?.copyAndClose() }
        textScroll.documentView = textView

        inputContainer.addSubview(textScroll)
        addSubview(inputContainer)

        textHeightConstraint = inputContainer.heightAnchor.constraint(equalToConstant: initialTextHeight)
        NSLayoutConstraint.activate([
            inputContainer.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 14),
            inputContainer.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -14),
            inputContainer.topAnchor.constraint(equalTo: header.bottomAnchor, constant: 8),
            textHeightConstraint,
            textScroll.leadingAnchor.constraint(equalTo: inputContainer.leadingAnchor),
            textScroll.trailingAnchor.constraint(equalTo: inputContainer.trailingAnchor),
            textScroll.topAnchor.constraint(equalTo: inputContainer.topAnchor),
            textScroll.bottomAnchor.constraint(equalTo: inputContainer.bottomAnchor)
        ])

        let settings = ActionButton(L10n.t("设置", "Settings"), icon: .settings, style: .secondary, height: 30)
        settings.onClick = { [weak self] in self?.onOpenSettings() }

        copyButton.onClick = { [weak self] in self?.copyAndClose() }
        let search = ActionButton(L10n.t("搜索", "Search"), icon: .search, style: .prominent, height: 30)
        search.onClick = { [weak self] in self?.performSearch() }

        pluginCardsStack.orientation = .vertical
        pluginCardsStack.alignment = .leading
        pluginCardsStack.spacing = 6
        pluginCardsStack.translatesAutoresizingMaskIntoConstraints = false
        pluginCardsStack.isHidden = true
        addSubview(pluginCardsStack)

        let bottom = makeHStack([settings, makeFlexibleSpacer(), copyButton, search], spacing: 6, alignment: .centerY)
        addSubview(bottom)
        pluginCardsTopConstraint = pluginCardsStack.topAnchor.constraint(equalTo: inputContainer.bottomAnchor, constant: 0)
        NSLayoutConstraint.activate([
            pluginCardsStack.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 14),
            pluginCardsStack.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -14),
            pluginCardsTopConstraint,
            bottom.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 14),
            bottom.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -14),
            bottom.topAnchor.constraint(equalTo: pluginCardsStack.bottomAnchor, constant: 10),
            bottom.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -12),
            bottom.heightAnchor.constraint(equalToConstant: 30)
        ])
        refreshAppearanceColors()
    }

    func focus() {
        window?.makeFirstResponder(self)
    }

    func setPinned(_ pinned: Bool) {
        session.isPinned = pinned
        pinButton.setActive(pinned)
    }

    func copyAndClose() {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(session.text, forType: .string)
        onClose()
    }

    func performSearch() {
        guard let url = searchEngine.searchURL(for: session.text.trimmingCharacters(in: .whitespacesAndNewlines)) else { return }
        NSWorkspace.shared.open(url)
    }

    override func layout() {
        super.layout()
        let width = textScroll.contentSize.width
        guard width > 40 else { return }
        if abs(width - lastMeasuredWidth) > 1 {
            lastMeasuredWidth = width
            recalculateTextHeight()
        }
    }

    func textDidChange(_ notification: Notification) {
        session.text = textView.string
        charLabel.stringValue = L10n.t("\(session.charCount) 字", "\(session.charCount) chars")
        recalculateTextHeight()
    }

    private func recalculateTextHeight() {
        guard let layoutManager = textView.layoutManager, let container = textView.textContainer else { return }
        let width = max(60, textScroll.contentSize.width)
        if abs(container.containerSize.width - width) > 1 {
            container.containerSize = NSSize(width: width, height: CGFloat.greatestFiniteMagnitude)
        }
        layoutManager.ensureLayout(for: container)
        let used = layoutManager.usedRect(for: container)
        let raw = ceil(used.height + textView.textContainerInset.height * 2 + 8)
        let height = min(max(raw, 56), 320)
        let needsScroll = raw > 320
        if textScroll.hasVerticalScroller != needsScroll {
            textScroll.hasVerticalScroller = needsScroll
            if needsScroll { textScroll.ensureThinScroller() }
        }
        if !needsScroll {
            textScroll.contentView.scroll(to: .zero)
            textScroll.reflectScrolledClipView(textScroll.contentView)
        }
        if abs(textHeightConstraint.constant - height) > 1 {
            textHeightConstraint.constant = height
            needsLayout = true
            onHeightChange()
        }
    }

    var chromeHeight: CGFloat { 100 + extraPluginHeight }

    func setPluginDirectives(_ directives: [PluginUiDirective]) {
        for view in pluginCardsStack.arrangedSubviews {
            pluginCardsStack.removeArrangedSubview(view)
            view.removeFromSuperview()
        }
        let inlineCards = directives.filter { $0.type == "inline_card" }
        guard !inlineCards.isEmpty else {
            pluginCardsStack.isHidden = true
            pluginCardsTopConstraint.constant = 0
            extraPluginHeight = 0
            onHeightChange()
            return
        }

        pluginCardsStack.isHidden = false
        pluginCardsTopConstraint.constant = 8
        var addedHeight: CGFloat = 8
        for card in inlineCards {
            let box = NSView()
            box.translatesAutoresizingMaskIntoConstraints = false
            box.wantsLayer = true
            box.layer?.cornerRadius = 8
            box.layer?.cornerCurve = .continuous
            box.layer?.borderWidth = 1
            box.layer?.backgroundColor = Theme.accentSoft.cgColor
            box.layer?.borderColor = Theme.accentBorder.cgColor

            let titleLabel = makeLabel(card.title, size: 11, weight: .semibold, color: Theme.accent)
            let bodyLabel = makeLabel(card.body, size: 12.5, color: .labelColor, lines: 4)
            bodyLabel.isSelectable = true

            var headerItems: [NSView] = [makeIconView(.plug, size: 12, color: Theme.accent), titleLabel, makeFlexibleSpacer()]
            if card.copyable {
                let cp = ActionButton(L10n.t("复制", "Copy"), icon: .copy, style: .secondary, height: 22)
                cp.onClick = {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(card.body, forType: .string)
                }
                headerItems.append(cp)
            }
            let headRow = makeHStack(headerItems, spacing: 5, alignment: .centerY)
            let vStack = makeVStack([headRow, bodyLabel], spacing: 4, fill: true)
            vStack.translatesAutoresizingMaskIntoConstraints = false
            box.addSubview(vStack)
            NSLayoutConstraint.activate([
                vStack.leadingAnchor.constraint(equalTo: box.leadingAnchor, constant: 10),
                vStack.trailingAnchor.constraint(equalTo: box.trailingAnchor, constant: -10),
                vStack.topAnchor.constraint(equalTo: box.topAnchor, constant: 8),
                vStack.bottomAnchor.constraint(equalTo: box.bottomAnchor, constant: -8)
            ])
            pluginCardsStack.addArrangedSubview(box)
            box.widthAnchor.constraint(equalTo: pluginCardsStack.widthAnchor).isActive = true
            addedHeight += 76
        }
        extraPluginHeight = min(addedHeight, 220)
        needsLayout = true
        onHeightChange()
    }

    var currentTextHeight: CGFloat { textHeightConstraint.constant }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        refreshAppearanceColors()
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshAppearanceColors()
    }

    private func refreshAppearanceColors() {
        effectiveAppearance.performAsCurrentDrawingAppearance {
            let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            layer?.backgroundColor = (dark
                ? NSColor(srgbRed: 0.155, green: 0.155, blue: 0.175, alpha: 0.98)
                : NSColor.white).cgColor
            layer?.borderWidth = 1.0
            layer?.borderColor = (dark
                ? NSColor(white: 1, alpha: 0.22)
                : NSColor(white: 0, alpha: 0.22)).cgColor
            charPill.layer?.backgroundColor = Theme.subtle.cgColor
            charPill.layer?.borderColor = Theme.line.cgColor
            inputContainer.layer?.backgroundColor = (dark
                ? NSColor(srgbRed: 0.115, green: 0.118, blue: 0.132, alpha: 1.0)
                : NSColor(srgbRed: 0.965, green: 0.969, blue: 0.976, alpha: 1.0)).cgColor
            inputContainer.layer?.borderColor = (dark
                ? NSColor(white: 1, alpha: 0.16)
                : NSColor(white: 0, alpha: 0.16)).cgColor
        }
    }
}

@MainActor
final class ResultSession {
    var text: String
    var isPinned: Bool = false

    var charCount: Int {
        text.unicodeScalars.filter { !CharacterSet.whitespacesAndNewlines.contains($0) }.count
    }

    init(text: String) {
        self.text = text
    }
}

@MainActor
final class ResultPanelController {
    static let shared = ResultPanelController()

    private var panel: ResultPanel?
    var isVisible: Bool { panel?.isVisible == true }
    private var contentView: ResultPanelView?
    private var session: ResultSession?
    private var resizeObserver: NSObjectProtocol?
    private var globalMouseMonitor: Any?
    private var localMouseMonitor: Any?
    private var shownAtUptime: TimeInterval = 0
    private var currentCardWidth: CGFloat = 360

    private let minPanelWidth: CGFloat = 340
    private let maxPanelWidth: CGFloat = 600
    private let minTextHeight: CGFloat = 56
    private let maxTextHeight: CGFloat = 340
    // 26pt transparent buffer clears shadowRadius=10 + offset.y=-3 without clipping bottom blur while saving backing store.
    private let shadowPad: CGFloat = 26

    private init() {}

    /// Synchronously calculates tight-fit card width (340..600pt) based strictly on widest line and text height (56..340pt).
    private func computeIdealMetrics(text: String, fontSize: CGFloat, maxAllowedWidth: CGFloat) -> (width: CGFloat, textHeight: CGFloat, needsScroll: Bool) {
        let font = NSFont.systemFont(ofSize: fontSize)
        let attrs: [NSAttributedString.Key: Any] = [.font: font]
        let lines = text.components(separatedBy: .newlines)
        let maxLineWidth = lines.map { ($0 as NSString).size(withAttributes: attrs).width }.max() ?? 0

        let effectiveMax = min(maxPanelWidth, max(minPanelWidth, maxAllowedWidth))
        // Horizontal chrome: 14*2 card padding + 8*2 textContainerInset + 10 lineFragmentPadding + 2px crisp fit
        let width = min(max(ceil(maxLineWidth + 56), minPanelWidth), effectiveMax)

        // Exact wrapped text height via NSLayoutManager at exact inner scroll width
        let innerScrollWidth = width - 28
        let textContainerWidth = max(120, innerScrollWidth - 16)
        let measureText = text.hasSuffix("\n") ? (text + " ") : text
        let used = (measureText as NSString).boundingRect(
            with: NSSize(width: max(80, textContainerWidth - 10), height: .greatestFiniteMagnitude),
            options: [.usesLineFragmentOrigin, .usesFontLeading],
            attributes: attrs
        )

        let rawHeight = ceil(used.height + 18 + 8)
        let textHeight = min(max(rawHeight, minTextHeight), maxTextHeight)
        let needsScroll = rawHeight > maxTextHeight
        return (width, textHeight, needsScroll)
    }

    func show(result: OCRResult, onOpenSettings: @escaping () -> Void) {
        close()
        let session = ResultSession(text: result.text)
        self.session = session

        let mouse = NSEvent.mouseLocation
        let screenFrame = NSScreen.screens.first(where: { NSMouseInRect(mouse, $0.frame, false) })?.visibleFrame
            ?? NSScreen.main?.visibleFrame
            ?? NSRect(x: 0, y: 0, width: 1280, height: 800)

        let fontSize = CGFloat(AppState.shared.resultFontSize.rawValue)
        let metrics = computeIdealMetrics(text: result.text, fontSize: fontSize, maxAllowedWidth: screenFrame.width - 80)
        self.currentCardWidth = metrics.width
        let cardHeight = min(max(100 + metrics.textHeight, 156), 620)
        let winWidth = metrics.width + shadowPad * 2
        let winHeight = cardHeight + shadowPad * 2

        let panel = ResultPanel(
            contentRect: NSRect(x: 0, y: 0, width: winWidth, height: winHeight),
            styleMask: [.borderless, .nonactivatingPanel, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false
        )
        panel.minSize = NSSize(width: minPanelWidth + shadowPad * 2, height: 156 + shadowPad * 2)
        panel.maxSize = NSSize(width: max(860, screenFrame.width - 40) + shadowPad * 2, height: 680 + shadowPad * 2)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        // Disable macOS system window rim; draw soft modern CALayer shadow matching DropdownPanel.
        panel.hasShadow = false
        panel.isMovable = true
        panel.isMovableByWindowBackground = false
        // Float above the active app so .nonactivatingPanel stays visible without pulling Control Center forward.
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]

        let hostView = NSView(frame: NSRect(x: 0, y: 0, width: winWidth, height: winHeight))

        let dark = NSApp.effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        let shadowWrap = ShadowContainerView(cornerRadius: 12)
        shadowWrap.translatesAutoresizingMaskIntoConstraints = false
        shadowWrap.wantsLayer = true
        shadowWrap.layer?.cornerRadius = 12
        shadowWrap.layer?.cornerCurve = .continuous
        shadowWrap.layer?.masksToBounds = false
        shadowWrap.layer?.backgroundColor = (dark ? NSColor(srgbRed: 0.155, green: 0.155, blue: 0.175, alpha: 1.0) : NSColor.white).cgColor
        shadowWrap.layer?.shadowColor = NSColor.black.cgColor
        shadowWrap.layer?.shadowOpacity = dark ? 0.40 : 0.14
        shadowWrap.layer?.shadowRadius = 10
        shadowWrap.layer?.shadowOffset = CGSize(width: 0, height: -3)

        let view = ResultPanelView(
            session: session,
            fontSize: fontSize,
            engine: AppState.shared.searchEngine,
            initialInnerWidth: metrics.width - 28,
            initialTextHeight: metrics.textHeight,
            initialNeedsScroll: metrics.needsScroll,
            onClose: { [weak self] in self?.close() },
            onOpenSettings: { [weak self] in
                self?.close()
                onOpenSettings()
            },
            onHeightChange: { [weak self] in self?.resizeToFit() }
        )

        shadowWrap.addSubview(view)
        hostView.addSubview(shadowWrap)
        NSLayoutConstraint.activate([
            shadowWrap.leadingAnchor.constraint(equalTo: hostView.leadingAnchor, constant: shadowPad),
            shadowWrap.trailingAnchor.constraint(equalTo: hostView.trailingAnchor, constant: -shadowPad),
            shadowWrap.topAnchor.constraint(equalTo: hostView.topAnchor, constant: shadowPad),
            shadowWrap.bottomAnchor.constraint(equalTo: hostView.bottomAnchor, constant: -shadowPad),
            view.leadingAnchor.constraint(equalTo: shadowWrap.leadingAnchor),
            view.trailingAnchor.constraint(equalTo: shadowWrap.trailingAnchor),
            view.topAnchor.constraint(equalTo: shadowWrap.topAnchor),
            view.bottomAnchor.constraint(equalTo: shadowWrap.bottomAnchor)
        ])

        panel.contentView = hostView
        self.panel = panel
        self.contentView = view
        self.resizeObserver = NotificationCenter.default.addObserver(
            forName: NSWindow.didResizeNotification,
            object: panel,
            queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, let p = self.panel else { return }
                self.currentCardWidth = max(self.minPanelWidth, p.frame.width - self.shadowPad * 2)
            }
        }

        panel.onEscape = { [weak self] in self?.close() }
        panel.onTogglePin = { [weak self] in self?.togglePin() }
        panel.onSearch = { [weak self] in self?.contentView?.performSearch() }
        panel.onCopy = { [weak self] in self?.contentView?.copyAndClose() }

        hostView.layoutSubtreeIfNeeded()
        position(panel)
        panel.makeKeyAndOrderFront(nil)
        view.focus()
        shownAtUptime = ProcessInfo.processInfo.systemUptime
        installOutsideClickMonitors()
    }

    private func position(_ panel: NSPanel) {
        let mouse = NSEvent.mouseLocation
        let screen = NSScreen.screens.first(where: { NSMouseInRect(mouse, $0.frame, false) })?.visibleFrame
            ?? NSScreen.main?.visibleFrame
            ?? NSRect(x: 0, y: 0, width: 1280, height: 800)
        let cardW = currentCardWidth
        let cardH = panel.frame.height - shadowPad * 2
        // Spotlight-style optical center on the active screen: horizontally centered, ~38% down from top.
        var cardX = screen.minX + floor((screen.width - cardW) / 2)
        var cardY = screen.maxY - floor(screen.height * 0.38) - floor(cardH / 2)
        cardX = min(max(screen.minX + 20, cardX), screen.maxX - cardW - 20)
        cardY = min(max(screen.minY + 24, cardY), screen.maxY - cardH - 24)
        panel.setFrameOrigin(NSPoint(x: cardX - shadowPad, y: cardY - shadowPad))
    }

    private func resizeToFit(initial: Bool = false) {
        guard let panel, let view = contentView else { return }
        let cardHeight = min(max(view.chromeHeight + view.currentTextHeight, 156), 620)
        let targetHeight = cardHeight + shadowPad * 2
        var frame = panel.frame
        if abs(frame.height - targetHeight) < 1 { return }
        if initial {
            frame.size.height = targetHeight
        } else {
            let delta = targetHeight - frame.height
            frame.origin.y -= delta
            frame.size.height = targetHeight
        }
        panel.setFrame(frame, display: true, animate: false)
        panel.contentView?.needsLayout = true
        panel.contentView?.layoutSubtreeIfNeeded()
    }

    func applyPluginDirectives(_ directives: [PluginUiDirective]) {
        guard isVisible, let contentView else { return }
        contentView.setPluginDirectives(directives)
    }

    private func togglePin() {
        guard let panel, let session, let view = contentView else { return }
        session.isPinned.toggle()
        panel.level = session.isPinned ? .statusBar : .floating
        view.setPinned(session.isPinned)
    }

    private func installOutsideClickMonitors() {
        removeOutsideClickMonitors()
        globalMouseMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            Task { @MainActor [weak self] in
                guard let self, let panel = self.panel, let session = self.session else { return }
                guard !session.isPinned else { return }
                guard ProcessInfo.processInfo.systemUptime - self.shownAtUptime > 0.15 else { return }
                let visibleCard = panel.frame.insetBy(dx: self.shadowPad - 6, dy: self.shadowPad - 6)
                if !visibleCard.contains(NSEvent.mouseLocation) {
                    self.close()
                }
            }
        }
        localMouseMonitor = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] event in
            guard let self, let panel = self.panel, let session = self.session else { return event }
            guard !session.isPinned else { return event }
            guard ProcessInfo.processInfo.systemUptime - self.shownAtUptime > 0.15 else { return event }
            if event.window !== panel {
                self.close()
                return event
            }
            if let contentBounds = panel.contentView?.bounds {
                let cardHitRect = contentBounds.insetBy(dx: self.shadowPad - 6, dy: self.shadowPad - 6)
                if !cardHitRect.contains(event.locationInWindow) {
                    self.close()
                }
            }
            return event
        }
    }

    private func removeOutsideClickMonitors() {
        if let m = globalMouseMonitor {
            NSEvent.removeMonitor(m)
            globalMouseMonitor = nil
        }
        if let m = localMouseMonitor {
            NSEvent.removeMonitor(m)
            localMouseMonitor = nil
        }
    }

    func close() {
        removeOutsideClickMonitors()
        if let obs = resizeObserver {
            NotificationCenter.default.removeObserver(obs)
            resizeObserver = nil
        }
        if let p = panel {
            panel = nil
            p.onEscape = nil
            p.onTogglePin = nil
            p.onSearch = nil
            p.onCopy = nil
            p.orderOut(nil)
            p.contentView = nil
            p.close()
        }
        contentView = nil
        session = nil
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) {
            malloc_zone_pressure_relief(nil, 0)
        }
    }
}
