import Darwin.malloc
import AppKit

private final class ToastPillView: NSView {
    private let surface = NSView()
    private let onClose: () -> Void

    init(message: String, isError: Bool, onClose: @escaping () -> Void) {
        self.onClose = onClose
        super.init(frame: .zero)
        wantsLayer = true
        layer?.masksToBounds = false

        surface.translatesAutoresizingMaskIntoConstraints = false
        surface.wantsLayer = true
        surface.layer?.cornerRadius = 18
        surface.layer?.cornerCurve = .continuous
        surface.layer?.masksToBounds = true
        surface.layer?.borderWidth = 0.75
        addSubview(surface)

        let iconColor = isError ? Theme.warning : Theme.success
        let iconView = makeIconView(isError ? .warning : .check, size: 15, color: iconColor)
        let label = makeLabel(message, size: 12.5, weight: .medium, color: .labelColor)
        label.lineBreakMode = .byTruncatingTail
        label.maximumNumberOfLines = 1

        let row = makeHStack([iconView, label], spacing: 8, alignment: .centerY)
        surface.addSubview(row)

        NSLayoutConstraint.activate([
            surface.leadingAnchor.constraint(equalTo: leadingAnchor),
            surface.trailingAnchor.constraint(equalTo: trailingAnchor),
            surface.topAnchor.constraint(equalTo: topAnchor),
            surface.bottomAnchor.constraint(equalTo: bottomAnchor),

            row.leadingAnchor.constraint(equalTo: surface.leadingAnchor, constant: 14),
            row.trailingAnchor.constraint(equalTo: surface.trailingAnchor, constant: -16),
            row.centerYAnchor.constraint(equalTo: surface.centerYAnchor)
        ])

        refreshAppearance()
    }

    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        updateShadowPath()
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        refreshAppearance()
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        onClose()
    }

    private func updateShadowPath() {
        layer?.shadowPath = CGPath(roundedRect: bounds, cornerWidth: 18, cornerHeight: 18, transform: nil)
    }

    private func refreshAppearance() {
        effectiveAppearance.performAsCurrentDrawingAppearance {
            let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            surface.layer?.backgroundColor = (dark ? NSColor(white: 0.14, alpha: 0.94) : NSColor(white: 0.99, alpha: 0.96)).cgColor
            surface.layer?.borderColor = (dark ? NSColor(white: 1, alpha: 0.16) : NSColor(white: 0, alpha: 0.10)).cgColor
            layer?.shadowColor = NSColor.black.cgColor
            layer?.shadowOpacity = dark ? 0.38 : 0.14
            layer?.shadowRadius = 10
            layer?.shadowOffset = NSSize(width: 0, height: -4)
            updateShadowPath()
        }
    }
}

@MainActor
final class DesktopToastController {
    static let shared = DesktopToastController()

    private var panel: NSPanel?
    var isVisible: Bool { panel?.isVisible == true }
    private var dismissWorkItem: DispatchWorkItem?

    private init() {}

    func show(title: String, message: String, isError: Bool = false, duration: TimeInterval = 2.4) {
        dismissImmediately()

        let cleanedMsg = message.trimmingCharacters(in: .whitespacesAndNewlines)
        let cleanedTitle = title.trimmingCharacters(in: .whitespacesAndNewlines)
        let displayText = cleanedMsg.isEmpty ? cleanedTitle : cleanedMsg

        let font = NSFont.systemFont(ofSize: 12.5, weight: .medium)
        let textWidth = ceil((displayText as NSString).size(withAttributes: [.font: font]).width)
        let pillWidth = min(max(textWidth + 56, 152), 460)
        let pillHeight: CGFloat = 36
        let shadowPad: CGFloat = 18

        let mouse = NSEvent.mouseLocation
        let activeScreen = NSScreen.screens.first(where: { $0.frame.contains(mouse) }) ?? NSScreen.main
        let visible = activeScreen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1280, height: 800)

        let targetX = round(visible.midX - pillWidth / 2) - shadowPad
        let targetY = round(visible.maxY - pillHeight - 14) - shadowPad
        let panelSize = NSSize(width: pillWidth + shadowPad * 2, height: pillHeight + shadowPad * 2)
        let startOrigin = NSPoint(x: targetX, y: targetY + 10)
        let targetFrame = NSRect(origin: NSPoint(x: targetX, y: targetY), size: panelSize)

        let panel = NSPanel(
            contentRect: NSRect(origin: startOrigin, size: panelSize),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .statusBar
        panel.alphaValue = 0
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]

        let host = NSView(frame: NSRect(origin: .zero, size: panelSize))
        host.wantsLayer = true
        host.layer?.masksToBounds = false

        let pill = ToastPillView(message: displayText, isError: isError) { [weak self] in
            self?.dismiss()
        }
        pill.frame = NSRect(x: shadowPad, y: shadowPad, width: pillWidth, height: pillHeight)
        host.addSubview(pill)

        panel.contentView = host
        panel.orderFrontRegardless()
        self.panel = panel

        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = 0.20
            ctx.timingFunction = CAMediaTimingFunction(name: .easeOut)
            panel.animator().alphaValue = 1
            panel.animator().setFrame(targetFrame, display: true)
        }

        let work = DispatchWorkItem { [weak self] in self?.dismiss() }
        dismissWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + duration, execute: work)
    }

    func dismiss() {
        dismissWorkItem?.cancel()
        dismissWorkItem = nil
        guard let current = panel else { return }
        panel = nil
        NSAnimationContext.runAnimationGroup({ ctx in
            ctx.duration = 0.16
            ctx.timingFunction = CAMediaTimingFunction(name: .easeIn)
            current.animator().alphaValue = 0
        }, completionHandler: {
            Task { @MainActor in
                current.orderOut(nil)
                current.contentView = nil
                current.close()
                malloc_zone_pressure_relief(nil, 0)
            }
        })
    }

    private func dismissImmediately() {
        dismissWorkItem?.cancel()
        dismissWorkItem = nil
        if let current = panel {
            panel = nil
            current.orderOut(nil)
            current.contentView = nil
            current.close()
            malloc_zone_pressure_relief(nil, 0)
        }
    }
}
