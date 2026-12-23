import AppKit
import CryptoKit
import Foundation

struct ModelCatalogFile: Codable {
    let schemaVersion: Int
    let revision: String
    let source: String
    let primaryBase: String?
    let repoAPIFallback: String?
    let tiers: [ModelTierSpec]
    let packs: [LanguagePackSpec]
}

struct ModelFileSpec: Codable, Identifiable {
    let url: String
    let path: String
    let name: String
    let sha256: String
    let bytes: Int64
    let target: String?
    let mirrors: [String]?

    var id: String { name }
}

struct ModelTierSpec: Codable, Identifiable {
    let id: String
    let engine: String
    let nameZh: String
    let nameEn: String
    let distribution: String
    let files: [ModelFileSpec]

    var totalBytes: Int64 { files.reduce(0) { $0 + $1.bytes } }
    var uniqueKey: String { "\(engine)_\(id)" }
}

struct LanguagePackVariant: Codable {
    let files: [ModelFileSpec]
}

struct LanguagePackSpec: Codable, Identifiable {
    let id: String
    let nameZh: String
    let nameEn: String
    let coverageZh: String
    let coverageEn: String
    let distribution: String
    let rapid: LanguagePackVariant?
    let paddle: LanguagePackVariant?

    func files(for engine: OCREngineKind) -> [ModelFileSpec] {
        switch engine {
        case .paddleOCR:
            return paddle?.files ?? rapid?.files ?? []
        case .rapidOCR, .appleVision:
            return rapid?.files ?? []
        }
    }

    func totalBytes(for engine: OCREngineKind) -> Int64 {
        files(for: engine).reduce(0) { $0 + $1.bytes }
    }
}

struct ActiveDownloadTask: Identifiable {
    let id: String
    let title: String
    var progress: Double
    var statusText: String
    var isFailed: Bool = false
    var isCompleted: Bool = false
    var retryAction: (() -> Void)?
}

private struct ModelMirrorCandidate: Sendable {
    let label: String
    let url: String
}

private final class CurlProcessBox: @unchecked Sendable {
    private let lock = NSLock()
    private var process: Process?
    private var isCancelled = false

    func attach(_ proc: Process) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        if isCancelled { return false }
        process = proc
        return true
    }

    func cancel() {
        lock.lock()
        isCancelled = true
        let proc = process
        lock.unlock()
        if let proc, proc.isRunning {
            proc.terminate()
        }
    }

    var cancelled: Bool {
        lock.lock()
        defer { lock.unlock() }
        return isCancelled
    }
}

@MainActor
final class ModelDownloadManager {
    static let shared = ModelDownloadManager()
    var hasActiveDownloads: Bool { activeDownloads.contains { !$0.isCompleted && !$0.isFailed } }

    var catalog: ModelCatalogFile?
    var activeDownloads: [ActiveDownloadTask] = [] {
        didSet { onDownloadsChanged?() }
    }
    var installedKeys: Set<String> = [] {
        didSet { onInstalledKeysChanged?() }
    }
    var onInstalledKeysChanged: (() -> Void)?
    var onDownloadsChanged: (() -> Void)?

    private var runningTasks: [String: Task<Void, Never>] = [:]

