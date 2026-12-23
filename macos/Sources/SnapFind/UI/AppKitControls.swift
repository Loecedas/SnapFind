import AppKit
import QuartzCore

enum Theme {
    static let accent = NSColor(srgbRed: 0.0, green: 0.404, blue: 0.753, alpha: 1.0)
    static let accentSoft = NSColor(srgbRed: 0.929, green: 0.961, blue: 0.988, alpha: 1.0)
    static let accentBorder = NSColor(srgbRed: 0.725, green: 0.851, blue: 0.953, alpha: 1.0)
    static let success = NSColor(srgbRed: 0.024, green: 0.463, blue: 0.278, alpha: 1.0)
    static let successSoft = NSColor(srgbRed: 0.925, green: 0.992, blue: 0.953, alpha: 1.0)
    static let successBorder = NSColor(srgbRed: 0.671, green: 0.937, blue: 0.776, alpha: 1.0)
    static let warning = NSColor(srgbRed: 0.706, green: 0.325, blue: 0.035, alpha: 1.0)
    static let danger = NSColor(srgbRed: 0.706, green: 0.137, blue: 0.094, alpha: 1.0)
    static let dangerSoft = NSColor(srgbRed: 0.996, green: 0.953, blue: 0.949, alpha: 1.0)

    static let page = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(srgbRed: 0.125, green: 0.125, blue: 0.137, alpha: 1)
                : NSColor(srgbRed: 0.953, green: 0.953, blue: 0.953, alpha: 1)
    }

    static let sidebar = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(srgbRed: 0.106, green: 0.106, blue: 0.118, alpha: 1)
                : NSColor(srgbRed: 0.953, green: 0.953, blue: 0.953, alpha: 1)
    }

    static let card = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(srgbRed: 0.149, green: 0.149, blue: 0.169, alpha: 1)
                : .white
    }

    static let input = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(srgbRed: 0.184, green: 0.184, blue: 0.204, alpha: 1)
                : .white
    }

    static let subtle = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(white: 1, alpha: 0.045)
                : NSColor(white: 0, alpha: 0.028)
    }

    static let hoverSurface = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(srgbRed: 0.22, green: 0.22, blue: 0.245, alpha: 1)
                : NSColor(srgbRed: 0.955, green: 0.962, blue: 0.972, alpha: 1)
    }

    static let pressSurface = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(srgbRed: 0.26, green: 0.26, blue: 0.29, alpha: 1)
                : NSColor(srgbRed: 0.915, green: 0.925, blue: 0.942, alpha: 1)
    }

    static let line = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(white: 1, alpha: 0.10)
                : NSColor(white: 0, alpha: 0.10)
    }

    static let inputBorder = NSColor(name: nil) { appearance in
            appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
                ? NSColor(white: 1, alpha: 0.16)
                : NSColor(white: 0, alpha: 0.14)
    }
}

@MainActor
func makeLabel(_ text: String, size: CGFloat = 12, weight: NSFont.Weight = .regular, color: NSColor = .labelColor, lines: Int = 1) -> NSTextField {
    let label = NSTextField(labelWithString: text)
    label.font = .systemFont(ofSize: size, weight: weight)
    label.textColor = color
    label.alignment = .left
    label.maximumNumberOfLines = lines
    label.lineBreakMode = lines == 1 ? .byTruncatingTail : .byWordWrapping
    label.cell?.wraps = lines != 1
    label.translatesAutoresizingMaskIntoConstraints = false
    label.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
    return label
}

@MainActor
func makeKeycapBadge(_ text: String) -> NSView {
    let lbl = NSTextField(labelWithString: text)
    lbl.font = .monospacedSystemFont(ofSize: 10.5, weight: .semibold)
    lbl.textColor = .labelColor
    lbl.alignment = .center
    lbl.translatesAutoresizingMaskIntoConstraints = false
    lbl.setContentCompressionResistancePriority(.required, for: .horizontal)
    lbl.setContentHuggingPriority(.required, for: .horizontal)

    let box = RoundedBoxView(radius: 4, fillColor: Theme.subtle, strokeColor: Theme.line, borderWidth: 1)
    box.addSubview(lbl)
    NSLayoutConstraint.activate([
        box.heightAnchor.constraint(equalToConstant: 19),
        box.widthAnchor.constraint(greaterThanOrEqualToConstant: 22),
        lbl.leadingAnchor.constraint(equalTo: box.leadingAnchor, constant: 6),
        lbl.trailingAnchor.constraint(equalTo: box.trailingAnchor, constant: -6),
        lbl.centerYAnchor.constraint(equalTo: box.centerYAnchor)
    ])
    return box
}

@MainActor
func makeIconView(_ icon: LucideIcon, size: CGFloat = 16, color: NSColor = .secondaryLabelColor) -> NSImageView {
    let imageView = NSImageView()
    imageView.image = LucideImage.image(icon, size: size, color: color)
    imageView.imageScaling = .scaleProportionallyUpOrDown
    imageView.translatesAutoresizingMaskIntoConstraints = false
    imageView.widthAnchor.constraint(equalToConstant: size).isActive = true
    imageView.heightAnchor.constraint(equalToConstant: size).isActive = true
    return imageView
}

@MainActor
func makeVStack(_ views: [NSView], spacing: CGFloat = 0, alignment: NSLayoutConstraint.Attribute = .leading, fill: Bool = false, edgeInsets: NSEdgeInsets = .init(top: 0, left: 0, bottom: 0, right: 0)) -> NSStackView {
    let stack = NSStackView(views: views)
    stack.orientation = .vertical
    stack.alignment = fill ? .leading : alignment
    stack.spacing = spacing
    stack.edgeInsets = edgeInsets
    stack.translatesAutoresizingMaskIntoConstraints = false
    if fill {
        for view in views {
            view.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -(edgeInsets.left + edgeInsets.right)).isActive = true
        }
    }
    return stack
}

