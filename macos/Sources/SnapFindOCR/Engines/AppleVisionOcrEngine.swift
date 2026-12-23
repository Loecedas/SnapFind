import CoreGraphics
import Foundation
import Vision

final class AppleVisionOcrEngine: OcrEngineProtocol {
    let engineLabel = "Apple Vision"
    var detectBarcodes: Bool = false

    func recognize(_ image: CGImage) throws -> [OcrTextBlock] {
        let (blocks, _) = try recognizeWithBarcodes(image)
        return blocks
    }

    func recognizeWithBarcodes(_ image: CGImage) throws -> (blocks: [OcrTextBlock], barcodes: [String]) {
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages = ["zh-Hans", "en-US"]
        request.usesLanguageCorrection = true
        request.automaticallyDetectsLanguage = false

        var barcodeRequest: VNDetectBarcodesRequest?
        var requests: [VNRequest] = [request]
        if detectBarcodes {
            let br = VNDetectBarcodesRequest()
            barcodeRequest = br
            requests.append(br)
        }

        try VNImageRequestHandler(cgImage: image, options: [:]).perform(requests)

        let imgW = Double(image.width)
        let imgH = Double(image.height)

        let observations = (request.results ?? []).sorted {
            let a = $0.boundingBox
            let b = $1.boundingBox
            if abs(a.maxY - b.maxY) > 0.01 { return a.maxY > b.maxY }
            return a.minX < b.minX
        }

        var blocks: [OcrTextBlock] = []
        blocks.reserveCapacity(observations.count)
        for obs in observations {
            guard let candidate = obs.topCandidates(1).first else { continue }
            let cleaned = candidate.string
                .components(separatedBy: .newlines)
                .map { String($0.drop(while: { $0 == " " || $0 == "\t" || $0 == "\u{3000}" })) }
                .filter { !$0.isEmpty }
                .joined(separator: "\n")
            guard !cleaned.isEmpty else { continue }

            // Vision normalized coordinates have origin at bottom-left; convert to top-left pixel coordinates.
            let tl = [Double(obs.topLeft.x) * imgW, (1.0 - Double(obs.topLeft.y)) * imgH]
            let tr = [Double(obs.topRight.x) * imgW, (1.0 - Double(obs.topRight.y)) * imgH]
            let br = [Double(obs.bottomRight.x) * imgW, (1.0 - Double(obs.bottomRight.y)) * imgH]
            let bl = [Double(obs.bottomLeft.x) * imgW, (1.0 - Double(obs.bottomLeft.y)) * imgH]
            blocks.append(OcrTextBlock(text: cleaned, score: candidate.confidence, quad: [tl, tr, br, bl]))
        }

        let barcodes = (barcodeRequest?.results ?? []).compactMap { $0.payloadStringValue }
        return (blocks, barcodes)
    }

    func prewarm() {
        autoreleasepool {
            guard let cs = CGColorSpace(name: CGColorSpace.sRGB),
                  let ctx = CGContext(
                    data: nil,
                    width: 64,
                    height: 32,
                    bitsPerComponent: 8,
                    bytesPerRow: 0,
                    space: cs,
                    bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue
                  ) else { return }
            ctx.setFillColor(CGColor(red: 1, green: 1, blue: 1, alpha: 1))
            ctx.fill(CGRect(x: 0, y: 0, width: 64, height: 32))
            guard let img = ctx.makeImage() else { return }
            let req = VNRecognizeTextRequest()
            req.recognitionLevel = .accurate
            req.recognitionLanguages = ["zh-Hans", "en-US"]
            req.usesLanguageCorrection = true
            req.automaticallyDetectsLanguage = false
            try? VNImageRequestHandler(cgImage: img, options: [:]).perform([req])
        }
    }

    func unload() {
        // Vision manages its own model cache; helper process exit reclaims 100% of memory.
    }
}
