import CoreGraphics
import Foundation

struct OcrTextBlock: Encodable {
    let text: String
    let score: Float
    /// 4 corner points in pixel coordinates: [topLeft, topRight, bottomRight, bottomLeft]
    let quad: [[Double]]
}

protocol OcrEngineProtocol {
    var engineLabel: String { get }
    func recognize(_ image: CGImage) throws -> [OcrTextBlock]
    func unload()
}