@MainActor
func makeHStack(_ views: [NSView], spacing: CGFloat = 0, alignment: NSLayoutConstraint.Attribute = .centerY, edgeInsets: NSEdgeInsets = .init(top: 0, left: 0, bottom: 0, right: 0)) -> NSStackView {
    let stack = NSStackView(views: views)
    stack.orientation = .horizontal
    stack.alignment = alignment
    stack.spacing = spacing
    stack.edgeInsets = edgeInsets
    stack.translatesAutoresizingMaskIntoConstraints = false
    return stack
}

@MainActor
func makeDivider() -> NSView {
    DividerLine()
}

@MainActor
func makeFlexibleSpacer() -> NSView {
    let view = NSView()
    view.translatesAutoresizingMaskIntoConstraints = false
    view.setContentHuggingPriority(.init(1), for: .horizontal)
    view.setContentCompressionResistancePriority(.init(1), for: .horizontal)
    return view
}

/// Lightweight zero-CALayer rounded container that draws background & border in draw(_:),
/// eliminating dozens of separate Retina offscreen backing stores inside Control Center.
class RoundedBoxView: NSView {
    var radius: CGFloat
    var fillColor: NSColor
    var strokeColor: NSColor?
    var borderWidth: CGFloat

    init(radius: CGFloat = 8, fillColor: NSColor = Theme.card, strokeColor: NSColor? = Theme.line, borderWidth: CGFloat = 1) {
        self.radius = radius
        self.fillColor = fillColor
        self.strokeColor = strokeColor
        self.borderWidth = borderWidth
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        let inset = (strokeColor != nil && borderWidth > 0) ? borderWidth * 0.5 : 0
        let rect = bounds.insetBy(dx: inset, dy: inset)
        guard rect.width > 0, rect.height > 0 else { return }
        let path = NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius)
        fillColor.setFill()
        path.fill()
        if let stroke = strokeColor, borderWidth > 0 {
            path.lineWidth = borderWidth
            stroke.setStroke()
            path.stroke()
        }
    }
}

final class CardView: RoundedBoxView {
    init(content: NSView, padding: NSEdgeInsets = .init(top: 20, left: 20, bottom: 20, right: 20), radius: CGFloat = 10, fillColor: NSColor = Theme.card, strokeColor: NSColor = Theme.line) {
        super.init(radius: radius, fillColor: fillColor, strokeColor: strokeColor, borderWidth: 1)
        content.translatesAutoresizingMaskIntoConstraints = false
        addSubview(content)
        NSLayoutConstraint.activate([
            content.topAnchor.constraint(equalTo: topAnchor, constant: padding.top),
            content.leadingAnchor.constraint(equalTo: leadingAnchor, constant: padding.left),
            content.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -padding.right),
            content.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -padding.bottom)
        ])
    }

    required init?(coder: NSCoder) { fatalError() }
}

final class DividerLine: NSView {
    init() {
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        heightAnchor.constraint(equalToConstant: 1).isActive = true
    }
    required init?(coder: NSCoder) { fatalError() }
    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        needsDisplay = true
    }
    override func draw(_ dirtyRect: NSRect) {
        Theme.line.setFill()
        dirtyRect.intersection(bounds).fill()
    }
}

enum ActionButtonStyle {
    case secondary, prominent, tinted, destructive, darkGhost, darkGhostMuted
}

final class ActionButton: NSControl {
    private let label = makeLabel("", size: 12.5, weight: .medium)
    private let iconView = NSImageView()
    private var style: ActionButtonStyle = .secondary
    private let buttonHeight: CGFloat
    private var trackingArea: NSTrackingArea?
    private var isHovered = false
    private var isPressed = false
    var onClick: (() -> Void)?

