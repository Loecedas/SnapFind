import AppKit
import CryptoKit
import Foundation

struct ReleaseUpdateInfo: Equatable {
    let tagName: String
    let htmlURL: String
    let releaseNotes: String
    let assetName: String?
    let assetDownloadURL: String?
    let sha256AssetURL: String?
    let assetSizeBytes: Int64

    var hasMacInstallPackage: Bool {
        assetDownloadURL != nil && assetName != nil
    }
}

enum UpdatePhase: Equatable {
    case idle
    case checking
    case upToDate(latestTag: String)
    case available(ReleaseUpdateInfo)
    case downloading(info: ReleaseUpdateInfo, progress: Double, status: String)
    case installing(status: String)
    case failed(String)
}

@MainActor
final class UpdateManager {
    static let shared = UpdateManager()
    var isBusy: Bool {
        switch phase {
        case .checking, .downloading, .installing: return true
        default: return false
        }
    }

    private(set) var phase: UpdatePhase = .idle {
        didSet { onStateChanged?() }
    }
    var onStateChanged: (() -> Void)?

    private var activeTask: Task<Void, Never>?

    nonisolated static let appVersion: String = (Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String) ?? "0.0.0"

    var currentVersion: String {
        Self.appVersion
    }

    private init() {}

    func statusHeadline() -> String {
        switch phase {
        case .idle:
            return L10n.t("当前版本 v\(currentVersion)", "Current Version v\(currentVersion)")
        case .checking:
            return L10n.t("正在检查更新…", "Checking for updates…")
        case .upToDate(let latestTag):
            return L10n.t("已是最新版本（当前 v\(currentVersion)，最新 \(latestTag)）", "Up to date (v\(currentVersion), latest \(latestTag))")
        case .available(let info):
            if info.hasMacInstallPackage {
                return L10n.t("发现新版本 \(info.tagName)（可一键更新）", "Update available: \(info.tagName)")
            }
            return L10n.t("发现新版本 \(info.tagName)（暂未发布 macOS 安装包）", "New release \(info.tagName) (no macOS package yet)")
        case .downloading(let info, _, let status):
            return L10n.t("正在更新至 \(info.tagName)：\(status)", "Updating to \(info.tagName): \(status)")
        case .installing(let status):
            return status
        case .failed(let msg):
            return L10n.t("更新异常：\(msg)", "Update error: \(msg)")
        }
    }

    func statusSubtitle() -> String {
        switch phase {
        case .idle:
            return L10n.t("点击右侧按钮检查 GitHub 是否有新版本，支持应用内一键下载与替换。", "Check GitHub for newer releases with one-click in-app download and install.")
        case .checking:
            return L10n.t("正在连接发布源获取最新版本信息…", "Fetching latest release metadata…")
        case .upToDate:
            return L10n.t("本地版本已与最新可用版本对齐。", "Your installation is up to date.")
        case .available(let info):
            if info.hasMacInstallPackage {
                let sizeStr = info.assetSizeBytes > 0 ? " · \(ModelDownloadManager.formatBytes(info.assetSizeBytes))" : ""
                return L10n.t("安装包：\(info.assetName ?? "")\(sizeStr)，下载后自动校验并替换重启。", "Package: \(info.assetName ?? "")\(sizeStr). Downloads, verifies, and relaunches automatically.")
            }
            return L10n.t("最新 Release 尚未包含 macOS 压缩包或镜像，可点击右侧前往发布页查看。", "The latest release does not contain a macOS bundle yet; open the release page to inspect.")
        case .downloading(_, let progress, _):
            let pct = Int(round(min(0.99, max(0, progress)) * 100))
            return L10n.t("下载进度 \(pct)% · 失败时自动切换备用加速源", "Downloading \(pct)% · Automatically falls back to mirror on failure")
        case .installing:
            return L10n.t("正在完成解压与校验，完成后将自动重启 SnapFind。", "Extracting and verifying package; SnapFind will relaunch automatically.")
        case .failed:
            return L10n.t("可切换下载源后重试，或点击「更新日志」前往 GitHub 手动下载。", "Try switching download source or open Release Notes to download manually.")
        }
    }

