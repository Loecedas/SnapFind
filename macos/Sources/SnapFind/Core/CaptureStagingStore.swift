import AppKit
import CoreGraphics
import Foundation
import ImageIO

struct StagedCaptureItem: Identifiable {
    let id: UUID
    let imageURL: URL
    let thumbnail: NSImage
    let pixelWidth: Int
    let pixelHeight: Int
    let capturedAt: Date

    var dimensionText: String {
        "\(pixelWidth) × \(pixelHeight) px"
    }
}

@MainActor
final class CaptureStagingStore {
    static let shared = CaptureStagingStore()

    private(set) var items: [StagedCaptureItem] = [] {
        didSet { onChanged?() }
    }
    private var undoStack: [[StagedCaptureItem]] = []
    private var pendingDeleteURLs: [URL] = []

    var onChanged: (() -> Void)?

    var count: Int { items.count }
    var hasItems: Bool { !items.isEmpty }
    var canUndo: Bool { !undoStack.isEmpty }

    private init() {}

    func append(_ newItems: [StagedCaptureItem]) {
        guard !newItems.isEmpty else { return }
        pushUndoSnapshot()
        items.append(contentsOf: newItems)
    }

    func moveUp(at index: Int) {
        guard index > 0 && index < items.count else { return }
        pushUndoSnapshot()
        items.swapAt(index, index - 1)
    }

    func moveDown(at index: Int) {
        guard index >= 0 && index + 1 < items.count else { return }
        pushUndoSnapshot()
        items.swapAt(index, index + 1)
    }

    func remove(at index: Int) {
        guard index >= 0 && index < items.count else { return }
        pushUndoSnapshot()
        let removed = items.remove(at: index)
        // Keep temp file on disk until session finishes or clears so Undo can restore it cleanly.
        pendingDeleteURLs.append(removed.imageURL)
    }

    func undo() {
        guard let previous = undoStack.popLast() else { return }
        items = previous
    }

    func clearAll() {
        let allURLs = Set(items.map(\.imageURL) + pendingDeleteURLs)
        items.removeAll()
        undoStack.removeAll()
        pendingDeleteURLs.removeAll()
        DispatchQueue.global(qos: .utility).async {
            let fm = FileManager.default
            for url in allURLs {
                try? fm.removeItem(at: url)
            }
        }
    }

    private func pushUndoSnapshot() {
        undoStack.append(items)
        if undoStack.count > 20 {
            undoStack.removeFirst()
        }
    }

    /// Creates a StagedCaptureItem from a CGImage by writing a lightweight temp JPEG on disk
    /// and keeping only a compact thumbnail in memory.
    /// Reconstructs a lightweight StagedCaptureItem from an already-written temp JPEG path (e.g. from --capture-overlay subprocess).
    nonisolated static func makeStagedItem(fromFileURL url: URL) -> StagedCaptureItem? {
        guard let src = CGImageSourceCreateWithURL(url as CFURL, nil),
              let cgImage = CGImageSourceCreateImageAtIndex(src, 0, nil) else {
            return nil
        }
        let thumb = makeThumbnail(from: cgImage, maxWidth: 180, maxHeight: 100)
        return StagedCaptureItem(
            id: UUID(),
            imageURL: url,
            thumbnail: thumb,
            pixelWidth: cgImage.width,
            pixelHeight: cgImage.height,
            capturedAt: Date()
        )
    }

    nonisolated static func makeStagedItem(from cgImage: CGImage) throws -> StagedCaptureItem {
        let outURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("snapfind_stage_\(UUID().uuidString).jpg")
        guard let dest = CGImageDestinationCreateWithURL(outURL as CFURL, "public.jpeg" as CFString, 1, nil) else {
            throw NSError(domain: "SnapFind.Staging", code: 1, userInfo: [NSLocalizedDescriptionKey: "无法创建暂存图片文件"])
        }
        let jpegProps: [CFString: Any] = [kCGImageDestinationLossyCompressionQuality: 0.92]
        CGImageDestinationAddImage(dest, cgImage, jpegProps as CFDictionary)
        guard CGImageDestinationFinalize(dest) else {
            try? FileManager.default.removeItem(at: outURL)
            throw NSError(domain: "SnapFind.Staging", code: 2, userInfo: [NSLocalizedDescriptionKey: "无法写入暂存图片文件"])
        }

        let thumb = makeThumbnail(from: cgImage, maxWidth: 180, maxHeight: 100)
        return StagedCaptureItem(
            id: UUID(),
            imageURL: outURL,
            thumbnail: thumb,
            pixelWidth: cgImage.width,
            pixelHeight: cgImage.height,
            capturedAt: Date()
        )
    }