    init(_ title: String, icon: LucideIcon? = nil, style: ActionButtonStyle = .secondary, height: CGFloat = 32, minWidth: CGFloat? = nil) {
        self.style = style
        self.buttonHeight = height
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 6
        layer?.cornerCurve = .continuous
        layer?.borderWidth = (style == .prominent || style == .darkGhost || style == .darkGhostMuted) ? 0 : 1

        label.stringValue = title
        label.isHidden = title.isEmpty
        label.font = .systemFont(ofSize: 12.5, weight: style == .prominent ? .semibold : .medium)
        label.alignment = .center
        label.isSelectable = false

        let stack = NSStackView()
        stack.orientation = .horizontal
        stack.alignment = .centerY
        stack.spacing = 5
        stack.translatesAutoresizingMaskIntoConstraints = false
        if let icon {
            iconView.image = LucideImage.image(icon, size: 14, color: (style == .prominent || style == .darkGhost || style == .darkGhostMuted) ? .white : nil)
            iconView.imageScaling = .scaleProportionallyUpOrDown
            iconView.translatesAutoresizingMaskIntoConstraints = false
            iconView.widthAnchor.constraint(equalToConstant: 14).isActive = true
            iconView.heightAnchor.constraint(equalToConstant: 14).isActive = true
            stack.addArrangedSubview(iconView)
        }
        stack.addArrangedSubview(label)
        addSubview(stack)
        let hPad: CGFloat = title.isEmpty ? 6 : 11
        NSLayoutConstraint.activate([
            stack.centerXAnchor.constraint(equalTo: centerXAnchor),
            stack.centerYAnchor.constraint(equalTo: centerYAnchor),
            stack.leadingAnchor.constraint(greaterThanOrEqualTo: leadingAnchor, constant: hPad),
            stack.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -hPad),
            heightAnchor.constraint(equalToConstant: height)
        ])
        if let minWidth { widthAnchor.constraint(greaterThanOrEqualToConstant: minWidth).isActive = true }
        refreshColors()
    }

    required init?(coder: NSCoder) { fatalError() }

    func setTitle(_ title: String) {
        label.stringValue = title
        label.isHidden = title.isEmpty
        invalidateIntrinsicContentSize()
    }

    func setStyle(_ newStyle: ActionButtonStyle) {
        style = newStyle
        layer?.borderWidth = (style == .prominent || style == .darkGhost || style == .darkGhostMuted) ? 0 : 1
        label.font = .systemFont(ofSize: 12.5, weight: style == .prominent ? .semibold : .medium)
        refreshColors(animated: false)
    }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
    }

    override var intrinsicContentSize: NSSize {
        if label.stringValue.isEmpty {
            return NSSize(width: iconView.image == nil ? 0 : buttonHeight, height: buttonHeight)
        }
        var width = label.intrinsicContentSize.width + 22
        if iconView.image != nil { width += 19 }
        return NSSize(width: max(width, 52), height: buttonHeight)
    }

    override var isEnabled: Bool {
        didSet { alphaValue = isEnabled ? 1 : 0.45 }
    }

    override var mouseDownCanMoveWindow: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        guard isEnabled else { return }
        isPressed = true
        refreshColors(animated: true)
    }

    override func mouseUp(with event: NSEvent) {
        guard isEnabled else { return }
        let point = convert(event.locationInWindow, from: nil)
        isPressed = false
        isHovered = bounds.contains(point)
        refreshColors(animated: true)
        if bounds.contains(point) { onClick?() }
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseEntered(with event: NSEvent) {
        guard isEnabled else { return }
        isHovered = true
        refreshColors(animated: true)
    }

    override func mouseExited(with event: NSEvent) {
        isHovered = false
        isPressed = false
        refreshColors(animated: true)
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshColors(animated: false)
    }

    private func refreshColors(animated: Bool = false) {
        let background: NSColor
        let foreground: NSColor
        let border: NSColor
        switch style {
        case .prominent:
            if isPressed {
                background = Theme.accent.blended(withFraction: 0.22, of: .black) ?? Theme.accent
            } else if isHovered {
                background = Theme.accent.blended(withFraction: 0.12, of: .black) ?? Theme.accent
            } else {
                background = Theme.accent
            }
            foreground = .white
            border = .clear
        case .secondary:
            if isPressed {
                background = Theme.pressSurface
            } else if isHovered {
                background = Theme.hoverSurface
            } else {
                background = Theme.card
            }
            foreground = .labelColor
            border = Theme.inputBorder
        case .tinted:
            background = isHovered ? Theme.accentSoft.blended(withFraction: 0.08, of: Theme.accent) ?? Theme.accentSoft : Theme.accentSoft
            foreground = Theme.accent
            border = Theme.accentBorder
        case .destructive:
            background = isHovered ? Theme.dangerSoft.blended(withFraction: 0.08, of: Theme.danger) ?? Theme.dangerSoft : Theme.dangerSoft
            foreground = Theme.danger
            border = Theme.danger.withAlphaComponent(0.28)
        case .darkGhost:
            if isPressed {
                background = NSColor(white: 1, alpha: 0.22)
            } else if isHovered {
                background = NSColor(white: 1, alpha: 0.14)
            } else {
                background = .clear
            }
            foreground = NSColor(white: 1, alpha: 0.94)
            border = .clear
        case .darkGhostMuted:
            if isPressed {
                background = NSColor(white: 1, alpha: 0.20)
            } else if isHovered {
                background = NSColor(white: 1, alpha: 0.14)
            } else {
                background = .clear
            }
            foreground = isHovered ? .white : NSColor(white: 1, alpha: 0.72)
            border = .clear
        }
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        CATransaction.begin()
        CATransaction.setDisableActions(!animated)
        CATransaction.setAnimationDuration(0.12)
        layer?.backgroundColor = background.cgColor
        layer?.borderColor = border.cgColor
        CATransaction.commit()
        label.textColor = foreground
        iconView.contentTintColor = foreground
    }
}

final class SwitchControl: NSControl {
    private let track = NSView()
    private let thumb = NSView()
    private var thumbLeadingConstraint: NSLayoutConstraint!
    private var thumbWidthConstraint: NSLayoutConstraint!
    private var isOnInternal = false
    private var isPressed = false
    var onChange: ((Bool) -> Void)?

    var isOn: Bool {
        get { isOnInternal }
        set {
            isOnInternal = newValue
            updateThumbLayout(animated: false)
            refreshColors(animated: false)
        }
    }

    init(isOn: Bool = false) {
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        widthAnchor.constraint(equalToConstant: 44).isActive = true
        heightAnchor.constraint(equalToConstant: 24).isActive = true

        track.translatesAutoresizingMaskIntoConstraints = false
        track.wantsLayer = true
        track.layer?.cornerRadius = 12
        track.layer?.cornerCurve = .continuous
        addSubview(track)
        NSLayoutConstraint.activate([
            track.leadingAnchor.constraint(equalTo: leadingAnchor),
            track.trailingAnchor.constraint(equalTo: trailingAnchor),
            track.topAnchor.constraint(equalTo: topAnchor),
            track.bottomAnchor.constraint(equalTo: bottomAnchor)
        ])

        thumb.translatesAutoresizingMaskIntoConstraints = false
        thumb.wantsLayer = true
        thumb.layer?.cornerRadius = 9
        thumb.layer?.cornerCurve = .continuous
        thumb.layer?.shadowColor = NSColor.black.cgColor
        thumb.layer?.shadowOpacity = 0.18
        thumb.layer?.shadowRadius = 2.0
        thumb.layer?.shadowOffset = CGSize(width: 0, height: -1)
        thumb.layer?.shadowPath = CGPath(roundedRect: CGRect(x: 0, y: 0, width: 18, height: 18), cornerWidth: 9, cornerHeight: 9, transform: nil)
        addSubview(thumb)

        thumbWidthConstraint = thumb.widthAnchor.constraint(equalToConstant: 18)
        thumbLeadingConstraint = thumb.leadingAnchor.constraint(equalTo: leadingAnchor, constant: isOn ? 23 : 3)
        NSLayoutConstraint.activate([
            thumbWidthConstraint,
            thumb.heightAnchor.constraint(equalToConstant: 18),
            thumb.centerYAnchor.constraint(equalTo: centerYAnchor),
            thumbLeadingConstraint
        ])
        isOnInternal = isOn
        refreshColors(animated: false)
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        let scale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        track.layer?.contentsScale = scale
        thumb.layer?.contentsScale = scale
    }

