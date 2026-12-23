import AppKit
import Darwin
import Foundation
import ImageIO

struct OCRResult {
    let text: String
    let barcodes: [String]
    let elapsedMs: Int
    let engineLabel: String
}

/// 主进程不链接 Vision 或 ONNX Runtime。识别交给同目录下的 SnapFindOCR 隔离守护子进程（--daemon），
/// 支持默认 Apple Vision 与可选 ONNX Runtime (PP-OCRv6 tiny/small)；
/// 单次识别完成后立即写回结果并调用 _exit(0) 退出，由内核 0ms 彻底回收全部内存。
enum VisionOCREngine {
    static func prewarm() {
        OCRDaemonClient.shared.prewarm()
    }

    static func shutdown() {
        OCRDaemonClient.shared.shutdown()
    }

    static func recognize(
        imageURL: URL,
        detectBarcodes: Bool,
        engine: String = "vision",
        modelDir: String? = nil,
        recModelDir: String? = nil,
        tierLabel: String? = nil
    ) async throws -> OCRResult {
        try await OCRDaemonClient.shared.recognize(
            imageURL: imageURL,
            detectBarcodes: detectBarcodes,
            engine: engine,
            modelDir: modelDir,
            recModelDir: recModelDir,
            tierLabel: tierLabel
        )
    }

    static func recognize(
        cgImage: CGImage,
        detectBarcodes: Bool,
        engine: String = "vision",
        modelDir: String? = nil,
        recModelDir: String? = nil,
        tierLabel: String? = nil
    ) async throws -> OCRResult {
        let tmp: URL = try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos: .userInitiated).async {
                let url = FileManager.default.temporaryDirectory
                    .appendingPathComponent("snapfind_clip_\(UUID().uuidString).jpg")
                guard let dest = CGImageDestinationCreateWithURL(url as CFURL, "public.jpeg" as CFString, 1, nil) else {
                    continuation.resume(throwing: NSError(domain: "SnapFind.OCR", code: 1, userInfo: [NSLocalizedDescriptionKey: "无法编码剪贴板图片"]))
                    return
                }
                let props: [CFString: Any] = [kCGImageDestinationLossyCompressionQuality: 0.92]
                CGImageDestinationAddImage(dest, cgImage, props as CFDictionary)
                guard CGImageDestinationFinalize(dest) else {
                    try? FileManager.default.removeItem(at: url)
                    continuation.resume(throwing: NSError(domain: "SnapFind.OCR", code: 1, userInfo: [NSLocalizedDescriptionKey: "无法写入剪贴板图片"]))
                    return
                }
                continuation.resume(returning: url)
            }
        }
        defer { try? FileManager.default.removeItem(at: tmp) }
        return try await OCRDaemonClient.shared.recognize(
            imageURL: tmp,
            detectBarcodes: detectBarcodes,
            engine: engine,
            modelDir: modelDir,
            recModelDir: recModelDir,
            tierLabel: tierLabel
        )
    }
}

private final class OCRDaemonClient: @unchecked Sendable {
    static let shared = OCRDaemonClient()

    private let queue = DispatchQueue(label: "com.snapfind.ocr.daemon", qos: .userInteractive)
    private var process: Process?
    private var stdinPipe: Pipe?
    private var stdoutPipe: Pipe?
    private var readBuffer = Data()

    private init() {
        signal(SIGPIPE, SIG_IGN)}

    func prewarm() {
        queue.async { [weak self] in
            try? self?.ensureRunning()
        }
    }

    func shutdown() {
        queue.sync {
            tearDown()
        }
    }

    func recognize(
        imageURL: URL,
        detectBarcodes: Bool,
        engine: String,
        modelDir: String?,
        recModelDir: String?,
        tierLabel: String?
    ) async throws -> OCRResult {
        try await withCheckedThrowingContinuation { continuation in
            queue.async { [weak self] in
                guard let self else {
                    continuation.resume(throwing: NSError(domain: "SnapFind.OCR", code: -1, userInfo: [NSLocalizedDescriptionKey: "OCR 服务不可用"]))
                    return
                }
                do {
                    let result = try self.performRequestWithRetry(
                        imageURL: imageURL,
                        detectBarcodes: detectBarcodes,
                        engine: engine,
                        modelDir: modelDir,
                        recModelDir: recModelDir,
                        tierLabel: tierLabel
                    )
                    continuation.resume(returning: result)
                } catch {
                    continuation.resume(throwing: error)
                }
            }
        }
    }

    private func helperURL() -> URL? {
        guard let exe = Bundle.main.executableURL else { return nil }
        let candidate = exe.deletingLastPathComponent().appendingPathComponent("SnapFindOCR")
        return FileManager.default.isExecutableFile(atPath: candidate.path) ? candidate : nil
    }

