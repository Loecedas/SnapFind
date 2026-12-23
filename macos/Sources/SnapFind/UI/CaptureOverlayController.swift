import Darwin.malloc
import AppKit
import CoreGraphics
import Foundation
import ImageIO
import QuartzCore

struct CaptureOverlayResult {
    let imageURL: URL?
    let stagedForSwitch: Bool
    let openDrawerAfterStage: Bool
    let newStagedURLs: [URL]
    let clearExistingStaged: Bool

    init(
        imageURL: URL?,
        stagedForSwitch: Bool = false,
        openDrawerAfterStage: Bool = false,
        newStagedURLs: [URL] = [],
        clearExistingStaged: Bool = false
    ) {
        self.imageURL = imageURL
        self.stagedForSwitch = stagedForSwitch
        self.openDrawerAfterStage = openDrawerAfterStage
        self.newStagedURLs = newStagedURLs
        self.clearExistingStaged = clearExistingStaged
    }
}

@MainActor
final class CaptureOverlayController {
    static let shared = CaptureOverlayController()

    private var activePanel: CaptureOverlayPanel?
    var isActive: Bool { activePanel != nil }
    private var completionHandler: ((Result<CaptureOverlayResult, Error>) -> Void)?
    private var cursorPushed = false
    private var overrideStagedURLs: [URL]?
    private var deferStagingMutation = false

    private init() {}

    func beginCapture(
        multiRegion: Bool,
        stagedCount: Int = 0,
        existingStagedURLs: [URL]? = nil,
        deferStagingMutation: Bool = false,
        completion: @escaping (Result<CaptureOverlayResult, Error>) -> Void
    ) {
        self.overrideStagedURLs = existingStagedURLs
        self.deferStagingMutation = deferStagingMutation
        dismiss()

        let mouseLocation = NSEvent.mouseLocation
        guard let screen = NSScreen.screens.first(where: { NSMouseInRect(mouseLocation, $0.frame, false) }) ?? NSScreen.main else {
            completion(.failure(makeError(L10n.t("无法获取当前显示器信息", "Unable to detect active display"))))
            return
        }
        guard let screenNumber = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber else {
            completion(.failure(makeError(L10n.t("无法读取显示器编号", "Unable to read display identifier"))))
            return
        }
        let displayID = CGDirectDisplayID(screenNumber.uint32Value)
        let screenFrame = screen.frame

        self.completionHandler = completion

        // Pure vector CALayer/CAShapeLayer overlay: zero full-screen CPU bitmap backing store.
        let panel = CaptureOverlayPanel(
            contentRect: screenFrame,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false,
            screen: screen
        )
        panel.level = .screenSaver
        panel.isOpaque = false
        panel.backgroundColor = NSColor(white: 0, alpha: 0.002)
        panel.hasShadow = false
        panel.ignoresMouseEvents = false
        panel.acceptsMouseMovedEvents = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        panel.hidesOnDeactivate = false

        let effectiveMulti = multiRegion || stagedCount > 0
        let canvas = CaptureOverlayCanvasView(
            frame: NSRect(origin: .zero, size: screenFrame.size),
            multiRegionDefault: effectiveMulti,
            stagedCount: stagedCount
        )
        canvas.onFinish = { [weak self] rects in
            self?.finish(displayID: displayID, viewSize: screenFrame.size, rects: rects, stageOnly: false, openDrawer: false)
        }
        canvas.onStageSwitch = { [weak self] rects, openDrawer in
            self?.finish(displayID: displayID, viewSize: screenFrame.size, rects: rects, stageOnly: true, openDrawer: openDrawer)
        }
        canvas.onCancel = { [weak self] in
            self?.cancel()
        }

        panel.contentView = canvas
        panel.makeFirstResponder(canvas)
        panel.makeKeyAndOrderFront(nil)
        panel.invalidateCursorRects(for: canvas)
        NSCursor.crosshair.push()
        cursorPushed = true
        NSCursor.crosshair.set()
        self.activePanel = panel
    }