    override func mouseDown(with event: NSEvent) {
        guard isEnabled else { return }
        isPressed = true
        updateThumbLayout(animated: true)
    }

    override func mouseUp(with event: NSEvent) {
        guard isEnabled else { return }
        let inside = bounds.contains(convert(event.locationInWindow, from: nil))
        isPressed = false
        if inside {
            isOnInternal.toggle()
            updateThumbLayout(animated: true)
            refreshColors(animated: true)
            onChange?(isOnInternal)
        } else {
            updateThumbLayout(animated: true)
        }
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshColors(animated: false)
    }

    private func updateThumbLayout(animated: Bool) {
        let width: CGFloat = isPressed ? 22 : 18
        let leading: CGFloat = isOnInternal ? (44 - 3 - width) : 3
        thumbWidthConstraint.constant = width
        thumbLeadingConstraint.constant = leading
        thumb.layer?.shadowPath = CGPath(roundedRect: CGRect(x: 0, y: 0, width: width, height: 18), cornerWidth: 9, cornerHeight: 9, transform: nil)
        if animated {
            NSAnimationContext.runAnimationGroup { context in
                context.duration = 0.22
                context.timingFunction = CAMediaTimingFunction(controlPoints: 0.22, 1.0, 0.36, 1.0)
                context.allowsImplicitAnimation = true
                self.layoutSubtreeIfNeeded()
            }
        } else {
            layoutSubtreeIfNeeded()
        }
    }

    private func refreshColors(animated: Bool) {
        let scale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        track.layer?.contentsScale = scale
        thumb.layer?.contentsScale = scale
        let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        let offTrack = dark ? NSColor(white: 0.24, alpha: 1) : NSColor(srgbRed: 0.84, green: 0.84, blue: 0.86, alpha: 1)
        let border = dark ? NSColor(white: 1, alpha: 0.14) : NSColor(white: 0, alpha: 0.08)

        CATransaction.begin()
        CATransaction.setDisableActions(!animated)
        CATransaction.setAnimationDuration(0.20)
        track.layer?.backgroundColor = (isOnInternal ? Theme.accent : offTrack).cgColor
        track.layer?.borderWidth = isOnInternal ? 0 : 1
        track.layer?.borderColor = border.cgColor
        thumb.layer?.backgroundColor = NSColor.white.cgColor
        CATransaction.commit()
    }
}

/// Transparent-slot, honest-proportional overlay scrollbar (6pt rounded pill matching macOS feel).
final class ThinScroller: NSScroller {
    override class func scrollerWidth(for controlSize: NSControl.ControlSize, scrollerStyle: NSScroller.Style) -> CGFloat {
        10
    }

    override func drawKnobSlot(in slotRect: NSRect, highlight flag: Bool) {
        // Keep the scroll track completely transparent so it never clashes with the page background.
    }

    override func drawKnob() {
        let knob = rect(for: .knob)
        guard knob.height > 4 else { return }
        let track = bounds.insetBy(dx: 0, dy: 4)
        guard track.height > 8 else { return }
        let pillWidth: CGFloat = 6
        // Preserve honest proportional thumb height (min 28pt) so slightly-overflowing pages scroll smoothly 1:1.
        let pillHeight = min(track.height, max(28, knob.height - 8))
        let travel = max(0, track.height - pillHeight)
        let pillY = track.minY + travel * CGFloat(doubleValue)
        let pillRect = NSRect(
            x: knob.midX - pillWidth / 2,
            y: pillY,
            width: pillWidth,
            height: pillHeight
        )
        let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        let color = dark ? NSColor(white: 1, alpha: 0.40) : NSColor(white: 0, alpha: 0.30)
        color.setFill()
        NSBezierPath(roundedRect: pillRect, xRadius: pillWidth / 2, yRadius: pillWidth / 2).fill()
    }
}

final class ThinScrollView: NSScrollView {
    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        configureThinScroller()
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
        configureThinScroller()
    }

    private func configureThinScroller() {
        hasVerticalScroller = true
        autohidesScrollers = true
        scrollerStyle = .overlay
        ensureThinScroller()
    }

    func ensureThinScroller() {
        if !(verticalScroller is ThinScroller) {
            let scroller = ThinScroller(frame: .zero)
            scroller.scrollerStyle = .overlay
            verticalScroller = scroller
        }
    }
}

private final class DropdownPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

private final class DropdownRow: NSView {
    private let label: NSTextField
    private let checkView = NSImageView()
    private let isSelected: Bool
    private var trackingArea: NSTrackingArea?
    private var isHighlighted = false
    var onPick: (() -> Void)?
    var onHoverChange: ((Bool) -> Void)?