    private func ensureRunning() throws {
        if let proc = process, proc.isRunning, stdinPipe != nil, stdoutPipe != nil {
            return
        }
        tearDown()
        guard let helper = helperURL() else {
            throw NSError(domain: "SnapFind.OCR", code: 2, userInfo: [NSLocalizedDescriptionKey: "缺少 OCR 子进程 SnapFindOCR，请重新构建应用"])
        }
        let proc = Process()
        proc.executableURL = helper
        proc.arguments = ["--daemon", "--no-prewarm"]
        let inPipe = Pipe()
        let outPipe = Pipe()
        proc.standardInput = inPipe
        proc.standardOutput = outPipe
        proc.standardError = FileHandle.nullDevice
        proc.terminationHandler = { [weak self] terminated in
            self?.queue.async {
                guard let self, self.process === terminated else { return }
                self.process = nil
                self.stdinPipe = nil
                self.stdoutPipe = nil
                self.readBuffer.removeAll(keepingCapacity: false)
            }
        }
        try proc.run()
        self.process = proc
        self.stdinPipe = inPipe
        self.stdoutPipe = outPipe
        self.readBuffer.removeAll(keepingCapacity: false)
    }

    private func tearDown() {
        let proc = process
        let inPipe = stdinPipe
        let outPipe = stdoutPipe
        process = nil
        stdinPipe = nil
        stdoutPipe = nil
        readBuffer.removeAll(keepingCapacity: false)

        try? inPipe?.fileHandleForWriting.close()
        try? outPipe?.fileHandleForReading.close()

        if let proc, proc.isRunning {
            let pid = proc.processIdentifier
            proc.terminate()
            DispatchQueue.global(qos: .utility).asyncAfter(deadline: .now() + 0.05) {
                if proc.isRunning {
                    kill(pid, SIGKILL)
                }
            }
        }
    }

    private func performRequestWithRetry(
        imageURL: URL,
        detectBarcodes: Bool,
        engine: String,
        modelDir: String?,
        recModelDir: String?,
        tierLabel: String?
    ) throws -> OCRResult {
        do {
            return try sendOnce(
                imageURL: imageURL,
                detectBarcodes: detectBarcodes,
                engine: engine,
                modelDir: modelDir,
                recModelDir: recModelDir,
                tierLabel: tierLabel
            )
        } catch let err as NSError {
            tearDown()
            // Only retry when the pipe closed unexpectedly (code 4); never re-run model errors twice.
            guard err.domain == "SnapFind.OCR", err.code == 4 else { throw err }
            return try sendOnce(
                imageURL: imageURL,
                detectBarcodes: detectBarcodes,
                engine: engine,
                modelDir: modelDir,
                recModelDir: recModelDir,
                tierLabel: tierLabel
            )
        }
    }

    private func sendOnce(
        imageURL: URL,
        detectBarcodes: Bool,
        engine: String,
        modelDir: String?,
        recModelDir: String?,
        tierLabel: String?
    ) throws -> OCRResult {
        try ensureRunning()
        guard let inHandle = stdinPipe?.fileHandleForWriting,
              let outHandle = stdoutPipe?.fileHandleForReading else {
            throw NSError(domain: "SnapFind.OCR", code: 3, userInfo: [NSLocalizedDescriptionKey: "OCR 管道未就绪"])
        }

        let payload = DaemonRequest(
            input: imageURL.path,
            maxEdge: 1600,
            detectBarcodes: detectBarcodes,
            engine: engine,
            modelDir: modelDir,
            recModelDir: recModelDir,
            tierLabel: tierLabel
        )
        var encoded = try JSONEncoder().encode(payload)
        encoded.append(0x0A) // newline
        try inHandle.write(contentsOf: encoded)

        guard let lineData = readLineData(from: outHandle) else {
            tearDown()
            throw NSError(domain: "SnapFind.OCR", code: 4, userInfo: [NSLocalizedDescriptionKey: "OCR 子进程已关闭"])
        }
        // Close pipes and reap child immediately once response is read.
        tearDown()
        let decoded = try JSONDecoder().decode(HelperResult.self, from: lineData)
        if let err = decoded.error, !err.isEmpty {
            throw NSError(domain: "SnapFind.OCR", code: 5, userInfo: [NSLocalizedDescriptionKey: err])
        }
        return OCRResult(
            text: decoded.text,
            barcodes: decoded.barcodes,
            elapsedMs: decoded.elapsedMs,
            engineLabel: decoded.engineLabel
        )
    }

    private func readLineData(from handle: FileHandle) -> Data? {
        while true {
            if let nlIndex = readBuffer.firstIndex(of: 0x0A) {
                let line = readBuffer.subdata(in: readBuffer.startIndex..<nlIndex)
                let nextIndex = readBuffer.index(after: nlIndex)
                readBuffer.removeSubrange(readBuffer.startIndex..<nextIndex)
                return line
            }
            let chunk = handle.availableData
            if chunk.isEmpty {
                return nil
            }
            readBuffer.append(chunk)
        }
    }

    private struct DaemonRequest: Encodable {
        let input: String
        let maxEdge: Int
        let detectBarcodes: Bool
        let engine: String
        let modelDir: String?
        let recModelDir: String?
        let tierLabel: String?
    }

    private struct HelperResult: Decodable {
        let text: String
        let barcodes: [String]
        let elapsedMs: Int
        let engineLabel: String
        let error: String?
    }
}
