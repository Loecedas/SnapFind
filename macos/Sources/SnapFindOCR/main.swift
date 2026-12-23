import CoreGraphics
import Darwin
import Foundation
import ImageIO

struct HelperRequest: Decodable {
    let input: String
    let maxEdge: Int?
    let detectBarcodes: Bool?
    let engine: String?       // "vision" (default) | "onnx"
    let modelDir: String?     // directory containing PP-OCRv6 det/rec/dict files
    let recModelDir: String?  // optional extra language pack dir overriding rec + dict
    let tierLabel: String?    // e.g. "PP-OCRv6 tiny" | "PP-OCRv6 small"
}

struct HelperOutput: Encodable {
    let text: String
    let barcodes: [String]
    let blocks: [OcrTextBlock]
    let elapsedMs: Int
    let engineLabel: String
    let error: String?
}

final class HelperRunner {
    private let visionEngine = AppleVisionOcrEngine()
    private var onnxEngine: OnnxOcrEngine?
    private var cachedOnnxDir: String?

    func prewarmVision() {
        visionEngine.prewarm()
    }

    func run(
        inputPath: String,
        maxEdge: Int,
        detectBarcodes: Bool,
        engine: String,
        modelDir: String?,
        recModelDir: String?,
        tierLabel: String?
    ) -> HelperOutput {
        let start = CFAbsoluteTimeGetCurrent()
        var text = ""
        var barcodes: [String] = []
        var blocks: [OcrTextBlock] = []
        var label = "Apple Vision"
        var errMsg: String?

        autoreleasepool {
            let inputURL = URL(fileURLWithPath: inputPath)
            let srcOpts: [CFString: Any] = [kCGImageSourceShouldCache: false]
            guard let source = CGImageSourceCreateWithURL(inputURL as CFURL, srcOpts as CFDictionary) else {
                errMsg = "cannot open image"
                return
            }

            var image: CGImage?
            if let props = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
               let pw = props[kCGImagePropertyPixelWidth] as? Int,
               let ph = props[kCGImagePropertyPixelHeight] as? Int,
               max(pw, ph) <= maxEdge {
                let decodeOpts: [CFString: Any] = [
                    kCGImageSourceShouldCache: false,
                    kCGImageSourceShouldCacheImmediately: false
                ]
                image = CGImageSourceCreateImageAtIndex(source, 0, decodeOpts as CFDictionary)
            }
            if image == nil {
                let options: [CFString: Any] = [
                    kCGImageSourceCreateThumbnailFromImageAlways: true,
                    kCGImageSourceCreateThumbnailWithTransform: true,
                    kCGImageSourceThumbnailMaxPixelSize: maxEdge,
                    kCGImageSourceShouldCache: false
                ]
                image = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary)
                    ?? CGImageSourceCreateImageAtIndex(source, 0, srcOpts as CFDictionary)
            }

            guard let cgImage = image else {
                errMsg = "cannot decode image"
                return
            }

            if engine == "onnx", let dir = modelDir, !dir.isEmpty {
                let targetDir = URL(fileURLWithPath: dir, isDirectory: true)
                let recDir = (recModelDir?.isEmpty == false) ? URL(fileURLWithPath: recModelDir!, isDirectory: true) : nil
                let cacheKey = "\(targetDir.path)|\(recDir?.path ?? "")"
                if onnxEngine == nil || cachedOnnxDir != cacheKey {
                    onnxEngine?.unload()
                    onnxEngine = OnnxOcrEngine(modelDir: targetDir, recModelDir: recDir, tierLabel: tierLabel ?? "PP-OCRv6", threads: 2)
                    cachedOnnxDir = cacheKey
                }
                if let onnx = onnxEngine {
                    label = onnx.engineLabel
                    do {
                        blocks = try onnx.recognize(cgImage)
                        text = blocks.map(\.text).joined(separator: "\n").trimmingCharacters(in: .whitespacesAndNewlines)
                    } catch {
                        errMsg = error.localizedDescription
                    }
                }
            } else {
                visionEngine.detectBarcodes = detectBarcodes
                label = visionEngine.engineLabel
                do {
                    let res = try visionEngine.recognizeWithBarcodes(cgImage)
                    blocks = res.blocks
                    barcodes = res.barcodes
                    text = blocks.map(\.text).joined(separator: "\n").trimmingCharacters(in: .whitespacesAndNewlines)
                    if text.isEmpty && !barcodes.isEmpty {
                        text = barcodes.joined(separator: "\n")
                    }
                } catch {
                    errMsg = "vision error: \(error.localizedDescription)"
                }
            }
        }