    init(title: String, isSelected: Bool) {
        self.isSelected = isSelected
        self.label = makeLabel(title, size: 12.5, weight: isSelected ? .semibold : .regular, color: isSelected ? .white : .labelColor)
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 6
        layer?.cornerCurve = .continuous
        heightAnchor.constraint(equalToConstant: 30).isActive = true

        addSubview(label)

        checkView.image = LucideImage.image(.check, size: 12, color: .white)
        checkView.contentTintColor = .white
        checkView.isHidden = !isSelected
        checkView.translatesAutoresizingMaskIntoConstraints = false
        addSubview(checkView)

        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 10),
            label.centerYAnchor.constraint(equalTo: centerYAnchor),
            label.trailingAnchor.constraint(lessThanOrEqualTo: checkView.leadingAnchor, constant: -6),
            checkView.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -10),
            checkView.centerYAnchor.constraint(equalTo: centerYAnchor),
            checkView.widthAnchor.constraint(equalToConstant: 12),
            checkView.heightAnchor.constraint(equalToConstant: 12)
        ])
        refreshColors()
    }

    required init?(coder: NSCoder) { fatalError() }

    func setHighlighted(_ highlighted: Bool) {
        isHighlighted = highlighted
        refreshColors()
    }

    override func mouseDown(with event: NSEvent) {
        onPick?()
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseEntered(with event: NSEvent) {
        isHighlighted = true
        refreshColors()
        onHoverChange?(true)
    }

    override func mouseExited(with event: NSEvent) {
        isHighlighted = false
        refreshColors()
        onHoverChange?(false)
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshColors()
    }

    private func refreshColors() {
        effectiveAppearance.performAsCurrentDrawingAppearance {
            layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
            if isSelected {
                layer?.backgroundColor = Theme.accent.cgColor
                label.textColor = .white
                checkView.contentTintColor = .white
            } else if isHighlighted {
                layer?.backgroundColor = Theme.subtle.cgColor
                label.textColor = .labelColor
            } else {
                layer?.backgroundColor = NSColor.clear.cgColor
                label.textColor = .labelColor
            }
        }
    }
}

private final class DropdownPopupCard: NSView {
    private var rows: [DropdownRow] = []
    private(set) var highlightedIndex: Int

    init(items: [String], selectedIndex: Int, onPick: @escaping (Int) -> Void) {
        self.highlightedIndex = selectedIndex
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 10
        layer?.cornerCurve = .continuous
        layer?.borderWidth = 0.5
        layer?.masksToBounds = true

        rows = items.enumerated().map { index, title -> DropdownRow in
            let row = DropdownRow(title: title, isSelected: index == selectedIndex)
            row.onPick = { onPick(index) }
            row.onHoverChange = { [weak self] hovered in
                if hovered { self?.setHighlighted(index: index) }
            }
            return row
        }
        let stack = makeVStack(rows, spacing: 2, fill: true, edgeInsets: NSEdgeInsets(top: 4, left: 4, bottom: 4, right: 4))
        addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: trailingAnchor),
            stack.topAnchor.constraint(equalTo: topAnchor),
            stack.bottomAnchor.constraint(equalTo: bottomAnchor)
        ])
        refreshColors()
    }

    required init?(coder: NSCoder) { fatalError() }

    func moveHighlight(delta: Int) {
        guard !rows.isEmpty else { return }
        let next = (highlightedIndex + delta + rows.count) % rows.count
        setHighlighted(index: next)
    }

    func setHighlighted(index: Int) {
        guard rows.indices.contains(index) else { return }
        highlightedIndex = index
        for (idx, row) in rows.enumerated() {
            row.setHighlighted(idx == index)
        }
    }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        refreshColors()
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshColors()
    }

    private func refreshColors() {
        effectiveAppearance.performAsCurrentDrawingAppearance {
            let scale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
            let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            layer?.contentsScale = scale
            layer?.backgroundColor = (dark
                ? NSColor(srgbRed: 0.16, green: 0.16, blue: 0.18, alpha: 0.98)
                : NSColor.white).cgColor
            layer?.borderColor = (dark
                ? NSColor(white: 1, alpha: 0.14)
                : NSColor(white: 0, alpha: 0.10)).cgColor
        }
    }
}

final class DropdownControl: NSControl {
    private static let popupHostNotifications: [Notification.Name] = [
        NSWindow.didResignKeyNotification,
        NSWindow.willCloseNotification,
        NSWindow.didMiniaturizeNotification,
        NSWindow.didMoveNotification,
        NSWindow.didResizeNotification
    ]

    private let label = makeLabel("", size: 12.5)
    private let chevron = NSImageView()
    private let items: [String]
    private var selectedIndex: Int
    private var trackingArea: NSTrackingArea?
    private var isHovered = false
    private var popupPanel: NSPanel?
    private var popupCard: DropdownPopupCard?
    private var popupHostWindow: NSWindow?
    private var popupScrollClipView: NSClipView?
    private var eventMonitor: Any?
    var onSelect: ((Int) -> Void)?

