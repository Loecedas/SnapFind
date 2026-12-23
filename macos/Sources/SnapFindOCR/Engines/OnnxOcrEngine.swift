import CoreGraphics
import Darwin.malloc
import Foundation

final class OnnxOcrEngine: OcrEngineProtocol {
    let engineLabel: String
    private let modelDir: URL
    private let recModelDir: URL?
    private let threads: Int
    private var dictionary: [String] = []
    private var loadedCacheKey: String?
    private let lock = NSLock()

    #if SNAPFIND_HAS_ONNX
    private var detSession: OpaquePointer?
    private var recSession: OpaquePointer?
    #endif

    init(modelDir: URL, recModelDir: URL? = nil, tierLabel: String = "PP-OCRv6", threads: Int = 4) {
        self.modelDir = modelDir
        self.recModelDir = recModelDir
        self.engineLabel = "ONNX · \(tierLabel)"
        self.threads = threads
    }

    deinit {
        unload()
    }

    func recognize(_ image: CGImage) throws -> [OcrTextBlock] {
        #if SNAPFIND_HAS_ONNX
        lock.lock()
        defer { lock.unlock() }

        try ensureSessionsLoaded()

        guard let detSess = detSession, let recSess = recSession else {
            throw NSError(domain: "SnapFind.ONNX", code: 2, userInfo: [NSLocalizedDescriptionKey: "ONNX 模型会话未就绪"])
        }

        var blocks: [OcrTextBlock] = []
        try autoreleasepool {
            guard let detInput = ImagePreprocess.prepareDetTensor(image, maxEdge: 960) else {
                throw NSError(domain: "SnapFind.ONNX", code: 3, userInfo: [NSLocalizedDescriptionKey: "无法预处理输入图像"])
            }

            let detOut = try runFloatTensor(
                session: detSess,
                input: detInput.data,
                dims: [1, 3, Int64(detInput.height), Int64(detInput.width)]
            )
            let outH = detOut.dims.count >= 4 ? Int(detOut.dims[2]) : detInput.height
            let outW = detOut.dims.count >= 4 ? Int(detOut.dims[3]) : detInput.width

            let detected = DbPostProcess.extractBoxes(
                probMap: detOut.values,
                width: outW,
                height: outH,
                scaleX: detInput.scaleX,
                scaleY: detInput.scaleY,
                origWidth: image.width,
                origHeight: image.height,
                thresh: 0.3,
                boxThresh: 0.5,
                unclipRatio: 1.6
            )

            guard !detected.isEmpty else { return }

            var crops: [(index: Int, image: CGImage)] = []
            crops.reserveCapacity(detected.count)
            for (i, box) in detected.enumerated() {
                if let crop = ImagePreprocess.cropLine(image, quad: box.quad) {
                    crops.append((index: i, image: crop))
                }
            }

            let batches = ImagePreprocess.prepareRecBatches(crops, targetHeight: 48, batchSize: 3)
            var decodedByIndex = [Int: (String, Float)]()

            for batch in batches {
                try autoreleasepool {
                    try withFloatTensor(
                        session: recSess,
                        input: batch.data,
                        dims: [Int64(batch.batchSize), 3, Int64(batch.height), Int64(batch.width)]
                    ) { logits, dims in
                        guard dims.count >= 3 else { return }
                        let bCount = Int(dims[0])
                        let timeSteps = Int(dims[1])
                        let numClasses = Int(dims[2])
                        let sampleStride = timeSteps * numClasses

                        for b in 0..<min(bCount, batch.originalIndices.count) {
                            let base = b * sampleStride
                            let (text, score) = decodeCTC(logits: logits, baseOffset: base, timeSteps: timeSteps, numClasses: numClasses)
                            if !text.isEmpty {
                                decodedByIndex[batch.originalIndices[b]] = (text, score)
                            }
                        }
                    }
                }
            }

            for (i, box) in detected.enumerated() {
                guard let (text, recScore) = decodedByIndex[i] else { continue }
                let quad = box.quad.map { [Double($0.x), Double($0.y)] }
                blocks.append(OcrTextBlock(text: text, score: recScore, quad: quad))
            }
        }
        return blocks
        #else
        throw NSError(
            domain: "SnapFind.ONNX",
            code: 1,
            userInfo: [NSLocalizedDescriptionKey: "当前构建未启用 ONNX Runtime 桥接，请重新运行 bash scripts/build-app.sh 打包，或在设置中按需下载运行库 / 切换回 Apple Vision。"]
        )
        #endif
    }

    func unload() {
        lock.lock()
        #if SNAPFIND_HAS_ONNX
        if let d = detSession {
            snap_ort_release_session(d)
            detSession = nil
        }
        if let r = recSession {
            snap_ort_release_session(r)
            recSession = nil
        }
        #endif
        dictionary.removeAll(keepingCapacity: false)
        loadedCacheKey = nil
        lock.unlock()
        malloc_zone_pressure_relief(nil, 0)
    }

    #if SNAPFIND_HAS_ONNX


