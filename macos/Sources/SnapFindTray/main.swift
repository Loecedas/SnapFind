import AppKit

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = TrayShellDelegate()
    app.delegate = delegate
    app.run()
}