    init(items: [String], selectedIndex: Int = 0, width: CGFloat = 200) {
        self.items = items
        self.selectedIndex = max(0, min(selectedIndex, max(0, items.count - 1)))
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 6
        layer?.cornerCurve = .continuous
        layer?.borderWidth = 1
        widthAnchor.constraint(equalToConstant: width).isActive = true
        heightAnchor.constraint(equalToConstant: 32).isActive = true

        label.stringValue = items.indices.contains(self.selectedIndex) ? items[self.selectedIndex] : ""
        label.lineBreakMode = .byTruncatingTail
        label.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        chevron.image = LucideImage.image(.chevronDown, size: 12)
        chevron.contentTintColor = .secondaryLabelColor
        chevron.translatesAutoresizingMaskIntoConstraints = false
        chevron.wantsLayer = true
        chevron.widthAnchor.constraint(equalToConstant: 12).isActive = true
        chevron.heightAnchor.constraint(equalToConstant: 12).isActive = true

        addSubview(label)
        addSubview(chevron)
        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 10),
            label.centerYAnchor.constraint(equalTo: centerYAnchor),
            label.trailingAnchor.constraint(lessThanOrEqualTo: chevron.leadingAnchor, constant: -6),
            chevron.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -9),
            chevron.centerYAnchor.constraint(equalTo: centerYAnchor)
        ])
        refreshColors()
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
    }

    func setSelectedIndex(_ index: Int) {
        selectedIndex = max(0, min(index, items.count - 1))
        label.stringValue = items.indices.contains(selectedIndex) ? items[selectedIndex] : ""
    }

    override func mouseDown(with event: NSEvent) {
        if popupPanel != nil {
            dismissPopup()
        } else {
            presentPopup()
        }
    }

    override func viewWillMove(toWindow newWindow: NSWindow?) {
        super.viewWillMove(toWindow: newWindow)
        if newWindow == nil { dismissPopup() }
    }

    override func resignFirstResponder() -> Bool {
        dismissPopup()
        return super.resignFirstResponder()
    }

    private func rotateChevron(open: Bool) {
        guard let chevronLayer = chevron.layer else { return }
        chevronLayer.anchorPoint = CGPoint(x: 0.5, y: 0.5)
        chevronLayer.position = CGPoint(x: chevron.frame.midX, y: chevron.frame.midY)
        let anim = CABasicAnimation(keyPath: "transform.rotation.z")
        anim.duration = 0.14
        anim.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        anim.fromValue = open ? 0 : Double.pi
        anim.toValue = open ? Double.pi : 0
        chevronLayer.transform = open ? CATransform3DMakeRotation(CGFloat.pi, 0, 0, 1) : CATransform3DIdentity
        chevronLayer.add(anim, forKey: "rotate")
    }

    private func presentPopup() {
        dismissPopup()
        guard let hostWindow = window, !items.isEmpty else { return }

        let rowHeight: CGFloat = 30
        let rowSpacing: CGFloat = 2
        let padding: CGFloat = 4
        let gap: CGFloat = 5
        let height = padding * 2 + CGFloat(items.count) * rowHeight + CGFloat(max(0, items.count - 1)) * rowSpacing
        let anchor = hostWindow.convertToScreen(convert(bounds, to: nil))
        var originY = anchor.minY - gap - height
        if let screen = hostWindow.screen ?? NSScreen.main, originY < screen.visibleFrame.minY {
            originY = anchor.maxY + gap
        }

        let shadowPad: CGFloat = 16
        let panel = DropdownPanel(
            contentRect: NSRect(
                x: anchor.minX - shadowPad,
                y: originY - shadowPad,
                width: anchor.width + shadowPad * 2,
                height: height + shadowPad * 2
            ),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .floating
        panel.animationBehavior = .none
        panel.isMovable = false
        panel.isReleasedWhenClosed = false
        panel.appearance = hostWindow.effectiveAppearance
        panel.collectionBehavior = [.transient, .ignoresCycle, .fullScreenAuxiliary]
        panel.alphaValue = 0

        let hostView = NSView(frame: NSRect(x: 0, y: 0, width: anchor.width + shadowPad * 2, height: height + shadowPad * 2))
        hostView.wantsLayer = true
        hostView.layer?.backgroundColor = NSColor.clear.cgColor

        let dark = hostWindow.effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
        let shadowWrap = NSView(frame: NSRect(x: shadowPad, y: shadowPad, width: anchor.width, height: height))
        shadowWrap.wantsLayer = true
        shadowWrap.layer?.cornerRadius = 10
        shadowWrap.layer?.cornerCurve = .continuous
        shadowWrap.layer?.masksToBounds = false
        shadowWrap.layer?.backgroundColor = (dark ? NSColor(srgbRed: 0.16, green: 0.16, blue: 0.18, alpha: 0.96) : NSColor.white).cgColor
        shadowWrap.layer?.shadowColor = NSColor.black.cgColor
        shadowWrap.layer?.shadowOpacity = dark ? 0.40 : 0.14
        shadowWrap.layer?.shadowRadius = 10
        shadowWrap.layer?.shadowOffset = CGSize(width: 0, height: -4)
        shadowWrap.layer?.shadowPath = CGPath(roundedRect: shadowWrap.bounds, cornerWidth: 10, cornerHeight: 10, transform: nil)

        let card = DropdownPopupCard(items: items, selectedIndex: selectedIndex) { [weak self] index in
            self?.pick(index)
        }
        shadowWrap.addSubview(card)
        NSLayoutConstraint.activate([
            card.leadingAnchor.constraint(equalTo: shadowWrap.leadingAnchor),
            card.trailingAnchor.constraint(equalTo: shadowWrap.trailingAnchor),
            card.topAnchor.constraint(equalTo: shadowWrap.topAnchor),
            card.bottomAnchor.constraint(equalTo: shadowWrap.bottomAnchor)
        ])
        hostView.addSubview(shadowWrap)
        panel.contentView = hostView

        popupPanel = panel
        popupCard = card
        popupHostWindow = hostWindow
        hostWindow.addChildWindow(panel, ordered: .above)
        panel.orderFront(nil)

        NSAnimationContext.runAnimationGroup { context in
            context.duration = 0.14
            context.timingFunction = CAMediaTimingFunction(name: .easeOut)
            panel.animator().alphaValue = 1
        }

        rotateChevron(open: true)
        refreshColors()

        for name in Self.popupHostNotifications {
            NotificationCenter.default.addObserver(self, selector: #selector(hostWindowStateChanged(_:)), name: name, object: hostWindow)
        }
        if let clipView = enclosingScrollView?.contentView {
            clipView.postsBoundsChangedNotifications = true
            popupScrollClipView = clipView
            NotificationCenter.default.addObserver(self, selector: #selector(hostWindowStateChanged(_:)), name: NSView.boundsDidChangeNotification, object: clipView)
        }
        eventMonitor = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown, .keyDown, .scrollWheel]) { [weak self] event in
            guard let self else { return event }
            return self.handleMonitoredEvent(event)
        }
    }

    private func dismissPopup() {
        if let clipView = popupScrollClipView {
            NotificationCenter.default.removeObserver(self, name: NSView.boundsDidChangeNotification, object: clipView)
            popupScrollClipView = nil
        }
        if let hostWindow = popupHostWindow {
            for name in Self.popupHostNotifications {
                NotificationCenter.default.removeObserver(self, name: name, object: hostWindow)
            }
            popupHostWindow = nil
        }
        if let eventMonitor {
            NSEvent.removeMonitor(eventMonitor)
            self.eventMonitor = nil
        }
        guard let panel = popupPanel else { return }
        popupPanel = nil
        popupCard = nil
        panel.parent?.removeChildWindow(panel)
        panel.orderOut(nil)
        panel.contentView = nil
        panel.close()
        rotateChevron(open: false)
        refreshColors()
    }

    private func pick(_ index: Int) {
        dismissPopup()
        setSelectedIndex(index)
        onSelect?(selectedIndex)
    }

    private func handleMonitoredEvent(_ event: NSEvent) -> NSEvent? {
        guard let panel = popupPanel else { return event }
        if event.type == .scrollWheel {
            dismissPopup()
            return event
        }
        if event.type == .keyDown {
            switch event.keyCode {
            case 53: // Esc
                dismissPopup()
                return nil
            case 125: // Down arrow
                popupCard?.moveHighlight(delta: 1)
                return nil
            case 126: // Up arrow
                popupCard?.moveHighlight(delta: -1)
                return nil
            case 36, 76: // Return / Enter
                if let idx = popupCard?.highlightedIndex {
                    pick(idx)
                }
                return nil
            default:
                return event
            }
        }
        if event.window === panel {
            if let card = popupCard {
                let ptInCard = card.convert(event.locationInWindow, from: nil)
                if card.bounds.contains(ptInCard) { return event }
            }
            dismissPopup()
            return event
        }
        if event.window === window, bounds.contains(convert(event.locationInWindow, from: nil)) {
            dismissPopup()
            return nil
        }
        dismissPopup()
        return event
    }

    @objc private func hostWindowStateChanged(_ notification: Notification) {
        dismissPopup()
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseEntered(with event: NSEvent) {
        isHovered = true
        refreshColors()
    }

    override func mouseExited(with event: NSEvent) {
        isHovered = false
        refreshColors()
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshColors()
    }

    private func refreshColors() {
        let isOpen = popupPanel != nil
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        layer?.backgroundColor = (isHovered && !isOpen ? Theme.hoverSurface : Theme.input).cgColor
        layer?.borderColor = (isOpen ? Theme.accent : Theme.inputBorder).cgColor
        layer?.borderWidth = isOpen ? 1.5 : 1
        chevron.contentTintColor = isOpen ? Theme.accent : .secondaryLabelColor
        if isOpen {
            layer?.shadowColor = Theme.accent.cgColor
            layer?.shadowOpacity = 0.22
            layer?.shadowRadius = 3.5
            layer?.shadowOffset = .zero
        } else {
            layer?.shadowOpacity = 0
        }
    }
}

final class BadgeView: RoundedBoxView {
    init(text: String, color: NSColor = Theme.success, background: NSColor = Theme.successSoft, border: NSColor = Theme.successBorder, icon: LucideIcon? = nil, height: CGFloat = 20) {
        let isLarge = height >= 26
        super.init(radius: isLarge ? 7 : 6, fillColor: background, strokeColor: border, borderWidth: 1)

        let label = makeLabel(text, size: isLarge ? 12.5 : 11, weight: .semibold, color: color)
        let stack = NSStackView()
        stack.orientation = .horizontal
        stack.alignment = .centerY
        stack.spacing = isLarge ? 5 : 4
        stack.translatesAutoresizingMaskIntoConstraints = false
        if let icon {
            stack.addArrangedSubview(makeIconView(icon, size: isLarge ? 12 : 11, color: color))
        }
        stack.addArrangedSubview(label)
        addSubview(stack)
        let hPad: CGFloat = isLarge ? 10 : 7
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: leadingAnchor, constant: hPad),
            stack.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -hPad),
            stack.centerYAnchor.constraint(equalTo: centerYAnchor),
            heightAnchor.constraint(equalToConstant: height)
        ])
    }

    required init?(coder: NSCoder) { fatalError() }

}