        let elapsed = Int((CFAbsoluteTimeGetCurrent() - start) * 1000)
        return HelperOutput(
            text: text,
            barcodes: barcodes,
            blocks: blocks,
            elapsedMs: elapsed,
            engineLabel: label,
            error: errMsg
        )
    }

    func unloadAll() {
        onnxEngine?.unload()
        onnxEngine = nil
        cachedOnnxDir = nil
        visionEngine.unload()
    }
}

let arguments = CommandLine.arguments

if arguments.contains("--verify-onnx") {
    #if SNAPFIND_HAS_ONNX
    var errBuf = [CChar](repeating: 0, count: 512)
    let rc = snap_ort_verify(&errBuf, errBuf.count)
    if rc == 0 {
        print("ONNX_OK")
        exit(0)
    } else {
        let msg = String(cString: errBuf)
        fputs("ONNX_FAIL: \(msg)\n", stderr)
        exit(1)
    }
    #else
    fputs("ONNX_FAIL: built without SNAPFIND_HAS_ONNX\n", stderr)
    exit(1)
    #endif
}

let runner = HelperRunner()

if arguments.contains("--daemon") {
    let encoder = JSONEncoder()
    let decoder = JSONDecoder()

    // One-shot lifecycle for BOTH Apple Vision and ONNX Runtime:
    // Read one request -> execute -> flush stdout -> _exit(0) immediately so the kernel
    // reclaims 100% of Vision/ONNX pages, arenas, and threads in ~0ms (never lingers 4–5s).
    if let line = readLine(strippingNewline: true) {
        let trimmed = line.trimmingCharacters(in: .whitespacesAndNewlines)
        let output: HelperOutput
        if !trimmed.isEmpty,
           let reqData = trimmed.data(using: .utf8),
           let req = try? decoder.decode(HelperRequest.self, from: reqData) {
            output = autoreleasepool {
                runner.run(
                    inputPath: req.input,
                    maxEdge: req.maxEdge ?? 1600,
                    detectBarcodes: req.detectBarcodes ?? false,
                    engine: req.engine ?? "vision",
                    modelDir: req.modelDir,
                    recModelDir: req.recModelDir,
                    tierLabel: req.tierLabel
                )
            }
        } else {
            output = HelperOutput(text: "", barcodes: [], blocks: [], elapsedMs: 0, engineLabel: "Apple Vision", error: "invalid request json")
        }

        if let data = try? encoder.encode(output) {
            var lineData = data
            lineData.append(0x0A)
            FileHandle.standardOutput.write(lineData)
        }
        fflush(stdout)
    }
    _exit(0)
}

var inputPath: String?
var maxEdge = 2560
var detectBarcodes = false
var engineArg = "vision"
var modelDirArg: String?
var recModelDirArg: String?
var tierLabelArg: String?
var index = 1
while index < arguments.count {
    let arg = arguments[index]
    if arg == "--input", index + 1 < arguments.count {
        inputPath = arguments[index + 1]; index += 2
    } else if arg == "--max-edge", index + 1 < arguments.count {
        maxEdge = Int(arguments[index + 1]) ?? 2560; index += 2
    } else if arg == "--engine", index + 1 < arguments.count {
        engineArg = arguments[index + 1]; index += 2
    } else if arg == "--model-dir", index + 1 < arguments.count {
        modelDirArg = arguments[index + 1]; index += 2
    } else if arg == "--rec-model-dir", index + 1 < arguments.count {
        recModelDirArg = arguments[index + 1]; index += 2
    } else if arg == "--tier", index + 1 < arguments.count {
        tierLabelArg = arguments[index + 1]; index += 2
    } else if arg == "--barcodes" {
        detectBarcodes = true; index += 1
    } else {
        index += 1
    }
}

let output: HelperOutput
if let inputPath {
    output = runner.run(
        inputPath: inputPath,
        maxEdge: maxEdge,
        detectBarcodes: detectBarcodes,
        engine: engineArg,
        modelDir: modelDirArg,
        recModelDir: recModelDirArg,
        tierLabel: tierLabelArg
    )
} else {
    output = HelperOutput(text: "", barcodes: [], blocks: [], elapsedMs: 0, engineLabel: "Apple Vision", error: "missing --input")
}

let encoder = JSONEncoder()
if let data = try? encoder.encode(output), let json = String(data: data, encoding: .utf8) {
    print(json)
}