    private func ensureSessionsLoaded() throws {
        let cacheKey = "\(modelDir.path)|\(recModelDir?.path ?? "")"
        if detSession != nil, recSession != nil, loadedCacheKey == cacheKey {
            return
        }
        if let d = detSession { snap_ort_release_session(d); detSession = nil }
        if let r = recSession { snap_ort_release_session(r); recSession = nil }

        let fm = FileManager.default
        let detItems = (try? fm.contentsOfDirectory(at: modelDir, includingPropertiesForKeys: nil)) ?? []
        let recSourceDir = recModelDir ?? modelDir
        let recItems = (recSourceDir.path == modelDir.path)
            ? detItems
            : ((try? fm.contentsOfDirectory(at: recSourceDir, includingPropertiesForKeys: nil)) ?? [])

        guard let detURL = detItems.first(where: { $0.pathExtension == "onnx" && $0.lastPathComponent.lowercased().contains("det") }),
              let recURL = recItems.first(where: { $0.pathExtension == "onnx" && $0.lastPathComponent.lowercased().contains("rec") }) else {
            throw NSError(domain: "SnapFind.ONNX", code: 4, userInfo: [NSLocalizedDescriptionKey: "未在模型目录找到 det/rec ONNX 文件，请先在控制中心下载对应模型"])
        }

        var errBuf = [CChar](repeating: 0, count: 512)
        guard let det = snap_ort_create_session(detURL.path, Int32(threads), &errBuf, errBuf.count) else {
            let msg = String(cString: errBuf)
            throw NSError(domain: "SnapFind.ONNX", code: 5, userInfo: [NSLocalizedDescriptionKey: "加载 Det 模型失败：\(msg)"])
        }
        guard let rec = snap_ort_create_session(recURL.path, Int32(threads), &errBuf, errBuf.count) else {
            snap_ort_release_session(det)
            let msg = String(cString: errBuf)
            throw NSError(domain: "SnapFind.ONNX", code: 6, userInfo: [NSLocalizedDescriptionKey: "加载 Rec 模型失败：\(msg)"])
        }

        detSession = det
        recSession = rec
        loadedCacheKey = cacheKey
        dictionary = loadDictionary(recSession: rec, items: recItems)
    }

    private func loadDictionary(recSession: OpaquePointer, items: [URL]) -> [String] {
        if let rawPtr = snap_ort_get_metadata(recSession, "character") {
            let metaText = String(cString: rawPtr)
            snap_ort_free_string(rawPtr)
            let lines = metaText.components(separatedBy: .newlines).filter { !$0.isEmpty }
            if !lines.isEmpty {
                return ["blank"] + lines + [" "]
            }
        }
        if let dictURL = items.first(where: { $0.pathExtension == "txt" && $0.lastPathComponent.lowercased().contains("dict") }),
           let content = try? String(contentsOf: dictURL, encoding: .utf8) {
            let lines = content.components(separatedBy: .newlines).filter { !$0.isEmpty }
            if !lines.isEmpty {
                return ["blank"] + lines + [" "]
            }
        }
        return ["blank"]
    }

    private func withFloatTensor<T>(
        session: OpaquePointer,
        input: [Float],
        dims: [Int64],
        body: (UnsafeBufferPointer<Float>, [Int64]) throws -> T
    ) throws -> T {
        var outPtr: UnsafeMutablePointer<Float>?
        var outCount: Int = 0
        var outDims = [Int64](repeating: 0, count: 8)
        var outRank: Int = 0
        var errBuf = [CChar](repeating: 0, count: 512)

        let rc = input.withUnsafeBufferPointer { inBuf in
            dims.withUnsafeBufferPointer { dimBuf in
                snap_ort_run_float(
                    session,
                    inBuf.baseAddress,
                    dimBuf.baseAddress,
                    dimBuf.count,
                    &outPtr,
                    &outCount,
                    &outDims,
                    &outRank,
                    &errBuf,
                    errBuf.count
                )
            }
        }
        guard rc == 0, let ptr = outPtr else {
            let msg = String(cString: errBuf)
            throw NSError(domain: "SnapFind.ONNX", code: 7, userInfo: [NSLocalizedDescriptionKey: "ONNX 推理失败：\(msg)"])
        }
        defer { snap_ort_free_floats(ptr) }
        return try body(UnsafeBufferPointer(start: ptr, count: outCount), Array(outDims.prefix(outRank)))
    }

    private func runFloatTensor(session: OpaquePointer, input: [Float], dims: [Int64]) throws -> (values: [Float], dims: [Int64]) {
        try withFloatTensor(session: session, input: input, dims: dims) { buffer, outDims in
            (Array(buffer), outDims)
        }
    }

    private func decodeCTC(logits: UnsafeBufferPointer<Float>, baseOffset: Int, timeSteps: Int, numClasses: Int) -> (String, Float) {
        guard baseOffset >= 0, baseOffset + timeSteps * numClasses <= logits.count else {
            return ("", 0)
        }
        var chars: [String] = []
        chars.reserveCapacity(timeSteps)
        var lastIdx = 0
        var scoreSum: Float = 0
        var scoreCount = 0

        for t in 0..<timeSteps {
            let rowStart = baseOffset + t * numClasses
            var bestIdx = 0
            var bestVal: Float = -Float.greatestFiniteMagnitude
            for c in 0..<numClasses {
                let v = logits[rowStart + c]
                if v > bestVal {
                    bestVal = v
                    bestIdx = c
                }
            }
            if bestIdx != 0 && bestIdx != lastIdx {
                if bestIdx < dictionary.count {
                    chars.append(dictionary[bestIdx])
                    scoreSum += bestVal
                    scoreCount += 1
                }
            }
            lastIdx = bestIdx
        }
        let text = chars.joined().trimmingCharacters(in: .whitespacesAndNewlines)
        let avgScore = scoreCount > 0 ? scoreSum / Float(scoreCount) : 0
        return (text, avgScore)
    }
    #endif
}