final class KeycapView: RoundedBoxView {
    init(_ text: String) {
        super.init(radius: 5, fillColor: Theme.card, strokeColor: Theme.inputBorder, borderWidth: 1)
        let label = makeLabel(text, size: 11.5, weight: .semibold)
        label.alignment = .center
        addSubview(label)
        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 8),
            label.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -8),
            label.centerYAnchor.constraint(equalTo: centerYAnchor),
            heightAnchor.constraint(equalToConstant: 24)
        ])
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        layer?.backgroundColor = Theme.card.cgColor
        layer?.borderColor = Theme.inputBorder.cgColor
    }
}

final class SidebarButton: NSView {
    let tab: SidebarTab
    private let iconView = NSImageView()
    private let label = makeLabel("", size: 13.5, weight: .medium)
    private let indicator = NSView()
    private let badge = makeLabel("", size: 10, weight: .bold, color: Theme.accent)
    private var trackingArea: NSTrackingArea?
    private var isHovered = false
    private(set) var isActive = false
    var onClick: ((SidebarTab) -> Void)?

    init(tab: SidebarTab) {
        self.tab = tab
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 7
        layer?.cornerCurve = .continuous
        heightAnchor.constraint(equalToConstant: 36).isActive = true

        indicator.translatesAutoresizingMaskIntoConstraints = false
        indicator.wantsLayer = true
        indicator.layer?.cornerRadius = 2
        indicator.layer?.backgroundColor = Theme.accent.cgColor
        indicator.isHidden = true
        addSubview(indicator)

        iconView.image = LucideImage.image(tab.iconName, size: 17)
        iconView.contentTintColor = .secondaryLabelColor
        iconView.translatesAutoresizingMaskIntoConstraints = false
        iconView.widthAnchor.constraint(equalToConstant: 17).isActive = true
        iconView.heightAnchor.constraint(equalToConstant: 17).isActive = true
        addSubview(iconView)

        label.stringValue = tab.localizedTitle
        addSubview(label)

        badge.stringValue = ""
        badge.alignment = .center
        badge.wantsLayer = true
        badge.layer?.cornerRadius = 9
        badge.layer?.borderWidth = 1
        badge.layer?.backgroundColor = Theme.card.cgColor
        badge.layer?.borderColor = Theme.accentBorder.cgColor
        badge.translatesAutoresizingMaskIntoConstraints = false
        badge.isHidden = true
        addSubview(badge)

        NSLayoutConstraint.activate([
            indicator.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 2),
            indicator.centerYAnchor.constraint(equalTo: centerYAnchor),
            indicator.widthAnchor.constraint(equalToConstant: 3),
            indicator.heightAnchor.constraint(equalToConstant: 16),
            iconView.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 15),
            iconView.centerYAnchor.constraint(equalTo: centerYAnchor),
            label.leadingAnchor.constraint(equalTo: iconView.trailingAnchor, constant: 10),
            label.centerYAnchor.constraint(equalTo: centerYAnchor),
            label.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -10),
            badge.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -8),
            badge.centerYAnchor.constraint(equalTo: centerYAnchor),
            badge.widthAnchor.constraint(greaterThanOrEqualToConstant: 18),
            badge.heightAnchor.constraint(equalToConstant: 18)
        ])
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
    }

    func setTitle(_ title: String) {
        label.stringValue = title
    }

    func setActive(_ active: Bool) {
        isActive = active
        indicator.isHidden = !active
        label.textColor = active ? .labelColor : .secondaryLabelColor
        label.font = .systemFont(ofSize: 13.5, weight: active ? .semibold : .medium)
        iconView.contentTintColor = active ? .labelColor : .secondaryLabelColor
        refreshColors(animated: true)
    }

    func setBadge(_ count: Int) {
        badge.stringValue = count > 0 ? String(count) : ""
        badge.isHidden = count <= 0
    }

    override func mouseDown(with event: NSEvent) {
        onClick?(tab)
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeInKeyWindow, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseEntered(with event: NSEvent) {
        isHovered = true
        refreshColors(animated: true)
    }

    override func mouseExited(with event: NSEvent) {
        isHovered = false
        refreshColors(animated: true)
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshColors(animated: false)
    }

    private func refreshColors(animated: Bool = false) {
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        CATransaction.begin()
        CATransaction.setDisableActions(!animated)
        CATransaction.setAnimationDuration(0.14)
        layer?.backgroundColor = isActive
            ? Theme.line.cgColor
            : (isHovered ? Theme.subtle.cgColor : NSColor.clear.cgColor)
        CATransaction.commit()
    }
}

