import CoreGraphics
import Foundation

struct DetectedBox {
    /// 4 corner points in original image pixels: [topLeft, topRight, bottomRight, bottomLeft]
    let quad: [CGPoint]
    let score: Float
}

/// Pure-Swift DBNet post-processing (thresholding, connected components, unclip expansion, reading-order sort).
/// Zero OpenCV or C++ Clipper2 dependencies.
enum DbPostProcess {
    static func extractBoxes(
        probMap: [Float],
        width: Int,
        height: Int,
        scaleX: Float,
        scaleY: Float,
        origWidth: Int,
        origHeight: Int,
        thresh: Float = 0.3,
        boxThresh: Float = 0.5,
        unclipRatio: Float = 1.6,
        minSize: Float = 3.0
    ) -> [DetectedBox] {
        guard width > 0, height > 0, probMap.count >= width * height else { return [] }

        let total = width * height
        var visited = [UInt8](repeating: 0, count: total)
        var queue = [Int]()
        queue.reserveCapacity(512)

        var boxes: [DetectedBox] = []

        for y in 0..<height {
            let rowOffset = y * width
            for x in 0..<width {
                let idx = rowOffset + x
                if visited[idx] != 0 || probMap[idx] <= thresh { continue }

                visited[idx] = 1
                queue.removeAll(keepingCapacity: true)
                queue.append(idx)

                var head = 0
                var minX = x, maxX = x, minY = y, maxY = y
                var scoreSum: Float = 0
                var count = 0

                while head < queue.count {
                    let cur = queue[head]
                    head += 1
                    let cx = cur % width
                    let cy = cur / width
                    scoreSum += probMap[cur]
                    count += 1
                    if cx < minX { minX = cx }
                    if cx > maxX { maxX = cx }
                    if cy < minY { minY = cy }
                    if cy > maxY { maxY = cy }

                    if cx > 0 {
                        let n = cur - 1
                        if visited[n] == 0 && probMap[n] > thresh { visited[n] = 1; queue.append(n) }
                    }
                    if cx + 1 < width {
                        let n = cur + 1
                        if visited[n] == 0 && probMap[n] > thresh { visited[n] = 1; queue.append(n) }
                    }
                    if cy > 0 {
                        let n = cur - width
                        if visited[n] == 0 && probMap[n] > thresh { visited[n] = 1; queue.append(n) }
                    }
                    if cy + 1 < height {
                        let n = cur + width
                        if visited[n] == 0 && probMap[n] > thresh { visited[n] = 1; queue.append(n) }
                    }
                }

                guard count >= 4 else { continue }
                let bw = Float(maxX - minX + 1)
                let bh = Float(maxY - minY + 1)
                guard min(bw, bh) >= minSize else { continue }

                let meanScore = scoreSum / Float(count)
                guard meanScore >= boxThresh else { continue }

                // DBNet unclip expansion: d = (area * unclip_ratio) / perimeter
                let area = bw * bh
                let perimeter = 2.0 * (bw + bh)
                let expand = perimeter > 0 ? (area * unclipRatio) / perimeter : 0

                let x0 = max(0, min(Float(origWidth), (Float(minX) - expand) * scaleX))
                let x1 = max(0, min(Float(origWidth), (Float(maxX + 1) + expand) * scaleX))
                let y0 = max(0, min(Float(origHeight), (Float(minY) - expand) * scaleY))
                let y1 = max(0, min(Float(origHeight), (Float(maxY + 1) + expand) * scaleY))
                guard (x1 - x0) >= 4, (y1 - y0) >= 4 else { continue }

                let quad = [
                    CGPoint(x: CGFloat(x0), y: CGFloat(y0)),
                    CGPoint(x: CGFloat(x1), y: CGFloat(y0)),
                    CGPoint(x: CGFloat(x1), y: CGFloat(y1)),
                    CGPoint(x: CGFloat(x0), y: CGFloat(y1))
                ]
                boxes.append(DetectedBox(quad: quad, score: meanScore))
            }
        }

        boxes.sort { a, b in
            let ay = a.quad[0].y
            let by = b.quad[0].y
            let lineTol = max(10.0, min(a.quad[3].y - a.quad[0].y, b.quad[3].y - b.quad[0].y) * 0.5)
            if abs(ay - by) > lineTol {
                return ay < by
            }
            return a.quad[0].x < b.quad[0].x
        }
        return boxes
    }
}