    func checkForUpdates(source: String, silent: Bool = false) {
        activeTask?.cancel()
        if !silent {
            phase = .checking
        }
        let preferMirror = source.contains("镜像")
        let localVer = currentVersion

        activeTask = Task {
            do {
                let data = try await Self.fetchLatestReleaseJSON(preferMirror: preferMirror)
                try Task.checkCancellation()
                let info = try Self.parseReleaseJSON(data)
                let newer = Self.compareSemanticVersion(info.tagName, localVer) > 0
                if newer {
                    self.phase = .available(info)
                    if silent && info.hasMacInstallPackage {
                        DesktopToastController.shared.show(
                            title: L10n.t("发现新版本 \(info.tagName)", "Update Available: \(info.tagName)"),
                            message: L10n.t("打开「控制中心 → 关于」即可一键更新", "Open Control Center → About to update")
                        )
                    }
                } else if !silent {
                    self.phase = .upToDate(latestTag: info.tagName)
                }
            } catch is CancellationError {
            } catch {
                if !silent {
                    self.phase = .failed(error.localizedDescription)
                }
            }
        }
    }

    func downloadAndInstall(info: ReleaseUpdateInfo, source: String) {
        guard let assetURL = info.assetDownloadURL, let assetName = info.assetName else {
            if let url = URL(string: info.htmlURL) {
                NSWorkspace.shared.open(url)
            }
            return
        }

        activeTask?.cancel()
        let preferMirror = source.contains("镜像")
        let mirrors = Self.buildAssetMirrors(originalURL: assetURL, preferMirror: preferMirror)

        activeTask = Task {
            let tmpDir = FileManager.default.temporaryDirectory
                .appendingPathComponent("snapfind_update_\(UUID().uuidString)", isDirectory: true)
            do {
                try FileManager.default.createDirectory(at: tmpDir, withIntermediateDirectories: true)
                let archiveURL = tmpDir.appendingPathComponent(assetName)

                var downloaded = false
                var lastErr: Error?
                for (idx, mirror) in mirrors.enumerated() {
                    try Task.checkCancellation()
                    let status = idx == 0
                        ? L10n.t("连接 \(mirror.label)…", "Connecting to \(mirror.label)…")
                        : L10n.t("切换备用源（\(mirror.label)）…", "Switching mirror (\(mirror.label))…")
                    self.phase = .downloading(info: info, progress: 0.08, status: status)

                    do {
                        try await Self.downloadWithCurl(urlString: mirror.url, destination: archiveURL) { [weak self = self] pct in
                            Task { @MainActor in
                                self?.phase = .downloading(
                                    info: info,
                                    progress: min(0.95, max(0.05, pct)),
                                    status: "\(mirror.label) · \(Int(round(pct * 100)))%"
                                )
                            }
                        }
                        downloaded = true
                        break
                    } catch is CancellationError {
                        throw CancellationError()
                    } catch {
                        lastErr = error
                        try? FileManager.default.removeItem(at: archiveURL)
                    }
                }

                guard downloaded else {
                    throw lastErr ?? NSError(domain: "SnapFind.Update", code: 10, userInfo: [NSLocalizedDescriptionKey: "所有下载源均不可用"])
                }

                if let shaURL = info.sha256AssetURL {
                    self.phase = .installing(status: L10n.t("正在校验安装包完整性…", "Verifying package checksum…"))
                    if let expectedHash = await Self.fetchExpectedSHA256(
                        sumsURL: shaURL,
                        assetName: assetName,
                        preferMirror: preferMirror
                    ) {
                        let actualHash = try await Self.streamedSHA256Hex(of: archiveURL)
                        if actualHash.lowercased() != expectedHash.lowercased() {
                            throw NSError(domain: "SnapFind.Update", code: 11, userInfo: [NSLocalizedDescriptionKey: "安装包 SHA-256 校验未通过"])
                        }
                    }
                }

                let lower = assetName.lowercased()
                if lower.hasSuffix(".dmg") {
                    self.phase = .installing(status: L10n.t("已下载镜像，正在打开安装窗口…", "Opening disk image…"))
                    NSWorkspace.shared.open(archiveURL)
                    self.phase = .idle
                    DesktopToastController.shared.show(
                        title: L10n.t("更新包已就绪", "Update Ready"),
                        message: L10n.t("请将新版本 SnapFind 拖入「应用程序」替换", "Drag SnapFind into Applications to complete update")
                    )
                    return
                }

                if lower.hasSuffix(".zip") {
                    self.phase = .installing(status: L10n.t("正在解压安装包…", "Extracting update archive…"))
                    let extractDir = tmpDir.appendingPathComponent("extracted", isDirectory: true)
                    try FileManager.default.createDirectory(at: extractDir, withIntermediateDirectories: true)
                    try await Self.runTool("/usr/bin/ditto", args: ["-xk", archiveURL.path, extractDir.path])

                    guard let newAppURL = Self.findAppBundle(in: extractDir) else {
                        NSWorkspace.shared.activateFileViewerSelecting([archiveURL])
                        self.phase = .idle
                        DesktopToastController.shared.show(
                            title: L10n.t("安装包已下载", "Package Downloaded"),
                            message: L10n.t("已在访达中打开下载目录", "Revealed downloaded package in Finder")
                        )
                        return
                    }

                    _ = try? await Self.runTool("/usr/bin/xattr", args: ["-dr", "com.apple.quarantine", newAppURL.path])

                    let currentAppURL = Bundle.main.bundleURL
                    let canReplaceInPlace = currentAppURL.pathExtension.lowercased() == "app"
                        && FileManager.default.isWritableFile(atPath: currentAppURL.deletingLastPathComponent().path)

                    if canReplaceInPlace {
                        self.phase = .installing(status: L10n.t("正在替换应用并重启…", "Replacing app and relaunching…"))
                        try Self.scheduleSelfReplaceAndRelaunch(newApp: newAppURL, targetApp: currentAppURL, cleanupDir: tmpDir)
                        VisionOCREngine.shutdown()
                        HotKeyManager.shared.unregisterAll()
                        NSApp.terminate(nil)
                        return
                    } else {
                        NSWorkspace.shared.activateFileViewerSelecting([newAppURL])
                        self.phase = .idle
                        DesktopToastController.shared.show(
                            title: L10n.t("新版本已解压", "New Version Extracted"),
                            message: L10n.t("当前目录无写权限，请在访达中手动覆盖旧版本", "Current folder is read-only; replace manually from Finder")
                        )
                        return
                    }
                }

                NSWorkspace.shared.activateFileViewerSelecting([archiveURL])
                self.phase = .idle
            } catch is CancellationError {
                try? FileManager.default.removeItem(at: tmpDir)
            } catch {
                try? FileManager.default.removeItem(at: tmpDir)
                self.phase = .failed(error.localizedDescription)
            }
        }
    }