    let appSupportRoot: URL = {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        let dir = base.appendingPathComponent("SnapFind", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }()

    var modelsRootDirectory: URL {
        let dir = appSupportRoot.appendingPathComponent("models", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    var pluginsRootDirectory: URL {
        let dir = appSupportRoot.appendingPathComponent("plugins", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    var onnxRuntimeDirectory: URL {
        let dir = appSupportRoot.appendingPathComponent("runtime", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    var onnxRuntimeDylibURL: URL {
        onnxRuntimeDirectory.appendingPathComponent("libonnxruntime.dylib")
    }

    static let onnxRuntimeDownloadTaskID = "runtime_onnxruntime_1_22_0"

    /// 检查 ONNX Runtime 动态库是否已按需下载（或已随旧版打包进 Frameworks）。
    var isOnnxRuntimeAvailable: Bool {
        let fm = FileManager.default
        if fm.fileExists(atPath: onnxRuntimeDylibURL.path) { return true }
        if let fw = Bundle.main.privateFrameworksURL {
            let path = fw.appendingPathComponent("libonnxruntime.dylib").path
            if fm.fileExists(atPath: path) { return true }
        }
        let fallback = Bundle.main.bundleURL
            .appendingPathComponent("Contents/Frameworks/libonnxruntime.dylib").path
        return fm.fileExists(atPath: fallback)
    }

    private func upsertTask(_ task: ActiveDownloadTask) {
        if let idx = activeDownloads.firstIndex(where: { $0.id == task.id }) {
            activeDownloads[idx] = task
        } else {
            activeDownloads.append(task)
        }
    }

    /// 在软件内按需下载官方 ONNX Runtime v1.22.0 (arm64)，仅提取真实动态库并去除隔离属性后签名。
    func downloadOnnxRuntimeIfNeeded(completion: (() -> Void)? = nil) {
        let taskID = Self.onnxRuntimeDownloadTaskID
        if isOnnxRuntimeAvailable { completion?(); return }
        if runningTasks[taskID] != nil { return }

        upsertTask(ActiveDownloadTask(
            id: taskID,
            title: "ONNX Runtime v1.22.0",
            progress: 0.08,
            statusText: L10n.t("正在下载 ONNX Runtime 运行库…", "Downloading ONNX Runtime…"),
            retryAction: { [weak self] in self?.downloadOnnxRuntimeIfNeeded() }
        ))

        let targetURL = onnxRuntimeDylibURL
        let runtimeDir = onnxRuntimeDirectory

        let task = Task { [weak self] in
            defer {
                Task { @MainActor in
                    self?.runningTasks.removeValue(forKey: taskID)
                }
            }
            let result: Result<Void, Error> = await Task.detached(priority: .utility) {
                let fm = FileManager.default
                let tmpDir = fm.temporaryDirectory.appendingPathComponent("snapfind-ort-\(UUID().uuidString)", isDirectory: true)
                try? fm.createDirectory(at: tmpDir, withIntermediateDirectories: true)
                defer { try? fm.removeItem(at: tmpDir) }

                let tgzURL = tmpDir.appendingPathComponent("ort.tgz")
                let dlURL = "https://github.com/microsoft/onnxruntime/releases/download/v1.22.0/onnxruntime-osx-arm64-1.22.0.tgz"

                let curl = Process()
                curl.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
                curl.arguments = [
                    "-fSL",
                    "--connect-timeout", "15",
                    "--max-time", "180",
                    "-A", "SnapFind-macOS/\(UpdateManager.appVersion)",
                    "-o", tgzURL.path,
                    dlURL
                ]
                let curlErr = Pipe()
                curl.standardError = curlErr
                do {
                    try curl.run()
                    curl.waitUntilExit()
                    guard curl.terminationStatus == 0 else {
                        let msg = String(data: curlErr.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        throw NSError(domain: "SnapFind.Runtime", code: Int(curl.terminationStatus), userInfo: [NSLocalizedDescriptionKey: msg.isEmpty ? "下载失败 (exit \(curl.terminationStatus))" : msg])
                    }
                } catch {
                    return .failure(error)
                }

                let tar = Process()
                tar.executableURL = URL(fileURLWithPath: "/usr/bin/tar")
                tar.arguments = ["-xzf", tgzURL.path, "-C", tmpDir.path]
                do {
                    try tar.run()
                    tar.waitUntilExit()
                    guard tar.terminationStatus == 0 else {
                        throw NSError(domain: "SnapFind.Runtime", code: 2, userInfo: [NSLocalizedDescriptionKey: "解压 ONNX Runtime 失败"])
                    }
                } catch {
                    return .failure(error)
                }

                // Find real libonnxruntime.1.22.0.dylib (strictly skip .dSYM!)
                guard let children = try? fm.contentsOfDirectory(at: tmpDir, includingPropertiesForKeys: nil),
                      let extracted = children.first(where: { $0.lastPathComponent.hasPrefix("onnxruntime-") }) else {
                    return .failure(NSError(domain: "SnapFind.Runtime", code: 3, userInfo: [NSLocalizedDescriptionKey: "未找到解压后的运行库目录"]))
                }
                let libDir = extracted.appendingPathComponent("lib")
                guard let libItems = try? fm.contentsOfDirectory(at: libDir, includingPropertiesForKeys: nil) else {
                    return .failure(NSError(domain: "SnapFind.Runtime", code: 4, userInfo: [NSLocalizedDescriptionKey: "未找到 lib 目录"]))
                }

                var dylibSource: URL? = libDir.appendingPathComponent("libonnxruntime.1.22.0.dylib")
                if !fm.fileExists(atPath: dylibSource!.path) {
                    dylibSource = libItems.first(where: {
                        let name = $0.lastPathComponent
                        return name.hasPrefix("libonnxruntime") && name.hasSuffix(".dylib") && !name.contains(".dSYM")
                    })
                }
                guard let src = dylibSource, fm.fileExists(atPath: src.path) else {
                    return .failure(NSError(domain: "SnapFind.Runtime", code: 5, userInfo: [NSLocalizedDescriptionKey: "包内未找到 libonnxruntime.dylib"]))
                }

                // Verify it's a real Mach-O dynamically linked shared library (not dSYM!)
                let fileCheck = Process()
                fileCheck.executableURL = URL(fileURLWithPath: "/usr/bin/file")
                fileCheck.arguments = ["-b", src.path]
                let fileOut = Pipe()
                fileCheck.standardOutput = fileOut
                try? fileCheck.run()
                let fileDesc = String(data: fileOut.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
                fileCheck.waitUntilExit()
                guard fileDesc.contains("dynamically linked shared library") else {
                    return .failure(NSError(domain: "SnapFind.Runtime", code: 6, userInfo: [NSLocalizedDescriptionKey: "动态库格式异常：\(fileDesc.trimmingCharacters(in: .whitespacesAndNewlines))"]))
                }

                try? fm.createDirectory(at: runtimeDir, withIntermediateDirectories: true)
                if fm.fileExists(atPath: targetURL.path) {
                    try? fm.removeItem(at: targetURL)
                }
                do {
                    try fm.copyItem(at: src, to: targetURL)
                    try? fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: targetURL.path)
                } catch {
                    return .failure(error)
                }

                // Strip quarantine xattr + ad-hoc codesign so macOS allows dlopen cleanly
                let xattr = Process()
                xattr.executableURL = URL(fileURLWithPath: "/usr/bin/xattr")
                xattr.arguments = ["-cr", targetURL.path]
                try? xattr.run()
                xattr.waitUntilExit()

                let sign = Process()
                sign.executableURL = URL(fileURLWithPath: "/usr/bin/codesign")
                sign.arguments = ["--force", "--sign", "-", targetURL.path]
                try? sign.run()
                sign.waitUntilExit()

                return .success(())
            }.value

            await MainActor.run {
                guard let self else { return }
                switch result {
                case .success:
                    self.activeDownloads.removeAll { $0.id == taskID }
                    self.refreshInstalledStatus()
                    self.onInstalledKeysChanged?()
                    if let completion {
                        completion()
                    } else {
                        DesktopToastController.shared.show(
                            title: L10n.t("ONNX Runtime 已就绪", "ONNX Runtime Ready"),
                            message: L10n.t("可选择下方 PP-OCRv6 模型开始使用", "Choose a PP-OCRv6 model below to begin")
                        )
                    }
                case .failure(let error):
                    self.upsertTask(ActiveDownloadTask(
                        id: taskID,
                        title: "ONNX Runtime v1.22.0",
                        progress: 0,
                        statusText: error.localizedDescription,
                        isFailed: true,
                        retryAction: { [weak self] in self?.downloadOnnxRuntimeIfNeeded() }
                    ))
                }
            }
        }
        runningTasks[taskID] = task
    }

    private init() {
        loadCatalog()
        refreshInstalledStatus()
    }

    func loadCatalog() {
        #if SWIFT_PACKAGE
        let url = Bundle.main.url(forResource: "modelpacks", withExtension: "json")
            ?? Bundle.module.url(forResource: "modelpacks", withExtension: "json")
        #else
        let url = Bundle.main.url(forResource: "modelpacks", withExtension: "json")
        #endif
        guard let url, let data = try? Data(contentsOf: url) else { return }
        catalog = try? JSONDecoder().decode(ModelCatalogFile.self, from: data)
    }

    /// 桌面截屏默认关闭方向分类（Cls），只需下载 det + rec + dict 三个核心文件。
    func requiredFiles(for spec: ModelTierSpec) -> [ModelFileSpec] {
        let filtered = spec.files.filter { !$0.name.lowercased().contains("cls") }
        return filtered.isEmpty ? spec.files : filtered
    }

    func tierDirectory(engine: OCREngineKind, tier: ModelTier) -> URL {
        modelsRootDirectory.appendingPathComponent("\(engine.rawValue)/\(tier.rawValue)", isDirectory: true)
    }

    func languagePackDirectory(packID: String, engine: OCREngineKind = .rapidOCR) -> URL {
        let resolved = engine == .appleVision ? OCREngineKind.rapidOCR : engine
        return modelsRootDirectory.appendingPathComponent("\(resolved.rawValue)/lang_\(packID)", isDirectory: true)
    }

    func tierTotalBytes(engine: OCREngineKind, tier: ModelTier) -> Int64 {
        guard let spec = catalog?.tiers.first(where: { $0.engine == engine.rawValue && $0.id == tier.rawValue }) else {
            return tier == .tiny ? 6_346_587 : 31_238_924
        }
        return requiredFiles(for: spec).reduce(0) { $0 + $1.bytes }
    }

    func tierKey(engine: OCREngineKind, tier: ModelTier) -> String {
        "\(engine.rawValue)_\(tier.rawValue)"
    }

    func activeDownload(for id: String) -> ActiveDownloadTask? {
        activeDownloads.first { $0.id == id }
    }

    func refreshInstalledStatus() {
        guard let catalog else { return }
        var installed = Set<String>()
        for tier in catalog.tiers {
            if areAllFilesPresent(requiredFiles(for: tier), subdir: "\(tier.engine)/\(tier.id)") {
                installed.insert(tier.uniqueKey)
            }
        }
        for pack in catalog.packs {
            for engine in [OCREngineKind.rapidOCR, OCREngineKind.paddleOCR] {
                let files = pack.files(for: engine)
                if !files.isEmpty && areAllFilesPresent(files, subdir: "\(engine.rawValue)/lang_\(pack.id)") {
                    installed.insert("pack_\(engine.rawValue)_\(pack.id)")
                }
            }
        }
        installedKeys = installed
    }

    private func areAllFilesPresent(_ files: [ModelFileSpec], subdir: String) -> Bool {
        let dir = modelsRootDirectory.appendingPathComponent(subdir, isDirectory: true)
        return files.allSatisfy { FileManager.default.fileExists(atPath: dir.appendingPathComponent($0.name).path) }
    }

    func isTierInstalled(engine: OCREngineKind, tier: ModelTier) -> Bool {
        if engine == .appleVision { return true }
        return installedKeys.contains("\(engine.rawValue)_\(tier.rawValue)")
    }

    func isPackInstalled(packID: String, engine: OCREngineKind) -> Bool {
        let resolved = engine == .appleVision ? OCREngineKind.rapidOCR : engine
        return installedKeys.contains("pack_\(resolved.rawValue)_\(packID)")
    }

    func installedPackCount(for engine: OCREngineKind) -> Int {
        guard let packs = catalog?.packs else { return 0 }
        return packs.filter { isPackInstalled(packID: $0.id, engine: engine) }.count
    }

    func downloadTier(engine: OCREngineKind, tier: ModelTier) {
        guard let spec = catalog?.tiers.first(where: { $0.engine == engine.rawValue && $0.id == tier.rawValue }) else {
            return
        }
        let runModelDownload: () -> Void = { [weak self] in
            guard let self else { return }
            self.startDownload(
                id: spec.uniqueKey,
                title: "PP-OCRv6 \(tier.rawValue)",
                files: self.requiredFiles(for: spec),
                subdir: "\(spec.engine)/\(spec.id)"
            )
        }
        if engine == .rapidOCR && !isOnnxRuntimeAvailable {
            downloadOnnxRuntimeIfNeeded(completion: runModelDownload)
        } else {
            runModelDownload()
        }
    }

    func removeTier(engine: OCREngineKind, tier: ModelTier) {
        guard engine != .appleVision else { return }
        let key = tierKey(engine: engine, tier: tier)
        cancelDownload(id: key)
        let dir = tierDirectory(engine: engine, tier: tier)
        try? FileManager.default.removeItem(at: dir)
        refreshInstalledStatus()
    }

    func downloadLanguagePack(_ pack: LanguagePackSpec, engine: OCREngineKind) {
        let resolved = engine == .appleVision ? OCREngineKind.rapidOCR : engine
        let files = pack.files(for: resolved)
        guard !files.isEmpty else { return }
        startDownload(
            id: "pack_\(resolved.rawValue)_\(pack.id)",
            title: "\(pack.nameZh) (\(resolved.shortName))",
            files: files,
            subdir: "\(resolved.rawValue)/lang_\(pack.id)"
        )
    }

    func removeLanguagePack(_ pack: LanguagePackSpec, engine: OCREngineKind) {
        let resolved = engine == .appleVision ? OCREngineKind.rapidOCR : engine
        let dir = modelsRootDirectory.appendingPathComponent("\(resolved.rawValue)/lang_\(pack.id)", isDirectory: true)
        try? FileManager.default.removeItem(at: dir)
        refreshInstalledStatus()
    }

    func cancelDownload(id: String) {
        runningTasks[id]?.cancel()
        runningTasks[id] = nil
        activeDownloads.removeAll { $0.id == id }
    }

    func dismissDownload(id: String) {
        activeDownloads.removeAll { $0.id == id }
    }

    func pushInfoToast(title: String, message: String) {
        let id = "info_\(UUID().uuidString)"
        activeDownloads.append(ActiveDownloadTask(id: id, title: title, progress: 1.0, statusText: message, isFailed: false, isCompleted: true))
        Task {
            try? await Task.sleep(nanoseconds: 2_400_000_000)
            activeDownloads.removeAll { $0.id == id }
        }
    }

    /// 构建多级自动兜底下载源：
    /// 1. 魔搭国内直链 (modelscope.cn resolve)
    /// 2. 魔搭国内 API (modelscope.cn repo API)
    /// 3. 魔搭国际直链 (modelscope.ai resolve)
    /// 4. 魔搭国际 API (modelscope.ai repo API)
    /// 5. 如有自定义 mirrors 字段一并追加
    private func candidateMirrors(for file: ModelFileSpec) -> [ModelMirrorCandidate] {
        var list: [ModelMirrorCandidate] = []
        var seen = Set<String>()

        func add(_ label: String, _ urlString: String) {
            let trimmed = urlString.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !trimmed.isEmpty, URL(string: trimmed) != nil, !seen.contains(trimmed) else { return }
            seen.insert(trimmed)
            list.append(ModelMirrorCandidate(label: label, url: trimmed))
        }

        let revision = catalog?.revision ?? "v3.10.0"
        let encodedPath = file.path.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) ?? file.path

        add(L10n.t("魔搭直链", "ModelScope CN"), file.url)

        if let apiBase = catalog?.repoAPIFallback, !apiBase.isEmpty {
            add(L10n.t("魔搭 API", "ModelScope API"), "\(apiBase)\(encodedPath)")
        } else {
            add(L10n.t("魔搭 API", "ModelScope API"), "https://www.modelscope.cn/api/v1/models/RapidAI/RapidOCR/repo?Revision=\(revision)&FilePath=\(encodedPath)")
        }

        add(L10n.t("国际直链", "ModelScope Global"), "https://modelscope.ai/models/RapidAI/RapidOCR/resolve/master/\(file.path)")
        add(L10n.t("国际 API", "Global API"), "https://modelscope.ai/api/v1/models/RapidAI/RapidOCR/repo?Revision=master&FilePath=\(encodedPath)")

        if let extra = file.mirrors {
            for (idx, m) in extra.enumerated() {
                add(L10n.t("备用镜像 \(idx + 1)", "Mirror \(idx + 1)"), m)
            }
        }
        return list
    }

    private func startDownload(id: String, title: String, files: [ModelFileSpec], subdir: String) {
        runningTasks[id]?.cancel()

        let retryClosure: () -> Void = { [weak self] in
            self?.startDownload(id: id, title: title, files: files, subdir: subdir)
        }

        if let idx = activeDownloads.firstIndex(where: { $0.id == id }) {
            activeDownloads[idx] = ActiveDownloadTask(id: id, title: title, progress: 0, statusText: L10n.t("正在连接…", "Connecting…"), retryAction: retryClosure)
        } else {
            activeDownloads.append(ActiveDownloadTask(id: id, title: title, progress: 0, statusText: L10n.t("正在连接…", "Connecting…"), retryAction: retryClosure))
        }

        let targetDir = modelsRootDirectory.appendingPathComponent(subdir, isDirectory: true)
        let totalBytes = max(1, files.reduce(Int64(0)) { $0 + $1.bytes })

        let task = Task {
            do {
                try FileManager.default.createDirectory(at: targetDir, withIntermediateDirectories: true)
                var completedBytes: Int64 = 0

                for (index, file) in files.enumerated() {
                    try Task.checkCancellation()
                    let dest = targetDir.appendingPathComponent(file.name)
                    if FileManager.default.fileExists(atPath: dest.path) {
                        completedBytes += file.bytes
                        updateProgress(id: id, progress: Double(completedBytes) / Double(totalBytes), status: L10n.t("已校验 \(index + 1)/\(files.count)", "Verified \(index + 1)/\(files.count)"))
                        continue
                    }

                    let mirrors = candidateMirrors(for: file)
                    guard !mirrors.isEmpty else {
                        throw NSError(domain: "SnapFind.Download", code: 2, userInfo: [NSLocalizedDescriptionKey: "无可用下载地址"])
                    }

                    let tmpFile = FileManager.default.temporaryDirectory
                        .appendingPathComponent("snapfind_dl_\(UUID().uuidString).part")
                    defer { try? FileManager.default.removeItem(at: tmpFile) }

                    var fileSucceeded = false
                    var lastMirrorError: Error?

                    for (mIdx, mirror) in mirrors.enumerated() {
                        try Task.checkCancellation()
                        try? FileManager.default.removeItem(at: tmpFile)

                        let statusPrefix = mIdx == 0
                            ? L10n.t("下载中 \(index + 1)/\(files.count)（\(mirror.label)）", "Downloading \(index + 1)/\(files.count) (\(mirror.label))")
                            : L10n.t("切换备用源 \(mIdx + 1)/\(mirrors.count)（\(mirror.label)）", "Fallback \(mIdx + 1)/\(mirrors.count) (\(mirror.label))")
                        updateProgress(id: id, progress: Double(completedBytes) / Double(totalBytes), status: statusPrefix)

                        do {
                            try await Self.downloadWithCurl(urlString: mirror.url, destination: tmpFile)
                            try Task.checkCancellation()

                            if file.sha256.count == 64 {
                                updateProgress(id: id, progress: Double(completedBytes) / Double(totalBytes), status: L10n.t("校验中 \(index + 1)/\(files.count)：\(file.name)", "Verifying \(index + 1)/\(files.count): \(file.name)"))
                                let digest = try await Self.streamedSHA256Hex(of: tmpFile)
                                try Task.checkCancellation()
                                if digest.lowercased() != file.sha256.lowercased() {
                                    throw NSError(domain: "SnapFind.Download", code: 3, userInfo: [NSLocalizedDescriptionKey: "文件 SHA-256 校验不匹配"])
                                }
                            }
                            fileSucceeded = true
                            break
                        } catch is CancellationError {
                            throw CancellationError()
                        } catch {
                            lastMirrorError = error
                            try? FileManager.default.removeItem(at: tmpFile)
                        }
                    }

                    guard fileSucceeded else {
                        let detail = lastMirrorError?.localizedDescription ?? "网络不可达"
                        throw NSError(
                            domain: "SnapFind.Download",
                            code: 4,
                            userInfo: [NSLocalizedDescriptionKey: "已尝试 \(mirrors.count) 个下载源均失败（\(detail)）"]
                        )
                    }

                    if FileManager.default.fileExists(atPath: dest.path) {
                        try FileManager.default.removeItem(at: dest)
                    }
                    try FileManager.default.moveItem(at: tmpFile, to: dest)
                    completedBytes += file.bytes
                    updateProgress(id: id, progress: Double(completedBytes) / Double(totalBytes), status: L10n.t("已完成 \(index + 1)/\(files.count)", "Completed \(index + 1)/\(files.count)"))
                }

                refreshInstalledStatus()
                markCompleted(id: id)
            } catch is CancellationError {
            } catch {
                markFailed(id: id, message: L10n.t("无法下载模型文件，请检查网络或切换下载源后重试。", "Couldn't download the model file. Check your connection or switch download sources, then try again."))
            }
            runningTasks[id] = nil
        }

        runningTasks[id] = task
    }

    /// 使用短生命周期 /usr/bin/curl 子进程下载，支持短超时与低速熔断以便快速切换备用源。
    nonisolated private static func downloadWithCurl(urlString: String, destination: URL) async throws {
        let box = CurlProcessBox()
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
                DispatchQueue.global(qos: .utility).async {
                    let proc = Process()
                    proc.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
                    proc.arguments = [
                        "-fL",
                        "-sS",
                        "--connect-timeout", "8",
                        "--speed-limit", "20480",
                        "--speed-time", "10",
                        "--max-time", "180",
                        "-A", "SnapFind-macOS/\(UpdateManager.appVersion)",
                        "-o", destination.path,
                        urlString
                    ]
                    proc.standardOutput = FileHandle.nullDevice
                    let errPipe = Pipe()
                    proc.standardError = errPipe

                    guard box.attach(proc) else {
                        continuation.resume(throwing: CancellationError())
                        return
                    }

                    do {
                        try proc.run()
                    } catch {
                        continuation.resume(throwing: error)
                        return
                    }

                    let errData = errPipe.fileHandleForReading.readDataToEndOfFile()
                    proc.waitUntilExit()

                    if box.cancelled || proc.terminationReason == .uncaughtSignal {
                        try? FileManager.default.removeItem(at: destination)
                        continuation.resume(throwing: CancellationError())
                        return
                    }

                    if proc.terminationStatus != 0 {
                        try? FileManager.default.removeItem(at: destination)
                        let errText = String(data: errData, encoding: .utf8)?
                            .trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let msg = errText.isEmpty ? "下载进程退出码 \(proc.terminationStatus)" : errText
                        continuation.resume(throwing: NSError(
                            domain: "SnapFind.Download",
                            code: Int(proc.terminationStatus),
                            userInfo: [NSLocalizedDescriptionKey: msg]
                        ))
                        return
                    }

                    continuation.resume(returning: ())
                }
            }
        } onCancel: {
            box.cancel()
        }
    }

    /// 以 64 KB 分块流式计算 SHA-256，避免将数十 MB 模型文件整体读入内存。
    nonisolated private static func streamedSHA256Hex(of fileURL: URL) async throws -> String {
        try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos: .utility).async {
                do {
                    let handle = try FileHandle(forReadingFrom: fileURL)
                    defer { try? handle.close() }
                    var hasher = SHA256()
                    let chunkSize = 64 * 1024
                    while true {
                        let chunk: Data? = try autoreleasepool {
                            try handle.read(upToCount: chunkSize)
                        }
                        guard let data = chunk, !data.isEmpty else { break }
                        hasher.update(data: data)
                    }
                    let digest = hasher.finalize().map { String(format: "%02x", $0) }.joined()
                    continuation.resume(returning: digest)
                } catch {
                    continuation.resume(throwing: error)
                }
            }
        }
    }

    private func updateProgress(id: String, progress: Double, status: String) {
        if let idx = activeDownloads.firstIndex(where: { $0.id == id }) {
            activeDownloads[idx].progress = min(0.99, max(0.0, progress))
            activeDownloads[idx].statusText = status
            activeDownloads[idx].isFailed = false
        }
    }

    private func markCompleted(id: String) {
        if let idx = activeDownloads.firstIndex(where: { $0.id == id }) {
            let title = activeDownloads[idx].title
            activeDownloads[idx].progress = 1.0
            activeDownloads[idx].statusText = L10n.t("校验通过，已就绪", "Verified & ready")
            activeDownloads[idx].isCompleted = true
            DesktopToastController.shared.show(title: title, message: L10n.t("校验通过，已就绪", "Verified & ready"))
        }
        Task {
            try? await Task.sleep(nanoseconds: 2_500_000_000)
            activeDownloads.removeAll { $0.id == id && $0.isCompleted }
        }
    }

    private func markFailed(id: String, message: String) {
        if let idx = activeDownloads.firstIndex(where: { $0.id == id }) {
            activeDownloads[idx].statusText = message
            activeDownloads[idx].isFailed = true
        }
    }

    func openModelsFolder() { NSWorkspace.shared.open(modelsRootDirectory) }
    func openConfigFolder() { NSWorkspace.shared.open(appSupportRoot) }
    func openPluginsFolder() { NSWorkspace.shared.open(pluginsRootDirectory) }

    static func formatBytes(_ bytes: Int64) -> String {
        String(format: "%.1f MB", Double(bytes) / 1_048_576.0)
    }
}
