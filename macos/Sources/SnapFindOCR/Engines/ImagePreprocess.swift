import Accelerate
import CoreGraphics
import Foundation

struct DetTensorInput {
    let data: [Float]
    let width: Int
    let height: Int
    let scaleX: Float
    let scaleY: Float
}

struct RecBatchInput {
    let data: [Float]
    let batchSize: Int
    let height: Int
    let width: Int
    let originalIndices: [Int]
}

enum ImagePreprocess {
    private static let sRGBSpace: CGColorSpace? = CGColorSpace(name: CGColorSpace.sRGB)
    private static let detMean: (Float, Float, Float) = (0.485, 0.456, 0.406)
    private static let detStd: (Float, Float, Float) = (0.229, 0.224, 0.225)

    /// 1) Resize preserving aspect ratio (long side <= maxEdge, both dims multiples of 32) and convert to Float32 NCHW.
    static func prepareDetTensor(_ image: CGImage, maxEdge: Int = 960) -> DetTensorInput? {
        let srcW = image.width
        let srcH = image.height
        guard srcW > 0, srcH > 0 else { return nil }

        let longSide = max(srcW, srcH)
        let ratio: Double = longSide > maxEdge ? Double(maxEdge) / Double(longSide) : 1.0
        var dstW = max(32, Int(ceil(Double(srcW) * ratio / 32.0)) * 32)
        var dstH = max(32, Int(ceil(Double(srcH) * ratio / 32.0)) * 32)
        if dstW > maxEdge + 32 { dstW = (maxEdge / 32) * 32 }
        if dstH > maxEdge + 32 { dstH = (maxEdge / 32) * 32 }

        guard let rgba = renderRGBA(image, width: dstW, height: dstH) else { return nil }

        let planeSize = dstW * dstH
        var nchw = [Float](repeating: 0, count: 3 * planeSize)
        let inv255: Float = 1.0 / 255.0
        let (m0, m1, m2) = detMean
        let (s0, s1, s2) = detStd

        rgba.withUnsafeBufferPointer { src in
            nchw.withUnsafeMutableBufferPointer { dst in
                for i in 0..<planeSize {
                    let base = i * 4
                    let r = Float(src[base]) * inv255
                    let g = Float(src[base + 1]) * inv255
                    let b = Float(src[base + 2]) * inv255
                    dst[i] = (r - m0) / s0
                    dst[planeSize + i] = (g - m1) / s1
                    dst[2 * planeSize + i] = (b - m2) / s2
                }
            }
        }

        return DetTensorInput(
            data: nchw,
            width: dstW,
            height: dstH,
            scaleX: Float(srcW) / Float(dstW),
            scaleY: Float(srcH) / Float(dstH)
        )
    }

    /// 2) Crop a text line from the original image given a 4-point quad (top-left origin pixel coordinates).
    static func cropLine(_ image: CGImage, quad: [CGPoint]) -> CGImage? {
        guard quad.count == 4 else { return nil }
        let minX = max(0, Int(floor(quad.map(\.x).min() ?? 0)))
        let maxX = min(image.width, Int(ceil(quad.map(\.x).max() ?? 0)))
        let minY = max(0, Int(floor(quad.map(\.y).min() ?? 0)))
        let maxY = min(image.height, Int(ceil(quad.map(\.y).max() ?? 0)))
        let w = maxX - minX
        let h = maxY - minY
        guard w >= 2, h >= 2 else { return nil }
        return image.cropping(to: CGRect(x: minX, y: minY, width: w, height: h))
    }

    /// 3) Sort crops by width and pack into batches of 4..6 lines at fixed height 48 with [-1, 1] RGB normalization.
    static func prepareRecBatches(_ crops: [(index: Int, image: CGImage)], targetHeight: Int = 48, batchSize: Int = 6) -> [RecBatchInput] {
        guard !crops.isEmpty else { return [] }
        let sorted = crops.sorted {
            let wa = Double($0.image.width) / max(1.0, Double($0.image.height))
            let wb = Double($1.image.width) / max(1.0, Double($1.image.height))
            return wa < wb
        }

        var batches: [RecBatchInput] = []
        var offset = 0
        while offset < sorted.count {
            let end = min(offset + batchSize, sorted.count)
            let slice = Array(sorted[offset..<end])
            offset = end

            let resizedWidths = slice.map { item -> Int in
                let ratio = Double(item.image.width) / max(1.0, Double(item.image.height))
                return max(8, min(2048, Int(ceil(Double(targetHeight) * ratio))))
            }
            let maxW = max(32, resizedWidths.max() ?? 32)
            let planeSize = targetHeight * maxW
            let sampleStride = 3 * planeSize
            var tensor = [Float](repeating: 0, count: slice.count * sampleStride)

            for (b, item) in slice.enumerated() {
                let w = resizedWidths[b]
                guard let rgba = renderRGBA(item.image, width: w, height: targetHeight) else { continue }
                let sampleBase = b * sampleStride
                rgba.withUnsafeBufferPointer { src in
                    tensor.withUnsafeMutableBufferPointer { dst in
                        for y in 0..<targetHeight {
                            let srcRow = y * w
                            let dstRow = y * maxW
                            for x in 0..<w {
                                let p = (srcRow + x) * 4
                                let o = dstRow + x
                                dst[sampleBase + o] = (Float(src[p]) / 255.0 - 0.5) / 0.5
                                dst[sampleBase + planeSize + o] = (Float(src[p + 1]) / 255.0 - 0.5) / 0.5
                                dst[sampleBase + 2 * planeSize + o] = (Float(src[p + 2]) / 255.0 - 0.5) / 0.5
                            }
                        }
                    }
                }
            }

            batches.append(RecBatchInput(
                data: tensor,
                batchSize: slice.count,
                height: targetHeight,
                width: maxW,
                originalIndices: slice.map(\.index)
            ))
        }
        return batches
    }

    private static func renderRGBA(_ image: CGImage, width: Int, height: Int) -> [UInt8]? {
        var bytes = [UInt8](repeating: 0, count: width * height * 4)
        guard let cs = sRGBSpace else { return nil }
        let ok = bytes.withUnsafeMutableBytes { buf -> Bool in
            guard let ptr = buf.baseAddress,
                  let ctx = CGContext(
                    data: ptr,
                    width: width,
                    height: height,
                    bitsPerComponent: 8,
                    bytesPerRow: width * 4,
                    space: cs,
                    bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue
                  ) else { return false }
            ctx.interpolationQuality = .medium
            ctx.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
            return true
        }
        return ok ? bytes : nil
    }
}