    private func finish(displayID: CGDirectDisplayID, viewSize: CGSize, rects: [CGRect], stageOnly: Bool, openDrawer: Bool) {
        let handler = completionHandler
        dismiss()

        let existingStagedURLs = overrideStagedURLs ?? CaptureStagingStore.shared.items.map(\.imageURL)
        let deferMutation = deferStagingMutation
        if rects.isEmpty {
            if !stageOnly && !existingStagedURLs.isEmpty {
                DispatchQueue.global(qos: .userInteractive).async {
                    autoreleasepool {
                        do {
                            let outURL = try CaptureStagingStore.stitch(stagedURLs: existingStagedURLs)
                            DispatchQueue.main.async {
                                if !deferMutation {
                                    CaptureStagingStore.shared.clearAll()
                                }
                                handler?(.success(CaptureOverlayResult(
                                    imageURL: outURL,
                                    stagedForSwitch: false,
                                    clearExistingStaged: true
                                )))
                            }
                        } catch {
                            DispatchQueue.main.async {
                                handler?(.failure(error))
                            }
                        }
                    }
                }
                return
            }
            handler?(.success(CaptureOverlayResult(
                imageURL: nil,
                stagedForSwitch: stageOnly && !existingStagedURLs.isEmpty,
                openDrawerAfterStage: openDrawer
            )))
            return
        }

        let errMessage = L10n.t(
            "截图失败：请在「系统设置 → 隐私与安全性 → 录屏与系统录音」中开启 SnapFind 权限并重启应用。",
            "Capture failed: please grant Screen Recording permission for SnapFind in System Settings and relaunch."
        )

        // Wait one frame (~18ms) so WindowServer removes the overlay before capturing the live display.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.018) {
            DispatchQueue.global(qos: .userInteractive).async {
                autoreleasepool {
                    do {
                        let croppedImages = try Self.captureRects(
                            displayID: displayID,
                            viewSize: viewSize,
                            rects: rects,
                            errMessage: errMessage
                        )

                        guard !croppedImages.isEmpty else {
                            DispatchQueue.main.async {
                                handler?(.success(CaptureOverlayResult(imageURL: nil)))
                            }
                            return
                        }

                        if stageOnly {
                            var newStaged: [StagedCaptureItem] = []
                            newStaged.reserveCapacity(croppedImages.count)
                            for img in croppedImages {
                                newStaged.append(try CaptureStagingStore.makeStagedItem(from: img))
                            }
                            let newURLs = newStaged.map(\.imageURL)
                            DispatchQueue.main.async {
                                if !deferMutation {
                                    CaptureStagingStore.shared.append(newStaged)
                                }
                                handler?(.success(CaptureOverlayResult(
                                    imageURL: nil,
                                    stagedForSwitch: true,
                                    openDrawerAfterStage: openDrawer,
                                    newStagedURLs: newURLs
                                )))
                            }
                            return
                        }

                        let outURL = try CaptureStagingStore.stitch(
                            stagedURLs: existingStagedURLs,
                            extraImages: croppedImages
                        )
                        DispatchQueue.main.async {
                            if !deferMutation && !existingStagedURLs.isEmpty {
                                CaptureStagingStore.shared.clearAll()
                            }
                            handler?(.success(CaptureOverlayResult(
                                imageURL: outURL,
                                stagedForSwitch: false,
                                clearExistingStaged: !existingStagedURLs.isEmpty
                            )))
                        }
                    } catch {
                        DispatchQueue.main.async {
                            handler?(.failure(error))
                        }
                    }
                }
            }
        }
    }

    nonisolated private static func captureRects(
        displayID: CGDirectDisplayID,
        viewSize: CGSize,
        rects: [CGRect],
        errMessage: String
    ) throws -> [CGImage] {
        var croppedImages: [CGImage] = []
        croppedImages.reserveCapacity(rects.count)

        let displayBounds = CGRect(origin: .zero, size: viewSize)
        for rect in rects {
            let r = rect.integral.intersection(displayBounds)
            if r.width >= 2, r.height >= 2, let subImage = CGDisplayCreateImage(displayID, rect: r) {
                croppedImages.append(subImage)
            }
        }

        if croppedImages.isEmpty {
            guard let snapshot = CGDisplayCreateImage(displayID) else {
                throw NSError(domain: "SnapFind.Capture", code: 1, userInfo: [NSLocalizedDescriptionKey: errMessage])
            }
            let scaleX = CGFloat(snapshot.width) / max(1, viewSize.width)
            let scaleY = CGFloat(snapshot.height) / max(1, viewSize.height)

            for rect in rects {
                let pixelRect = CGRect(
                    x: floor(rect.minX * scaleX),
                    y: floor(rect.minY * scaleY),
                    width: max(1, ceil(rect.width * scaleX)),
                    height: max(1, ceil(rect.height * scaleY))
                ).intersection(CGRect(x: 0, y: 0, width: snapshot.width, height: snapshot.height))

                guard pixelRect.width >= 2, pixelRect.height >= 2,
                      let cropped = snapshot.cropping(to: pixelRect) else { continue }
                croppedImages.append(cropped)
            }
        }
        return croppedImages
    }

    private func cancel() {
        let handler = completionHandler
        dismiss()
        handler?(.success(CaptureOverlayResult(imageURL: nil, stagedForSwitch: false)))
    }

    private func dismiss() {
        completionHandler = nil
        if cursorPushed {
            NSCursor.pop()
            cursorPushed = false
        }
        NSCursor.arrow.set()
        if let panel = activePanel {
            activePanel = nil
            panel.orderOut(nil)
            panel.contentView = nil
            panel.close()
            CATransaction.flush()
            malloc_zone_pressure_relief(nil, 0)
        }
    }

    private func makeError(_ message: String) -> NSError {
        NSError(domain: "SnapFind.Capture", code: 1, userInfo: [NSLocalizedDescriptionKey: message])
    }
}

