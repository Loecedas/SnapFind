import AppKit
import Darwin
import Foundation

@MainActor
private final class CaptureOverlaySubprocessDelegate: NSObject, NSApplicationDelegate {
    private let multiRegion: Bool
    private let stagedCount: Int
    private let stagedURLs: [URL]

    init(multiRegion: Bool, stagedCount: Int, stagedURLs: [URL]) {
        self.multiRegion = multiRegion
        self.stagedCount = stagedCount
        self.stagedURLs = stagedURLs
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)
        NSApp.activate(ignoringOtherApps: true)
        CaptureOverlayController.shared.beginCapture(
            multiRegion: multiRegion,
            stagedCount: stagedCount,
            existingStagedURLs: stagedURLs,
            deferStagingMutation: true
        ) { result in
            let ipc: CaptureOverlayIPCResult
            switch result {
            case .success(let r):
                ipc = CaptureOverlayIPCResult(
                    imagePath: r.imageURL?.path,
                    newStagedPaths: r.newStagedURLs.map(\.path),
                    stagedForSwitch: r.stagedForSwitch,
                    openDrawerAfterStage: r.openDrawerAfterStage,
                    clearExistingStaged: r.clearExistingStaged,
                    error: nil
                )
            case .failure(let err):
                ipc = CaptureOverlayIPCResult(
                    imagePath: nil,
                    newStagedPaths: [],
                    stagedForSwitch: false,
                    openDrawerAfterStage: false,
                    clearExistingStaged: false,
                    error: err.localizedDescription
                )
            }
            if let data = try? JSONEncoder().encode(ipc) {
                var line = data
                line.append(0x0A)
                FileHandle.standardOutput.write(line)
            }
            fflush(stdout)
            _exit(0)
        }
    }
}

MainActor.assumeIsolated {
    let args = CommandLine.arguments
    if args.contains("--capture-overlay") {
        var multiRegion = false
        var stagedCount = 0
        var stagedURLs: [URL] = []
        var i = 1
        while i < args.count {
            switch args[i] {
            case "--multi-region":
                if i + 1 < args.count {
                    multiRegion = (args[i + 1] == "1")
                    i += 1
                }
            case "--staged-count":
                if i + 1 < args.count {
                    stagedCount = Int(args[i + 1]) ?? 0
                    i += 1
                }
            case "--staged-url":
                if i + 1 < args.count {
                    stagedURLs.append(URL(fileURLWithPath: args[i + 1]))
                    i += 1
                }
            default:
                break
            }
            i += 1
        }
        let app = NSApplication.shared
        let delegate = CaptureOverlaySubprocessDelegate(
            multiRegion: multiRegion,
            stagedCount: stagedCount,
            stagedURLs: stagedURLs
        )
        app.delegate = delegate
        app.run()
    } else {
        let app = NSApplication.shared
        let delegate = AppDelegate()
        app.delegate = delegate
        app.run()
    }
}