    nonisolated private static func fetchLatestReleaseJSON(preferMirror: Bool) async throws -> Data {
        let direct = "https://api.github.com/repos/Loecedas/SnapFind/releases/latest"
        let endpoints = preferMirror
            ? [
                "https://ghfast.top/\(direct)",
                direct
            ]
            : [
                direct,
                "https://ghfast.top/\(direct)"
            ]

        var lastError: Error?
        for url in endpoints {
            do {
                let data = try await curlFetchData(urlString: url, timeout: 10)
                if (try? JSONSerialization.jsonObject(with: data) as? [String: Any])?["tag_name"] is String {
                    return data
                }
            } catch {
                lastError = error
            }
        }
        throw lastError ?? NSError(domain: "SnapFind.Update", code: 1, userInfo: [NSLocalizedDescriptionKey: "无法连接更新服务器"])
    }

    nonisolated private static func parseReleaseJSON(_ data: Data) throws -> ReleaseUpdateInfo {
        guard let obj = try JSONSerialization.jsonObject(with: data) as? [String: Any],
              let tag = obj["tag_name"] as? String else {
            throw NSError(domain: "SnapFind.Update", code: 2, userInfo: [NSLocalizedDescriptionKey: "无法解析版本信息"])
        }
        let htmlURL = (obj["html_url"] as? String) ?? "https://github.com/Loecedas/SnapFind/releases"
        let body = (obj["body"] as? String) ?? ""
        let assets = (obj["assets"] as? [[String: Any]]) ?? []

        var bestName: String?
        var bestURL: String?
        var bestSize: Int64 = 0
        var bestScore = -1
        var shaURL: String?

        for asset in assets {
            guard let name = asset["name"] as? String,
                  let dl = asset["browser_download_url"] as? String else { continue }
            let lower = name.lowercased()
            if lower == "sha256sums.txt" || lower.contains("sha256") {
                shaURL = dl
                continue
            }
            let isMac = lower.contains("mac") || lower.contains("macos") || lower.contains("darwin") || lower.contains("osx")
            let isSupportedExt = lower.hasSuffix(".zip") || lower.hasSuffix(".dmg")
            guard isMac && isSupportedExt else { continue }
            let isSource = lower.contains("-src") || lower.contains("source")
            var score = isSource ? 1 : 10
            if lower.contains("arm64") || lower.contains("universal") { score += 5 }
            if lower.hasSuffix(".zip") { score += 2 } // .zip supports silent self-replace
            if score > bestScore {
                bestScore = score
                bestName = name
                bestURL = dl
                bestSize = (asset["size"] as? NSNumber)?.int64Value ?? 0
            }
        }

        return ReleaseUpdateInfo(
            tagName: tag,
            htmlURL: htmlURL,
            releaseNotes: body,
            assetName: bestName,
            assetDownloadURL: bestURL,
            sha256AssetURL: shaURL,
            assetSizeBytes: bestSize
        )
    }