private final class CaptureOverlayPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }
}

/// Pure vector CALayer/CAShapeLayer canvas matching Windows CaptureOverlayWindow.xaml:
/// - #50000000 hollow-out mask via evenOdd CAShapeLayer (zero full-screen CPU bitmap)
/// - Crisp blue crosshair guides
/// - Per-region dark glass pill (#N + up/down/delete Lucide icons)
/// - Draggable theme-adaptive FloatingActionBar with exact Lucide icons & button order
@MainActor
private final class CaptureOverlayCanvasView: NSView {
    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }
    override var acceptsFirstResponder: Bool { true }

    private let multiRegionDefault: Bool
    private let stagedCount: Int
    private var committedRects: [CGRect] = []
    private var undoHistory: [[CGRect]] = []
    private var dragOrigin: CGPoint?
    private var currentRect: CGRect?
    private var trackingArea: NSTrackingArea?

    private var isDraggingToolbar = false
    private var toolbarDragOffset = CGPoint.zero
    private var hasUserPositionedToolbar = false

    // Zero-bitmap 4-slab dim layers (0 KB offscreen buffer for 0-1 rects) + 1x fallback CAShapeLayer for 2+ rects
    private let dimTop = CALayer()
    private let dimBottom = CALayer()
    private let dimLeft = CALayer()
    private let dimRight = CALayer()
    private let dimMaskLayer = CAShapeLayer()
    private let crosshairH = CALayer()
    private let crosshairV = CALayer()
    private let activeSelectionLayer = CALayer()
    private var committedLayers: [CALayer] = []
    private var committedPills: [NSView] = []

    private let topHintPill = NSView()

    private let dimBadge = NSView()
    private let dimLabel = NSTextField(labelWithString: "")

    private let toolbar = NSView()
    private let countBadgeLabel = makeLabel("", size: 11.5, weight: .regular, color: .labelColor)
    private let undoButton = ActionButton(L10n.t("撤销", "Undo"), icon: .undo, style: .secondary, height: 28)
    private let doneButton = ActionButton(L10n.t("开始识别", "Recognize"), icon: .check, style: .prominent, height: 28)
    private let insertButton = ActionButton(L10n.t("调整顺序", "Reorder"), icon: .plus, style: .secondary, height: 28)
    private let switchButton = ActionButton(L10n.t("切换窗口", "Switch window"), icon: .windowSwitch, style: .secondary, height: 28)
    private let cancelButton = ActionButton(L10n.t("取消", "Cancel"), icon: .close, style: .secondary, height: 28)

    var onFinish: (([CGRect]) -> Void)?
    var onStageSwitch: (([CGRect], Bool) -> Void)?
    var onCancel: (() -> Void)?

    init(frame frameRect: NSRect, multiRegionDefault: Bool, stagedCount: Int) {
        self.multiRegionDefault = multiRegionDefault
        self.stagedCount = stagedCount
        super.init(frame: frameRect)
        wantsLayer = true
        layer?.backgroundColor = nil

        setupDimAndCrosshairLayers()
        setupSelectionLayer()
        setupTopHintPill()
        setupDimBadge()
        if multiRegionDefault {
            setupMultiRegionToolbar()
        }
        syncLayers()
    }

    required init?(coder: NSCoder) { fatalError() }

    private func setupDimAndCrosshairLayers() {
        let dimColor = NSColor(white: 0, alpha: 0.31).cgColor
        for slab in [dimTop, dimBottom, dimLeft, dimRight] {
            slab.backgroundColor = dimColor
            layer?.addSublayer(slab)
        }

        dimMaskLayer.frame = bounds
        dimMaskLayer.contentsScale = 1.0
        dimMaskLayer.fillRule = .evenOdd
        dimMaskLayer.fillColor = dimColor
        dimMaskLayer.isHidden = true
        layer?.addSublayer(dimMaskLayer)

        let guideColor = Theme.accent.withAlphaComponent(0.75).cgColor
        crosshairH.backgroundColor = guideColor
        crosshairH.isHidden = true
        layer?.addSublayer(crosshairH)

        crosshairV.backgroundColor = guideColor
        crosshairV.isHidden = true
        layer?.addSublayer(crosshairV)
    }

    private func setupSelectionLayer() {
        activeSelectionLayer.borderWidth = 1.5
        activeSelectionLayer.borderColor = Theme.accent.cgColor
        activeSelectionLayer.backgroundColor = NSColor.clear.cgColor
        activeSelectionLayer.isHidden = true
        layer?.addSublayer(activeSelectionLayer)
    }

    private func setupTopHintPill() {
        let icon = makeIconView(.scan, size: 14, color: .secondaryLabelColor)
        var items: [NSView] = [icon]
        if multiRegionDefault {
            items.append(makeLabel(L10n.t("连续框选", "Multi-select"), size: 12, weight: .medium, color: .labelColor))
            items.append(makeLabel("·", size: 12, weight: .regular, color: .tertiaryLabelColor))
            items.append(makeKeycapBadge("Enter"))
            items.append(makeLabel(L10n.t("识别", "OCR"), size: 12, weight: .regular, color: .secondaryLabelColor))
            items.append(makeKeycapBadge("Tab"))
            items.append(makeLabel(L10n.t("切窗口", "Switch"), size: 12, weight: .regular, color: .secondaryLabelColor))
            items.append(makeKeycapBadge("Esc"))
            items.append(makeLabel(L10n.t("取消", "Cancel"), size: 12, weight: .regular, color: .secondaryLabelColor))
        } else {
            items.append(makeLabel(L10n.t("拖选识别", "Drag to OCR"), size: 12, weight: .medium, color: .labelColor))
            items.append(makeLabel("·", size: 12, weight: .regular, color: .tertiaryLabelColor))
            items.append(makeKeycapBadge("Esc"))
            items.append(makeLabel(L10n.t("取消", "Cancel"), size: 12, weight: .regular, color: .secondaryLabelColor))
        }
        let row = makeHStack(items, spacing: 6, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 6, left: 12, bottom: 6, right: 12))

        topHintPill.wantsLayer = true
        topHintPill.layer?.cornerRadius = 8
        topHintPill.layer?.cornerCurve = .continuous
        topHintPill.layer?.backgroundColor = Theme.card.cgColor
        topHintPill.layer?.borderWidth = 1
        topHintPill.layer?.borderColor = Theme.line.cgColor
        topHintPill.layer?.shadowColor = NSColor.black.cgColor
        topHintPill.layer?.shadowOpacity = 0.11
        topHintPill.layer?.shadowRadius = 8
        topHintPill.layer?.shadowOffset = CGSize(width: 0, height: -2)
        topHintPill.addSubview(row)
        NSLayoutConstraint.activate([
            row.leadingAnchor.constraint(equalTo: topHintPill.leadingAnchor),
            row.trailingAnchor.constraint(equalTo: topHintPill.trailingAnchor),
            row.topAnchor.constraint(equalTo: topHintPill.topAnchor),
            row.bottomAnchor.constraint(equalTo: topHintPill.bottomAnchor)
        ])
        topHintPill.layoutSubtreeIfNeeded()
        let fit = topHintPill.fittingSize
        let w = ceil(fit.width)
        let h = max(32, ceil(fit.height))
        topHintPill.frame = NSRect(x: floor((bounds.width - w) / 2), y: 14, width: w, height: h)
        addSubview(topHintPill)
    }

    private func setupDimBadge() {
        dimBadge.wantsLayer = true
        dimBadge.layer?.cornerRadius = 4
        dimBadge.layer?.cornerCurve = .continuous
        dimBadge.layer?.backgroundColor = Theme.card.cgColor
        dimBadge.layer?.borderWidth = 1
        dimBadge.layer?.borderColor = Theme.line.cgColor
        dimBadge.isHidden = true

        dimLabel.font = .monospacedDigitSystemFont(ofSize: 10.5, weight: .medium)
        dimLabel.textColor = .labelColor
        dimBadge.addSubview(dimLabel)
        addSubview(dimBadge)
    }

    private func setupMultiRegionToolbar() {
        toolbar.wantsLayer = true
        toolbar.layer?.cornerRadius = 8
        toolbar.layer?.cornerCurve = .continuous
        toolbar.layer?.backgroundColor = Theme.card.cgColor
        toolbar.layer?.borderWidth = 1
        toolbar.layer?.borderColor = Theme.line.cgColor
        toolbar.layer?.shadowColor = NSColor.black.cgColor
        toolbar.layer?.shadowOpacity = 0.16
        toolbar.layer?.shadowRadius = 14
        toolbar.layer?.shadowOffset = CGSize(width: 0, height: -3)
        toolbar.isHidden = true

        let gripIcon = makeIconView(.grip, size: 14, color: .secondaryLabelColor)
        gripIcon.translatesAutoresizingMaskIntoConstraints = false
        let gripWrap = NSView()
        gripWrap.translatesAutoresizingMaskIntoConstraints = false
        gripWrap.addSubview(gripIcon)
        gripWrap.toolTip = L10n.t("按住拖动工具条", "Drag toolbar")
        NSLayoutConstraint.activate([
            gripWrap.widthAnchor.constraint(equalToConstant: 16),
            gripWrap.heightAnchor.constraint(equalToConstant: 28),
            gripIcon.centerXAnchor.constraint(equalTo: gripWrap.centerXAnchor),
            gripIcon.centerYAnchor.constraint(equalTo: gripWrap.centerYAnchor)
        ])

        let scanIcon = makeIconView(.scan, size: 14, color: .secondaryLabelColor)
        let badgeRow = makeHStack([scanIcon, countBadgeLabel], spacing: 6, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 0, left: 9, bottom: 0, right: 9))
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

        undoButton.onClick = { [weak self] in self?.performUndo() }
        doneButton.onClick = { [weak self] in self?.submit() }
        insertButton.onClick = { [weak self] in self?.stageAndSwitch(openDrawer: true) }
        switchButton.onClick = { [weak self] in self?.stageAndSwitch(openDrawer: false) }
        cancelButton.onClick = { [weak self] in self?.onCancel?() }

        insertButton.isHidden = (stagedCount == 0)
        switchButton.toolTip = L10n.t("暂存当前选区并切换到其他窗口 (Tab)", "Stage selections and switch window (Tab)")

        let stack = makeHStack(
            [gripWrap, badgeBox, undoButton, doneButton, insertButton, switchButton, cancelButton],
            spacing: 6,
            alignment: .centerY,
            edgeInsets: NSEdgeInsets(top: 6, left: 8, bottom: 6, right: 8)
        )
        toolbar.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: toolbar.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: toolbar.trailingAnchor),
            stack.topAnchor.constraint(equalTo: toolbar.topAnchor),
            stack.bottomAnchor.constraint(equalTo: toolbar.bottomAnchor)
        ])
        addSubview(toolbar)
    }

    override func resetCursorRects() {
        super.resetCursorRects()
        addCursorRect(bounds, cursor: .crosshair)
    }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(
            rect: bounds,
            options: [.mouseMoved, .cursorUpdate, .activeAlways, .inVisibleRect],
            owner: self,
            userInfo: nil
        )
        addTrackingArea(area)
        trackingArea = area
    }

    override func cursorUpdate(with event: NSEvent) {
        NSCursor.crosshair.set()
    }

    override func mouseMoved(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        let overUI = (!toolbar.isHidden && toolbar.frame.contains(pt))
            || committedPills.contains(where: { $0.frame.contains(pt) })
        if overUI {
            NSCursor.arrow.set()
            crosshairH.isHidden = true
            crosshairV.isHidden = true
        } else {
            NSCursor.crosshair.set()
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            crosshairH.isHidden = false
            crosshairV.isHidden = false
            crosshairH.frame = CGRect(x: 0, y: floor(pt.y), width: bounds.width, height: 1)
            crosshairV.frame = CGRect(x: floor(pt.x), y: 0, width: 1, height: bounds.height)
            CATransaction.commit()
        }
    }

    private func pushUndoState() {
        undoHistory.append(committedRects)
        if undoHistory.count > 25 { undoHistory.removeFirst() }
    }

    private func performUndo() {
        if currentRect != nil {
            currentRect = nil
        } else if let prev = undoHistory.popLast() {
            committedRects = prev
        } else if !committedRects.isEmpty {
            committedRects.removeLast()
        }
        rebuildCommittedOverlays()
        updateToolbarState()
        syncLayers()
    }

    private func moveCommitted(at index: Int, delta: Int) {
        let target = index + delta
        guard index >= 0 && index < committedRects.count && target >= 0 && target < committedRects.count else { return }
        pushUndoState()
        committedRects.swapAt(index, target)
        rebuildCommittedOverlays()
        updateToolbarState()
        syncLayers()
    }

    private func deleteCommitted(at index: Int) {
        guard index >= 0 && index < committedRects.count else { return }
        pushUndoState()
        committedRects.remove(at: index)
        rebuildCommittedOverlays()
        updateToolbarState()
        syncLayers()
    }

    private func rebuildCommittedOverlays() {
        committedLayers.forEach { $0.removeFromSuperlayer() }
        committedLayers.removeAll()
        committedPills.forEach { $0.removeFromSuperview() }
        committedPills.removeAll()

        let total = committedRects.count
        for (idx, rect) in committedRects.enumerated() {
            let box = CALayer()
            box.frame = rect
            box.borderWidth = 1.5
            box.borderColor = Theme.accent.cgColor
            box.backgroundColor = NSColor.clear.cgColor
            layer?.insertSublayer(box, below: activeSelectionLayer)
            committedLayers.append(box)

            let displayNum = stagedCount + idx + 1
            let pill = makeRegionPill(displayNum: displayNum, index: idx, total: total)
            let pillW = pill.frame.width
            let pillH = pill.frame.height
            let pillY = rect.minY - pillH - 4 >= 6 ? rect.minY - pillH - 4 : rect.minY + 4
            let pillX = min(max(6, rect.minX), max(6, bounds.width - pillW - 6))
            pill.frame.origin = CGPoint(x: pillX, y: pillY)
            addSubview(pill)
            committedPills.append(pill)
        }
    }

    private func makeRegionPill(displayNum: Int, index: Int, total: Int) -> NSView {
        let numLabel = NSTextField(labelWithString: "#\(displayNum)")
        numLabel.font = .monospacedDigitSystemFont(ofSize: 11, weight: .bold)
        numLabel.textColor = .white
        numLabel.sizeToFit()

        let upBtn = PillIconMiniButton(icon: .arrowUp, isDelete: false)
        upBtn.isEnabled = index > 0
        upBtn.toolTip = L10n.t("上移顺序", "Move up")
        upBtn.onClick = { [weak self] in self?.moveCommitted(at: index, delta: -1) }

        let downBtn = PillIconMiniButton(icon: .arrowDown, isDelete: false)
        downBtn.isEnabled = index + 1 < total
        downBtn.toolTip = L10n.t("下移顺序", "Move down")
        downBtn.onClick = { [weak self] in self?.moveCommitted(at: index, delta: 1) }

        let delBtn = PillIconMiniButton(icon: .close, isDelete: true)
        delBtn.toolTip = L10n.t("删除此选区", "Delete region")
        delBtn.onClick = { [weak self] in self?.deleteCommitted(at: index) }

        let stack = makeHStack([numLabel, upBtn, downBtn, delBtn], spacing: 3, alignment: .centerY, edgeInsets: NSEdgeInsets(top: 2, left: 6, bottom: 2, right: 4))
        let pill = NSView()
        pill.wantsLayer = true
        pill.layer?.cornerRadius = 5
        pill.layer?.cornerCurve = .continuous
        pill.layer?.backgroundColor = NSColor(srgbRed: 0.06, green: 0.09, blue: 0.16, alpha: 0.86).cgColor
        pill.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: pill.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: pill.trailingAnchor),
            stack.topAnchor.constraint(equalTo: pill.topAnchor),
            stack.bottomAnchor.constraint(equalTo: pill.bottomAnchor)
        ])
        pill.layoutSubtreeIfNeeded()
        let fit = pill.fittingSize
        pill.frame = NSRect(x: 0, y: 0, width: ceil(fit.width), height: max(22, ceil(fit.height)))
        return pill
    }

    private func syncLayers() {
        CATransaction.begin()
        CATransaction.setDisableActions(true)

        var holeRects = committedRects
        if let rect = currentRect, rect.width >= 2, rect.height >= 2 {
            holeRects.append(rect)
            activeSelectionLayer.isHidden = false
            activeSelectionLayer.frame = rect

            dimLabel.stringValue = "\(Int(rect.width)) × \(Int(rect.height))"
            dimLabel.sizeToFit()
            let pillW = ceil(dimLabel.frame.width) + 12
            let pillH: CGFloat = 20
            let pillY = rect.minY - pillH - 4 >= 6 ? rect.minY - pillH - 4 : rect.minY + 4
            let pillX = min(max(6, rect.maxX - pillW), max(6, bounds.width - pillW - 6))
            dimBadge.frame = NSRect(x: pillX, y: pillY, width: pillW, height: pillH)
            dimLabel.frame = NSRect(x: 6, y: floor((pillH - dimLabel.frame.height) / 2), width: ceil(dimLabel.frame.width), height: ceil(dimLabel.frame.height))
            dimBadge.isHidden = false
        } else {
            activeSelectionLayer.isHidden = true
            dimBadge.isHidden = true
        }

        let shouldHideHint = (dragOrigin != nil) || !committedRects.isEmpty
        if topHintPill.isHidden != shouldHideHint {
            topHintPill.isHidden = shouldHideHint
        }

        // Fast zero-bitmap path: 4 solid CALayer slabs when 0 or 1 selection rect (0 KB raster backing)
        if holeRects.isEmpty {
            dimMaskLayer.isHidden = true
            dimMaskLayer.path = nil
            dimTop.isHidden = false
            dimTop.frame = bounds
            dimBottom.isHidden = true
            dimLeft.isHidden = true
            dimRight.isHidden = true
        } else if holeRects.count == 1 {
            let r = holeRects[0].intersection(bounds)
            dimMaskLayer.isHidden = true
            dimMaskLayer.path = nil
            dimTop.isHidden = false
            dimBottom.isHidden = false
            dimLeft.isHidden = false
            dimRight.isHidden = false
            dimTop.frame = CGRect(x: 0, y: 0, width: bounds.width, height: max(0, r.minY))
            dimBottom.frame = CGRect(x: 0, y: r.maxY, width: bounds.width, height: max(0, bounds.height - r.maxY))
            dimLeft.frame = CGRect(x: 0, y: r.minY, width: max(0, r.minX), height: max(0, r.height))
            dimRight.frame = CGRect(x: r.maxX, y: r.minY, width: max(0, bounds.width - r.maxX), height: max(0, r.height))
        } else {
            // Multi-region: 1x scale CAShapeLayer (75% less RAM than Retina 2x)
            for slab in [dimTop, dimBottom, dimLeft, dimRight] { slab.isHidden = true }
            let maskPath = CGMutablePath()
            maskPath.addRect(bounds)
            for rect in holeRects { maskPath.addRect(rect) }
            dimMaskLayer.isHidden = false
            dimMaskLayer.path = maskPath
        }

        CATransaction.commit()
    }

    private func updateToolbarState() {
        guard multiRegionDefault else { return }
        let count = committedRects.count
        if count == 0 {
            toolbar.isHidden = true
            return
        }
        countBadgeLabel.stringValue = L10n.t("已选 \(count) 段", "Selected \(count)")
        undoButton.isEnabled = !undoHistory.isEmpty || count > 0
        undoButton.alphaValue = undoButton.isEnabled ? 1.0 : 0.40
        insertButton.isHidden = (stagedCount == 0)
        toolbar.isHidden = false
        if !hasUserPositionedToolbar, let last = committedRects.last {
            positionToolbar(near: last)
        } else {
            toolbar.layoutSubtreeIfNeeded()
            let fit = toolbar.fittingSize
            let w = max(320, ceil(fit.width))
            let h = max(40, ceil(fit.height))
            toolbar.frame.size = CGSize(width: w, height: h)
            toolbar.layer?.shadowPath = CGPath(roundedRect: toolbar.bounds, cornerWidth: 8, cornerHeight: 8, transform: nil)
        }
    }

    private func submit() {
        if committedRects.isEmpty && stagedCount == 0 {
            onCancel?()
            return
        }
        onFinish?(committedRects)
    }

    private func stageAndSwitch(openDrawer: Bool) {
        guard !committedRects.isEmpty || stagedCount > 0 else { return }
        onStageSwitch?(committedRects, openDrawer)
    }

    override func mouseDown(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        if multiRegionDefault && !toolbar.isHidden && toolbar.frame.contains(pt) {
            let hit = hitTest(event.locationInWindow)
            if !(hit is ActionButton) {
                isDraggingToolbar = true
                toolbarDragOffset = CGPoint(x: pt.x - toolbar.frame.minX, y: pt.y - toolbar.frame.minY)
                return
            }
            super.mouseDown(with: event)
            return
        }
        if committedPills.contains(where: { $0.frame.contains(pt) }) {
            super.mouseDown(with: event)
            return
        }
        if !multiRegionDefault {
            committedRects.removeAll()
        }
        dragOrigin = pt
        currentRect = CGRect(origin: pt, size: .zero)
        syncLayers()
    }

    override func mouseDragged(with event: NSEvent) {
        let pt = convert(event.locationInWindow, from: nil)
        if isDraggingToolbar {
            hasUserPositionedToolbar = true
            let nx = min(max(8, pt.x - toolbarDragOffset.x), max(8, bounds.width - toolbar.frame.width - 8))
            let ny = min(max(8, pt.y - toolbarDragOffset.y), max(8, bounds.height - toolbar.frame.height - 8))
            toolbar.frame.origin = CGPoint(x: nx, y: ny)
            return
        }
        guard let origin = dragOrigin else { return }
        let clampedX = max(0, min(bounds.width, pt.x))
        let clampedY = max(0, min(bounds.height, pt.y))
        currentRect = CGRect(
            x: min(origin.x, clampedX),
            y: min(origin.y, clampedY),
            width: abs(clampedX - origin.x),
            height: abs(clampedY - origin.y)
        )
        syncLayers()
    }

    override func mouseUp(with event: NSEvent) {
        if isDraggingToolbar {
            isDraggingToolbar = false
            return
        }
        dragOrigin = nil
        guard let rect = currentRect, rect.width >= 8, rect.height >= 8 else {
            currentRect = nil
            syncLayers()
            return
        }

        if !multiRegionDefault {
            committedRects = [rect]
            currentRect = nil
            submit()
            return
        }

        pushUndoState()
        committedRects.append(rect)
        currentRect = nil
        rebuildCommittedOverlays()
        updateToolbarState()
        syncLayers()
    }

    override func rightMouseDown(with event: NSEvent) {
        onCancel?()
    }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { // Esc
            onCancel?()
            return
        }
        if event.keyCode == 36 || event.keyCode == 76 { // Return / Enter
            submit()
            return
        }
        if event.keyCode == 48 && multiRegionDefault { // Tab -> Switch Window
            stageAndSwitch(openDrawer: false)
            return
        }
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        if flags == .command, event.charactersIgnoringModifiers?.lowercased() == "z" {
            performUndo()
            return
        }
        super.keyDown(with: event)
    }

    private func positionToolbar(near rect: CGRect) {
        toolbar.layoutSubtreeIfNeeded()
        let size = toolbar.fittingSize
        let width = max(320, ceil(size.width))
        let height = max(40, ceil(size.height))
        let x = min(max(12, rect.maxX - width), max(12, bounds.width - width - 12))
        let belowY = rect.maxY + 10
        let y = (belowY + height < bounds.height - 12) ? belowY : max(12, rect.minY - height - 10)
        toolbar.frame = CGRect(x: x, y: y, width: width, height: height)
        toolbar.layer?.shadowPath = CGPath(roundedRect: toolbar.bounds, cornerWidth: 8, cornerHeight: 8, transform: nil)
    }
}

