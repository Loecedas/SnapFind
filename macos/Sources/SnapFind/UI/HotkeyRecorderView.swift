import AppKit
import QuartzCore

@MainActor
final class HotKeyRecorderController {
    static let shared = HotKeyRecorderController()

    private var monitor: Any?

    private init() {}

    func toggle(id: String, state: AppState, onRecorded: @escaping (HotKeyBinding) -> Void, onStop: @escaping () -> Void) {
        if state.recordingHotKeyID == id {
            stop(state: state)
            onStop()
            return
        }
        stop(state: state)
        state.recordingHotKeyID = id
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if event.keyCode == 53 {
                Task { @MainActor in
                    HotKeyRecorderController.shared.stop(state: state)
                    onStop()
                }
                return nil
            }
            if event.keyCode == 51 || event.keyCode == 117 {
                Task { @MainActor in
                    onRecorded(.empty)
                    HotKeyRecorderController.shared.stop(state: state)
                    onStop()
                }
                return nil
            }
            if let recorded = HotKeyBinding.from(event: event) {
                Task { @MainActor in
                    onRecorded(recorded)
                    HotKeyRecorderController.shared.stop(state: state)
                    onStop()
                }
                return nil
            }
            return nil
        }
    }

    func stop(state: AppState) {
        state.recordingHotKeyID = nil
        if let monitor {
            NSEvent.removeMonitor(monitor)
            self.monitor = nil
        }
    }
}

/// Centered keycap shortcut recorder (no extra close button; click toggles recording/cancel).
final class HotKeyRecorderButton: NSControl {
    let id: String
    private let state: AppState
    private let contentStack = NSStackView()
    private let pulseDot = NSView()
    private let recordingLabel = makeLabel("", size: 12, weight: .semibold, color: Theme.accent)
    private let emptyLabel = makeLabel("", size: 12, weight: .regular, color: .tertiaryLabelColor)
    private var trackingArea: NSTrackingArea?
    private var isHovered = false

    var binding: HotKeyBinding {
        didSet { refresh() }
    }
    var onRecord: ((HotKeyBinding) -> Void)?
    var onReset: (() -> Void)?

    init(id: String, state: AppState, binding: HotKeyBinding) {
        self.id = id
        self.state = state
        self.binding = binding
        super.init(frame: .zero)
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 6
        layer?.cornerCurve = .continuous
        layer?.borderWidth = 1
        widthAnchor.constraint(equalToConstant: 200).isActive = true
        heightAnchor.constraint(equalToConstant: 34).isActive = true

        contentStack.orientation = .horizontal
        contentStack.alignment = .centerY
        contentStack.spacing = 5
        contentStack.translatesAutoresizingMaskIntoConstraints = false
        addSubview(contentStack)

        pulseDot.translatesAutoresizingMaskIntoConstraints = false
        pulseDot.wantsLayer = true
        pulseDot.layer?.cornerRadius = 3.5
        pulseDot.layer?.backgroundColor = Theme.accent.cgColor
        pulseDot.widthAnchor.constraint(equalToConstant: 7).isActive = true
        pulseDot.heightAnchor.constraint(equalToConstant: 7).isActive = true

        NSLayoutConstraint.activate([
            contentStack.centerXAnchor.constraint(equalTo: centerXAnchor),
            contentStack.centerYAnchor.constraint(equalTo: centerYAnchor),
            contentStack.leadingAnchor.constraint(greaterThanOrEqualTo: leadingAnchor, constant: 8),
            contentStack.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -8)
        ])
        refresh()
    }

    required init?(coder: NSCoder) { fatalError() }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
    }

    override func mouseDown(with event: NSEvent) {
        HotKeyRecorderController.shared.toggle(
            id: id,
            state: state,
            onRecorded: { [weak self] next in
                guard let self else { return }
                self.binding = next
                self.onRecord?(next)
                self.refresh()
            },
            onStop: { [weak self] in
                self?.refresh()
            }
        )
        refresh()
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

    private func refresh() {
        for view in contentStack.arrangedSubviews {
            contentStack.removeArrangedSubview(view)
            view.removeFromSuperview()
        }
        pulseDot.layer?.removeAllAnimations()

        let recording = state.recordingHotKeyID == id
        if recording {
            recordingLabel.stringValue = L10n.t("请按下组合键…", "Press shortcut…")
            contentStack.addArrangedSubview(pulseDot)
            contentStack.addArrangedSubview(recordingLabel)

            let pulse = CABasicAnimation(keyPath: "opacity")
            pulse.fromValue = 1.0
            pulse.toValue = 0.25
            pulse.duration = 0.65
            pulse.autoreverses = true
            pulse.repeatCount = .infinity
            pulseDot.layer?.add(pulse, forKey: "pulse")
        } else {
            let tokens = binding.keyTokens
            if tokens.isEmpty {
                emptyLabel.stringValue = L10n.t("未设置", "Not Set")
                contentStack.addArrangedSubview(emptyLabel)
            } else {
                for token in tokens {
                    contentStack.addArrangedSubview(KeycapView(token))
                }
            }
        }
        refreshColors()
    }

    private func refreshColors() {
        let recording = state.recordingHotKeyID == id
        layer?.contentsScale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2.0
        layer?.backgroundColor = (recording ? Theme.accentSoft : (isHovered ? Theme.subtle : Theme.input)).cgColor
        layer?.borderColor = (recording ? Theme.accent : Theme.inputBorder).cgColor
        layer?.borderWidth = recording ? 1.5 : 1
    }
}