    nonisolated private static func buildAssetMirrors(originalURL: String, preferMirror: Bool) -> [(label: String, url: String)] {
        let ghDirect = ("GitHub 官方源", originalURL)
        let mirror1 = ("加速镜像 1", "https://ghfast.top/\(originalURL)")
        let mirror2 = ("加速镜像 2", "https://gh-proxy.com/\(originalURL)")
        if preferMirror {
            return [mirror1, mirror2, ghDirect]
        }
        return [ghDirect, mirror1, mirror2]
    }

    nonisolated private static func compareSemanticVersion(_ lhs: String, _ rhs: String) -> Int {
        func parse(_ s: String) -> [Int] {
            let trimmed = s.trimmingCharacters(in: .whitespacesAndNewlines)
                .replacingOccurrences(of: "^[vV]", with: "", options: .regularExpression)
            let mainPart = trimmed.split(separator: "-", maxSplits: 1).first.map(String.init) ?? trimmed
            return mainPart.split(separator: ".").map { Int($0) ?? 0 }
        }
        let a = parse(lhs)
        let b = parse(rhs)
        let count = max(a.count, b.count)
        for i in 0..<count {
            let av = i < a.count ? a[i] : 0
            let bv = i < b.count ? b[i] : 0
            if av != bv { return av > bv ? 1 : -1 }
        }
        return 0
    }

    nonisolated private static func fetchExpectedSHA256(sumsURL: String, assetName: String, preferMirror: Bool) async -> String? {
        let mirrors = buildAssetMirrors(originalURL: sumsURL, preferMirror: preferMirror)
        for m in mirrors {
            guard let data = try? await curlFetchData(urlString: m.url, timeout: 8),
                  let text = String(data: data, encoding: .utf8) else { continue }
            for line in text.split(whereSeparator: \.isNewline) {
                let parts = line.split(whereSeparator: { $0 == " " || $0 == "\t" })
                guard parts.count >= 2 else { continue }
                let hash = String(parts[0])
                let file = String(parts.last ?? "").replacingOccurrences(of: "*", with: "")
                if file == assetName && hash.count == 64 {
                    return hash
                }
            }
        }
        return nil
    }