final class AppBrandLogoView: NSView {
    private var cachedImage: NSImage?
    private var cachedSize: CGFloat = 0

    override func draw(_ dirtyRect: NSRect) {
        let targetSize = min(bounds.width, bounds.height)
        if cachedImage == nil || abs(cachedSize - targetSize) > 0.5 {
            cachedImage = AppBrandIcon.image(size: targetSize)
            cachedSize = targetSize
        }
        cachedImage?.draw(in: bounds)
    }
}

/// Frameless draggable app icon (Plan B Squircle) that exports SnapFind.app as a file URL for System Settings drag-to-authorize.
final class DraggableAppIconView: NSView, NSDraggingSource {
    private let iconSize: CGFloat
    private lazy var cachedIconImage: NSImage = AppBrandIcon.image(size: iconSize)
    private var dragOrigin: NSPoint?
    private var didStartDrag = false

    override var mouseDownCanMoveWindow: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    init(size: CGFloat = 44) {
        self.iconSize = size
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.backgroundColor = NSColor.clear.cgColor
        layer?.shadowColor = NSColor.black.cgColor
        layer?.shadowOpacity = 0.14
        layer?.shadowPath = CGPath(roundedRect: CGRect(x: 0, y: 0, width: iconSize, height: iconSize), cornerWidth: iconSize * 0.22, cornerHeight: iconSize * 0.22, transform: nil)
        layer?.shadowRadius = 5
        layer?.shadowOffset = CGSize(width: 0, height: -2)
        toolTip = L10n.t("按住鼠标左键拖入「系统设置」权限列表", "Hold left mouse button and drag into System Settings")
        widthAnchor.constraint(equalToConstant: size).isActive = true
        heightAnchor.constraint(equalToConstant: size).isActive = true
    }

    required init?(coder: NSCoder) { fatalError() }

    override func draw(_ dirtyRect: NSRect) {
        cachedIconImage.draw(in: bounds)
    }

    override func resetCursorRects() {
        addCursorRect(bounds, cursor: .openHand)
    }

    override func mouseDown(with event: NSEvent) {
        dragOrigin = convert(event.locationInWindow, from: nil)
        didStartDrag = false
        NSCursor.closedHand.push()
    }

    override func mouseDragged(with event: NSEvent) {
        guard !didStartDrag, let origin = dragOrigin else { return }
        let current = convert(event.locationInWindow, from: nil)
        if hypot(current.x - origin.x, current.y - origin.y) < 3 { return }
        didStartDrag = true
        NSCursor.pop()

        let appURL = Bundle.main.bundleURL
        let item = NSDraggingItem(pasteboardWriter: appURL as NSURL)
        item.setDraggingFrame(bounds, contents: cachedIconImage)
        let session = beginDraggingSession(with: [item], event: event, source: self)
        session.animatesToStartingPositionsOnCancelOrFail = true
    }

    override func mouseUp(with event: NSEvent) {
        if !didStartDrag {
            NSCursor.pop()
        }
        dragOrigin = nil
        didStartDrag = false
    }

    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        .copy
    }
}