/// 18×18 compact icon button matching Windows `PillMiniButton` / `PillDeleteButton` inside committed region tags.
@MainActor
private final class PillIconMiniButton: NSView {
    var onClick: (() -> Void)?
    var isEnabled: Bool = true {
        didSet { alphaValue = isEnabled ? 1.0 : 0.28 }
    }
    private let isDelete: Bool
    private var hovered = false
    private var tracking: NSTrackingArea?

    init(icon: LucideIcon, isDelete: Bool) {
        self.isDelete = isDelete
        super.init(frame: NSRect(x: 0, y: 0, width: 18, height: 18))
        translatesAutoresizingMaskIntoConstraints = false
        wantsLayer = true
        layer?.cornerRadius = 3
        layer?.backgroundColor = NSColor.clear.cgColor

        let imgView = NSImageView(image: LucideImage.image(icon, size: 11, color: .white, strokeWidth: 2.0))
        imgView.translatesAutoresizingMaskIntoConstraints = false
        addSubview(imgView)
        NSLayoutConstraint.activate([
            widthAnchor.constraint(equalToConstant: 18),
            heightAnchor.constraint(equalToConstant: 18),
            imgView.centerXAnchor.constraint(equalTo: centerXAnchor),
            imgView.centerYAnchor.constraint(equalTo: centerYAnchor)
        ])
    }

    required init?(coder: NSCoder) { fatalError() }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let tracking { removeTrackingArea(tracking) }
        let area = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(area)
        tracking = area
    }

    override func mouseEntered(with event: NSEvent) {
        guard isEnabled else { return }
        hovered = true
        layer?.backgroundColor = isDelete
            ? NSColor(srgbRed: 0.863, green: 0.149, blue: 0.149, alpha: 1.0).cgColor
            : NSColor(white: 1, alpha: 0.22).cgColor
    }

    override func mouseExited(with event: NSEvent) {
        hovered = false
        layer?.backgroundColor = NSColor.clear.cgColor
    }

    override func mouseDown(with event: NSEvent) {
        guard isEnabled else { return }
        onClick?()
    }
}
