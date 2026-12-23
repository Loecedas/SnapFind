import AppKit
import CoreGraphics
import Darwin
import Foundation

struct CaptureOverlayIPCResult: Codable, Sendable {
    let imagePath: String?
    let newStagedPaths: [String]
    let stagedForSwitch: Bool
    let openDrawerAfterStage: Bool
    let clearExistingStaged: Bool
    let error: String?
}

@MainActor
final class CaptureManager {
    static let shared = CaptureManager()
    private var isCapturing = false
    var isActive: Bool { isCapturing }

    private init() {}

    func captureInteractiveSelection(
        multiRegion: Bool = false,
        stagedCount: Int = 0,
        completion: @escaping (Result<CaptureOverlayResult, Error>) -> Void
    ) {
        guard !isCapturing else { return }
        isCapturing = true

        guard let execURL = Bundle.main.executableURL else {
            CaptureOverlayController.shared.beginCapture(multiRegion: multiRegion, stagedCount: stagedCount) { [weak self] result in
                self?.isCapturing = false
                completion(result)
            }
            return
        }

        let stagedURLs = CaptureStagingStore.shared.items.map(\.imageURL)
        var args = [
            "--capture-overlay",
            "--multi-region", multiRegion ? "1" : "0",
            "--staged-count", "\(stagedCount)"
        ]
        for url in stagedURLs {
            args.append("--staged-url")
            args.append(url.path)
        }

        // Run the full-screen Retina capture overlay in a one-shot child process that calls _exit(0)
        // immediately after writing the cropped JPEG, so full-screen backing stores never bloat SnapFindUI.
        let immutableArgs = args
        Task { @MainActor [weak self] in
            let outcome: Result<Data, Error> = await Task.detached(priority: .userInitiated) {
                let proc = Process()
                proc.executableURL = execURL
                proc.arguments = immutableArgs
                let outPipe = Pipe()
                proc.standardOutput = outPipe
                proc.standardError = FileHandle.nullDevice

                do {
                    try proc.run()
                } catch {
                    try? outPipe.fileHandleForReading.close()
                    return .failure(error)
                }

                let outData = outPipe.fileHandleForReading.readDataToEndOfFile()
                try? outPipe.fileHandleForReading.close()
                proc.waitUntilExit()
                return .success(outData)
            }.value

            guard let self else { return }
            switch outcome {
            case .failure(let error):
                self.isCapturing = false
                completion(.failure(error))
            case .success(let outData):
                let trimmed = String(data: outData, encoding: .utf8)?
                    .split(separator: "\n")
                    .last
                    .map(String.init) ?? ""

                if let jsonData = trimmed.data(using: .utf8),
                   let ipc = try? JSONDecoder().decode(CaptureOverlayIPCResult.self, from: jsonData) {
                    let rebuiltStaged: [StagedCaptureItem] = ipc.newStagedPaths.compactMap { path in
                        CaptureStagingStore.makeStagedItem(fromFileURL: URL(fileURLWithPath: path))
                    }
                    self.isCapturing = false
                    if let errMsg = ipc.error, !errMsg.isEmpty {
                        completion(.failure(NSError(
                            domain: "SnapFind.Capture",
                            code: 1,
                            userInfo: [NSLocalizedDescriptionKey: errMsg]
                        )))
                        return
                    }
                    if ipc.clearExistingStaged {
                        CaptureStagingStore.shared.clearAll()
                    }
                    if !rebuiltStaged.isEmpty {
                        CaptureStagingStore.shared.append(rebuiltStaged)
                    }
                    let imgURL = ipc.imagePath.map { URL(fileURLWithPath: $0) }
                    completion(.success(CaptureOverlayResult(
                        imageURL: imgURL,
                        stagedForSwitch: ipc.stagedForSwitch,
                        openDrawerAfterStage: ipc.openDrawerAfterStage,
                        newStagedURLs: rebuiltStaged.map(\.imageURL),
                        clearExistingStaged: ipc.clearExistingStaged
                    )))
                } else {
                    self.isCapturing = false
                    completion(.success(CaptureOverlayResult(imageURL: nil, stagedForSwitch: false)))
                }
            }
        }
    }

    func captureFromClipboard() -> CGImage? {
        let pasteboard = NSPasteboard.general
        if let image = NSImage(pasteboard: pasteboard) {
            return image.cgImage(forProposedRect: nil, context: nil, hints: nil)
        }
        return nil
    }
}