    nonisolated private static func makeThumbnail(from cgImage: CGImage, maxWidth: CGFloat, maxHeight: CGFloat) -> NSImage {
        let w = CGFloat(cgImage.width)
        let h = CGFloat(cgImage.height)
        guard w > 0, h > 0 else { return NSImage(size: NSSize(width: 60, height: 36)) }
        let scale = min(1.0, min(maxWidth / w, maxHeight / h))
        let tw = max(1, Int(round(w * scale)))
        let th = max(1, Int(round(h * scale)))

        let colorSpace = CGColorSpace(name: CGColorSpace.sRGB)!
        if let ctx = CGContext(
            data: nil,
            width: tw,
            height: th,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ) {
            ctx.interpolationQuality = .medium
            ctx.draw(cgImage, in: CGRect(x: 0, y: 0, width: tw, height: th))
            if let scaled = ctx.makeImage() {
                return NSImage(cgImage: scaled, size: NSSize(width: CGFloat(tw), height: CGFloat(th)))
            }
        }
        return NSImage(cgImage: cgImage, size: NSSize(width: CGFloat(tw), height: CGFloat(th)))
    }

    /// Loads staged JPEG URLs + any additional newly captured CGImages, stitches vertically into one temp JPEG.
    nonisolated static func stitch(stagedURLs: [URL], extraImages: [CGImage] = []) throws -> URL? {
        var allImages: [CGImage] = []
        allImages.reserveCapacity(stagedURLs.count + extraImages.count)

        for url in stagedURLs {
            guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
                  let img = CGImageSourceCreateImageAtIndex(source, 0, nil) else { continue }
            allImages.append(img)
        }
        allImages.append(contentsOf: extraImages)

        guard !allImages.isEmpty else { return nil }

        let finalImage: CGImage
        if allImages.count == 1 {
            finalImage = allImages[0]
        } else {
            finalImage = try stitchVertically(allImages, spacing: 16)
        }

        let outURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("snapfind_\(UUID().uuidString).jpg")
        guard let dest = CGImageDestinationCreateWithURL(outURL as CFURL, "public.jpeg" as CFString, 1, nil) else {
            throw NSError(domain: "SnapFind.Capture", code: 2, userInfo: [NSLocalizedDescriptionKey: "Failed to create JPEG output"])
        }
        let jpegProps: [CFString: Any] = [kCGImageDestinationLossyCompressionQuality: 0.92]
        CGImageDestinationAddImage(dest, finalImage, jpegProps as CFDictionary)
        guard CGImageDestinationFinalize(dest) else {
            try? FileManager.default.removeItem(at: outURL)
            throw NSError(domain: "SnapFind.Capture", code: 3, userInfo: [NSLocalizedDescriptionKey: "Failed to write JPEG output"])
        }
        return outURL
    }

    nonisolated static func stitchVertically(_ images: [CGImage], spacing: Int = 16) throws -> CGImage {
        let maxWidth = images.map(\.width).max() ?? 1
        let totalHeight = images.reduce(0) { $0 + $1.height } + spacing * max(0, images.count - 1)
        let colorSpace = images.first?.colorSpace.flatMap { $0.model == .rgb ? $0 : nil }
            ?? CGColorSpace(name: CGColorSpace.sRGB)!

        guard let ctx = CGContext(
            data: nil,
            width: maxWidth,
            height: totalHeight,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
        ) else {
            throw NSError(domain: "SnapFind.Capture", code: 10, userInfo: [NSLocalizedDescriptionKey: "Failed to create stitch context"])
        }

        ctx.setFillColor(CGColor(red: 1, green: 1, blue: 1, alpha: 1))
        ctx.fill(CGRect(x: 0, y: 0, width: maxWidth, height: totalHeight))
        ctx.interpolationQuality = .none

        var cursorY = CGFloat(totalHeight)
        for img in images {
            let w = CGFloat(img.width)
            let h = CGFloat(img.height)
            cursorY -= h
            let x = floor((CGFloat(maxWidth) - w) / 2)
            ctx.draw(img, in: CGRect(x: x, y: cursorY, width: w, height: h))
            cursorY -= CGFloat(spacing)
        }

        guard let merged = ctx.makeImage() else {
            throw NSError(domain: "SnapFind.Capture", code: 11, userInfo: [NSLocalizedDescriptionKey: "Failed to generate stitched image"])
        }
        return merged
    }
}