    nonisolated private static func curlFetchData(urlString: String, timeout: Int) async throws -> Data {
        try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos: .utility).async {
                let proc = Process()
                proc.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
                proc.arguments = [
                    "-fL", "-sS",
                    "--connect-timeout", "\(timeout)",
                    "--max-time", "\(timeout + 8)",
                    "-A", "SnapFind-macOS/\(Self.appVersion)",
                    urlString
                ]
                let outPipe = Pipe()
                let errPipe = Pipe()
                proc.standardOutput = outPipe
                proc.standardError = errPipe
                do {
                    try proc.run()
                } catch {
                    continuation.resume(throwing: error)
                    return
                }
                let outData = outPipe.fileHandleForReading.readDataToEndOfFile()
                let errData = errPipe.fileHandleForReading.readDataToEndOfFile()
                proc.waitUntilExit()
                if proc.terminationStatus == 0 {
                    continuation.resume(returning: outData)
                } else {
                    let msg = String(data: errData, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "请求失败"
                    continuation.resume(throwing: NSError(domain: "SnapFind.Update", code: Int(proc.terminationStatus), userInfo: [NSLocalizedDescriptionKey: msg]))
                }
            }
        }
    }

    nonisolated private static func downloadWithCurl(urlString: String, destination: URL, onProgress: @escaping @Sendable (Double) -> Void) async throws {
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            DispatchQueue.global(qos: .utility).async {
                let proc = Process()
                proc.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
                proc.arguments = [
                    "-fL",
                    "--connect-timeout", "8",
                    "--speed-limit", "20480",
                    "--speed-time", "10",
                    "--max-time", "240",
                    "-#",
                    "-A", "SnapFind-macOS/\(Self.appVersion)",
                    "-o", destination.path,
                    urlString
                ]
                proc.standardOutput = FileHandle.nullDevice
                let errPipe = Pipe()
                proc.standardError = errPipe

                errPipe.fileHandleForReading.readabilityHandler = { handle in
                    let data = handle.availableData
                    guard !data.isEmpty, let chunk = String(data: data, encoding: .utf8) else { return }
                    let matches = chunk.split(whereSeparator: { $0 == "\r" || $0 == "\n" || $0 == " " })
                    for token in matches.reversed() {
                        if token.hasSuffix("%"), let val = Double(token.dropLast()) {
                            onProgress(min(1.0, max(0.0, val / 100.0)))
                            break
                        }
                    }
                }

                do {
                    try proc.run()
                } catch {
                    errPipe.fileHandleForReading.readabilityHandler = nil
                    continuation.resume(throwing: error)
                    return
                }

                proc.waitUntilExit()
                errPipe.fileHandleForReading.readabilityHandler = nil

                if proc.terminationStatus == 0 {
                    onProgress(1.0)
                    continuation.resume(returning: ())
                } else {
                    try? FileManager.default.removeItem(at: destination)
                    continuation.resume(throwing: NSError(
                        domain: "SnapFind.Update",
                        code: Int(proc.terminationStatus),
                        userInfo: [NSLocalizedDescriptionKey: "下载失败（退出码 \(proc.terminationStatus)）"]
                    ))
                }
            }
        }
    }

    nonisolated private static func streamedSHA256Hex(of fileURL: URL) async throws -> String {
        try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos: .utility).async {
                do {
                    let handle = try FileHandle(forReadingFrom: fileURL)
                    defer { try? handle.close() }
                    var hasher = SHA256()
                    while true {
                        let chunk: Data? = try autoreleasepool { try handle.read(upToCount: 64 * 1024) }
                        guard let data = chunk, !data.isEmpty else { break }
                        hasher.update(data: data)
                    }
                    continuation.resume(returning: hasher.finalize().map { String(format: "%02x", $0) }.joined())
                } catch {
                    continuation.resume(throwing: error)
                }
            }
        }
    }

    nonisolated private static func runTool(_ path: String, args: [String]) async throws {
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            DispatchQueue.global(qos: .utility).async {
                let proc = Process()
                proc.executableURL = URL(fileURLWithPath: path)
                proc.arguments = args
                proc.standardOutput = FileHandle.nullDevice
                proc.standardError = FileHandle.nullDevice
                do {
                    try proc.run()
                    proc.waitUntilExit()
                    if proc.terminationStatus == 0 {
                        continuation.resume(returning: ())
                    } else {
                        continuation.resume(throwing: NSError(domain: "SnapFind.Update", code: Int(proc.terminationStatus), userInfo: [NSLocalizedDescriptionKey: "命令执行失败"]))
                    }
                } catch {
                    continuation.resume(throwing: error)
                }
            }
        }
    }

    nonisolated private static func findAppBundle(in dir: URL) -> URL? {
        let fm = FileManager.default
        guard let enumerator = fm.enumerator(at: dir, includingPropertiesForKeys: [.isDirectoryKey], options: [.skipsHiddenFiles]) else {
            return nil
        }
        for case let url as URL in enumerator {
            if url.pathExtension.lowercased() == "app" {
                let exec = url.appendingPathComponent("Contents/MacOS/SnapFind")
                if fm.fileExists(atPath: exec.path) {
                    return url
                }
            }
        }
        return nil
    }

    nonisolated private static func scheduleSelfReplaceAndRelaunch(newApp: URL, targetApp: URL, cleanupDir: URL) throws {
        let pid = ProcessInfo.processInfo.processIdentifier
        let scriptURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("snapfind_apply_update_\(UUID().uuidString).sh")
        let script = """
        #!/bin/sh
        PID=\(pid)
        NEW_APP="\(newApp.path.replacingOccurrences(of: "\"", with: "\\\""))"
        TARGET_APP="\(targetApp.path.replacingOccurrences(of: "\"", with: "\\\""))"
        CLEANUP_DIR="\(cleanupDir.path.replacingOccurrences(of: "\"", with: "\\\""))"
        BACKUP_APP="${TARGET_APP}.old_backup"

        for i in $(seq 1 40); do
            if ! kill -0 "$PID" 2>/dev/null; then
                break
            fi
            sleep 0.15
        done

        rm -rf "$BACKUP_APP"
        if mv "$TARGET_APP" "$BACKUP_APP"; then
            if mv "$NEW_APP" "$TARGET_APP"; then
                rm -rf "$BACKUP_APP"
            else
                mv "$BACKUP_APP" "$TARGET_APP"
            fi
        fi
        open -n "$TARGET_APP"
        rm -rf "$CLEANUP_DIR"
        rm -f "$0"
        """
        try script.write(to: scriptURL, atomically: true, encoding: .utf8)
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/bin/sh")
        proc.arguments = [scriptURL.path]
        proc.standardOutput = FileHandle.nullDevice
        proc.standardError = FileHandle.nullDevice
        try proc.run()
    }
}
