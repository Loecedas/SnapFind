import AppKit
import Foundation
import Carbon

struct PluginTargetSpec: Decodable, Sendable {
    let runtime: String?
    let entry: String
}

enum PluginSettingValue: Decodable, Sendable {
    case bool(Bool)
    case int(Int)
    case double(Double)
    case string(String)
    case stringArray([String])

    init(from decoder: Decoder) throws {
        let c = try decoder.singleValueContainer()
        if let b = try? c.decode(Bool.self) { self = .bool(b) }
        else if let i = try? c.decode(Int.self) { self = .int(i) }
        else if let d = try? c.decode(Double.self) { self = .double(d) }
        else if let s = try? c.decode(String.self) { self = .string(s) }
        else if let a = try? c.decode([String].self) { self = .stringArray(a) }
        else { self = .string("") }
    }

    var anyValue: Any {
        switch self {
        case .bool(let v): return v
        case .int(let v): return v
        case .double(let v): return v
        case .string(let v): return v
        case .stringArray(let v): return v
        }
    }
}

struct PluginSettingDescriptor: Decodable, Sendable {
    let key: String
    let type: String
    let title: String?
    let titleEn: String?
    let label: String?
    let labelEn: String?
    let description: String?
    let descriptionEn: String?
    let actionId: String?
    let buttonStyle: String?
    let values: [String]?
    let valueLabels: [String]?
    let valueLabelsEn: [String]?
    let defaultValue: PluginSettingValue?
    let items: [PluginSettingDescriptor]?

    enum CodingKeys: String, CodingKey {
        case key, type, title, titleEn, label, labelEn, description, descriptionEn
        case actionId, buttonStyle, values, valueLabels, valueLabelsEn
        case defaultValue = "default"
        case items
    }

    @MainActor var displayTitle: String {
        if L10n.isEnglish {
            if let en = titleEn, !en.isEmpty { return en }
            if let en = labelEn, !en.isEmpty { return en }
        }
        if let zh = title, !zh.isEmpty { return zh }
        return label ?? key
    }

    @MainActor var displayLabel: String {
        if L10n.isEnglish, let en = labelEn, !en.isEmpty { return en }
        return label ?? displayTitle
    }

    @MainActor var displayDescription: String? {
        if L10n.isEnglish, let en = descriptionEn, !en.isEmpty { return en }
        return description
    }

    @MainActor var displayValueLabels: [String] {
        if L10n.isEnglish, let en = valueLabelsEn, !en.isEmpty { return en }
        if let zh = valueLabels, !zh.isEmpty { return zh }
        return values ?? []
    }
}

struct PluginHotkeyDeclaration: Decodable, Sendable {
    let id: String
    let `default`: String?
    let description: String?
    let descriptionEn: String?
}

struct PluginManifest: Decodable, Sendable {
    let id: String
    let name: String
    let nameEn: String?
    let version: String
    let description: String?
    let descriptionEn: String?
    let author: String?
    let apiVersion: Int?
    let entry: String?
    let entryType: String?
    let permissions: [String]?
    let features: [String]?
    let featuresEn: [String]?
    let capabilities: [String]?
    let targets: [String: PluginTargetSpec]?
    let hotkeys: [PluginHotkeyDeclaration]?
    let settings: [PluginSettingDescriptor]?
}

enum PluginRuntimeKind: Equatable, Sendable {
    case universalJS(entry: String)
    case macOSNative(entry: String)
    case windowsOnly(entry: String)
    case invalid(reason: String)

    var isRunnableOnMacOS: Bool {
        switch self {
        case .universalJS, .macOSNative:
            return true
        case .windowsOnly, .invalid:
            return false
        }
    }
}

struct InstalledPlugin: Identifiable, Sendable {
    let id: String
    let manifest: PluginManifest
    let directoryURL: URL
    let runtimeKind: PluginRuntimeKind
    var isEnabled: Bool
    let packageSizeBytes: Int64
    var latestRemoteVersion: String?
    var latestDownloadURL: String?

    var isRunnableOnMacOS: Bool { runtimeKind.isRunnableOnMacOS }

    @MainActor var displayName: String {
        if L10n.isEnglish, let en = manifest.nameEn, !en.isEmpty {
            return en
        }
        return manifest.name
    }

    @MainActor var displayDescription: String {
        if L10n.isEnglish, let en = manifest.descriptionEn, !en.isEmpty {
            return en
        }
        return manifest.description ?? ""
    }

    @MainActor var displayFeatures: [String] {
        if L10n.isEnglish, let en = manifest.featuresEn, !en.isEmpty {
            return en
        }
        return manifest.features ?? []
    }

    var hasUpdate: Bool {
        guard let remote = latestRemoteVersion, !remote.isEmpty else { return false }
        return PluginManager.compareVersions(remote, isGreaterThan: manifest.version)
    }

    var formattedSize: String {
        if packageSizeBytes < 1024 {
            return "\(packageSizeBytes) B"
        } else if packageSizeBytes < 1024 * 1024 {
            return String(format: "%.1f KB", Double(packageSizeBytes) / 1024.0)
        } else {
            return String(format: "%.1f MB", Double(packageSizeBytes) / (1024.0 * 1024.0))
        }
    }
}

struct PluginUiDirective: Sendable {
    let pluginId: String
    let pluginName: String
    let type: String
    let title: String
    let body: String
    let copyable: Bool
}

enum PluginImportError: LocalizedError {
    case unsupportedFormat
    case unzipFailed(String)
    case unsafeArchivePath
    case manifestNotFound
    case invalidManifest(String)
    case invalidPluginId(String)

    var errorDescription: String? {
        let isEn = UserDefaults.standard.string(forKey: "uiLanguage") == "English"
        switch self {
        case .unsupportedFormat:
            return isEn ? "Only .sfplugin or .zip extension packages are supported." : "仅支持导入 .sfplugin 或 .zip 格式的扩展插件包。"
        case .unzipFailed(let detail):
            return (isEn ? "Failed to extract extension archive: " : "解压扩展插件包失败：") + detail
        case .unsafeArchivePath:
            return isEn ? "Extension archive contains unsafe paths and was blocked." : "扩展插件包包含不安全的路径（已拦截）。"
        case .manifestNotFound:
            return isEn ? "plugin.json manifest was not found in the archive." : "扩展插件包内未找到 plugin.json 清单文件。"
        case .invalidManifest(let detail):
            return (isEn ? "Failed to parse plugin.json: " : "plugin.json 解析失败：") + detail
        case .invalidPluginId(let id):
            return isEn ? "Invalid extension ID: \(id)" : "扩展插件 ID 无效：\(id)"
        }
    }
}

@MainActor
final class PluginManager {
    static let shared = PluginManager()

    private let enabledDefaultsKey = "snapfind.plugins.enabled.v1"
    private var remoteVersions: [String: (version: String, url: String)] = [:]

    private(set) var plugins: [InstalledPlugin] = []
    private(set) var isCheckingUpdates: Bool = false
    var lastStatusMessage: String = ""
    var onStateChanged: (() -> Void)?

    var pluginsRootURL: URL {
        ModelDownloadManager.shared.pluginsRootDirectory
    }

    var loadedCount: Int { plugins.count }
    var enabledCount: Int { plugins.filter { $0.isEnabled && $0.isRunnableOnMacOS }.count }
    var compatibleCount: Int { plugins.filter { $0.isRunnableOnMacOS }.count }

    private init() {
        reload()
    }

    func reload() {
        let fm = FileManager.default
        let root = pluginsRootURL
        let enabledMap = loadEnabledMap()

        guard let entries = try? fm.contentsOfDirectory(
            at: root,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        ) else {
            plugins = []
            onStateChanged?()
            return
        }

        var loaded: [InstalledPlugin] = []
        for dir in entries {
            var isDir: ObjCBool = false
            guard fm.fileExists(atPath: dir.path, isDirectory: &isDir), isDir.boolValue else { continue }
            let manifestURL = dir.appendingPathComponent("plugin.json")
            guard fm.fileExists(atPath: manifestURL.path),
                  let data = try? Data(contentsOf: manifestURL),
                  let manifest = try? JSONDecoder().decode(PluginManifest.self, from: data) else {
                continue
            }

            let runtime = detectRuntime(manifest: manifest, directory: dir)
            let storedEnabled = enabledMap[manifest.id]
            let isEnabled = runtime.isRunnableOnMacOS ? (storedEnabled ?? true) : false
            let size = directorySizeBytes(dir)
            let remote = remoteVersions[manifest.id]

            loaded.append(InstalledPlugin(
                id: manifest.id,
                manifest: manifest,
                directoryURL: dir,
                runtimeKind: runtime,
                isEnabled: isEnabled,
                packageSizeBytes: size,
                latestRemoteVersion: remote?.version,
                latestDownloadURL: remote?.url
            ))
        }

        loaded.sort { lhs, rhs in
            if lhs.isRunnableOnMacOS != rhs.isRunnableOnMacOS {
                return lhs.isRunnableOnMacOS
            }
            return lhs.displayName.localizedCaseInsensitiveCompare(rhs.displayName) == .orderedAscending
        }

        plugins = loaded
        syncHotKeys()
        onStateChanged?()
    }

    func setEnabled(_ id: String, enabled: Bool) {
        guard let idx = plugins.firstIndex(where: { $0.id == id }) else { return }
        guard plugins[idx].isRunnableOnMacOS else { return }
        var map = loadEnabledMap()
        map[id] = enabled
        saveEnabledMap(map)
        plugins[idx].isEnabled = enabled
        if !enabled {
            PluginHostRuntime.shared.stopProcess(for: id)
        }
        syncHotKeys()
        onStateChanged?()
    }

    func remove(id: String) throws {
        PluginHostRuntime.shared.stopProcess(for: id)
        if let plugin = plugins.first(where: { $0.id == id }) {
            try FileManager.default.removeItem(at: plugin.directoryURL)
        }
        var map = loadEnabledMap()
        map.removeValue(forKey: id)
        saveEnabledMap(map)
        lastStatusMessage = L10n.t("已移除扩展插件 \(id)", "Removed extension \(id)")
        reload()
    }

    @discardableResult
    func importPackage(from url: URL) throws -> InstalledPlugin {
        let ext = url.pathExtension.lowercased()
        guard ext == "zip" || ext == "sfplugin" else {
            throw PluginImportError.unsupportedFormat
        }

        let fm = FileManager.default
        let tempRoot = fm.temporaryDirectory.appendingPathComponent("snapfind-plugin-import-\(UUID().uuidString)", isDirectory: true)
        try fm.createDirectory(at: tempRoot, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: tempRoot) }

        let listResult = runSyncProcess(
            executable: "/usr/bin/unzip",
            arguments: ["-Z1", url.path]
        )
        guard listResult.status == 0 else {
            throw PluginImportError.unzipFailed(listResult.stderr.isEmpty ? "exit \(listResult.status)" : listResult.stderr)
        }
        let archiveEntries = listResult.stdout.components(separatedBy: .newlines).filter { !$0.isEmpty }
        for entry in archiveEntries {
            if entry.hasPrefix("/") || entry.contains("..") {
                throw PluginImportError.unsafeArchivePath
            }
        }

        let unzipResult = runSyncProcess(
            executable: "/usr/bin/unzip",
            arguments: ["-qq", "-o", url.path, "-d", tempRoot.path]
        )
        guard unzipResult.status == 0 else {
            throw PluginImportError.unzipFailed(unzipResult.stderr.isEmpty ? "exit \(unzipResult.status)" : unzipResult.stderr)
        }

        let sourceDir = try locatePluginRoot(in: tempRoot)
        let manifestURL = sourceDir.appendingPathComponent("plugin.json")
        let data = try Data(contentsOf: manifestURL)
        let manifest: PluginManifest
        do {
            manifest = try JSONDecoder().decode(PluginManifest.self, from: data)
        } catch {
            throw PluginImportError.invalidManifest(error.localizedDescription)
        }

        let allowedIdChars = CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-")
        guard !manifest.id.isEmpty,
              manifest.id.unicodeScalars.allSatisfy({ allowedIdChars.contains($0) }),
              !manifest.id.contains("..") else {
            throw PluginImportError.invalidPluginId(manifest.id)
        }

        let destinationDir = pluginsRootURL.appendingPathComponent(manifest.id, isDirectory: true)
        PluginHostRuntime.shared.stopProcess(for: manifest.id)
        if fm.fileExists(atPath: destinationDir.path) {
            try fm.removeItem(at: destinationDir)
        }
        try fm.copyItem(at: sourceDir, to: destinationDir)

        let runtime = detectRuntime(manifest: manifest, directory: destinationDir)
        if case .macOSNative(let relPath) = runtime {
            let binURL = destinationDir.appendingPathComponent(relPath)
            try? fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: binURL.path)
        }

        var map = loadEnabledMap()
        map[manifest.id] = runtime.isRunnableOnMacOS
        saveEnabledMap(map)

        if runtime.isRunnableOnMacOS {
            lastStatusMessage = L10n.t("已导入并启用「\(manifest.name)」v\(manifest.version)", "Imported and enabled \"\(manifest.name)\" v\(manifest.version)")
        } else {
            lastStatusMessage = L10n.t("已导入「\(manifest.name)」v\(manifest.version)（仅含 Windows .dll，暂无法在 macOS 运行）", "Imported \"\(manifest.name)\" v\(manifest.version) (Windows .dll only, not runnable on macOS yet)")
        }

        reload()
        guard let installed = plugins.first(where: { $0.id == manifest.id }) else {
            throw PluginImportError.manifestNotFound
        }
        return installed
    }

    func checkUpdates() {
        guard !isCheckingUpdates else { return }
        guard !plugins.isEmpty else {
            lastStatusMessage = L10n.t("暂无已安装的扩展插件可检查", "No installed extensions to check")
            onStateChanged?()
            return
        }

        isCheckingUpdates = true
        lastStatusMessage = L10n.t("正在检查 Loecedas/SnapFind.Plugin 更新…", "Checking Loecedas/SnapFind.Plugin releases…")
        onStateChanged?()

        let installedSnapshot = plugins
        Task.detached(priority: .utility) {
            let apiURL = "https://api.github.com/repos/Loecedas/SnapFind.Plugin/releases/latest"
            let proc = Process()
            proc.executableURL = URL(fileURLWithPath: "/usr/bin/curl")
            proc.arguments = [
                "-fsSL",
                "--connect-timeout", "8",
                "--max-time", "15",
                "-H", "Accept: application/vnd.github+json",
                "-A", "SnapFind-macOS/\(UpdateManager.appVersion)",
                apiURL
            ]
            let outPipe = Pipe()
            let errPipe = Pipe()
            proc.standardOutput = outPipe
            proc.standardError = errPipe

            var parsedRemote: [String: (version: String, url: String)] = [:]
            var fetchError: String? = nil

            do {
                try proc.run()
                let data = outPipe.fileHandleForReading.readDataToEndOfFile()
                let errData = errPipe.fileHandleForReading.readDataToEndOfFile()
                proc.waitUntilExit()
                if proc.terminationStatus == 0,
                   let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                   let assets = json["assets"] as? [[String: Any]] {
                    for asset in assets {
                        guard let name = asset["name"] as? String,
                              let dl = asset["browser_download_url"] as? String else { continue }
                        if let parsed = PluginManager.parseReleaseAssetName(name) {
                            parsedRemote[parsed.pluginId] = (parsed.version, dl)
                        }
                    }
                } else {
                    let errStr = String(data: errData, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                    fetchError = errStr.isEmpty ? "HTTP / curl error (\(proc.terminationStatus))" : errStr
                }
            } catch {
                fetchError = error.localizedDescription
            }

            let finalRemote = parsedRemote
            let hasError = fetchError != nil
            await MainActor.run {
                let manager = PluginManager.shared
                manager.isCheckingUpdates = false
                if hasError {
                    manager.lastStatusMessage = L10n.t("无法检查扩展插件更新，请检查网络后重试。", "Couldn't check for extension updates. Check your connection and try again.")
                    manager.onStateChanged?()
                    return
                }

                manager.remoteVersions = finalRemote
                var updatableCount = 0
                for plugin in installedSnapshot {
                    if let remote = finalRemote[plugin.id],
                       PluginManager.compareVersions(remote.version, isGreaterThan: plugin.manifest.version) {
                        updatableCount += 1
                    }
                }

                if updatableCount > 0 {
                    manager.lastStatusMessage = updatableCount == 1
                        ? L10n.t("发现 1 个扩展插件有可用更新", "1 extension update available")
                        : L10n.t("发现 \(updatableCount) 个扩展插件有可用更新", "\(updatableCount) extension updates available")
                } else if installedSnapshot.count == 1 {
                    manager.lastStatusMessage = L10n.t("已安装的 1 个扩展插件为最新版本", "1 installed extension is up to date")
                } else {
                    manager.lastStatusMessage = L10n.t("已安装的 \(installedSnapshot.count) 个扩展插件均为最新版本", "All \(installedSnapshot.count) installed extensions are up to date")
                }
                manager.reload()
            }
        }
    }

    nonisolated static func parseReleaseAssetName(_ name: String) -> (pluginId: String, version: String)? {
        let lower = name.lowercased()
        guard lower.hasSuffix(".zip") || lower.hasSuffix(".sfplugin") else { return nil }
        let stem: String
        if lower.hasSuffix(".sfplugin") {
            stem = String(name.dropLast(".sfplugin".count))
        } else {
            stem = String(name.dropLast(".zip".count))
        }
        guard let range = stem.range(of: "_v", options: .backwards) else { return nil }
        let pluginId = String(stem[..<range.lowerBound])
        let version = String(stem[range.upperBound...])
        guard !pluginId.isEmpty, !version.isEmpty else { return nil }
        return (pluginId, version)
    }

    nonisolated static func compareVersions(_ lhs: String, isGreaterThan rhs: String) -> Bool {
        let lParts = lhs.trimmingCharacters(in: CharacterSet(charactersIn: "vV ")).split(separator: ".").map { Int($0) ?? 0 }
        let rParts = rhs.trimmingCharacters(in: CharacterSet(charactersIn: "vV ")).split(separator: ".").map { Int($0) ?? 0 }
        let count = max(lParts.count, rParts.count)
        for i in 0..<count {
            let l = i < lParts.count ? lParts[i] : 0
            let r = i < rParts.count ? rParts[i] : 0
            if l != r { return l > r }
        }
        return false
    }

    private func detectRuntime(manifest: PluginManifest, directory: URL) -> PluginRuntimeKind {
        let fm = FileManager.default

        if let targets = manifest.targets {
            if let jsTarget = targets["universal-js"] {
                let fullPath = directory.appendingPathComponent(jsTarget.entry).path
                if fm.fileExists(atPath: fullPath) {
                    return .universalJS(entry: jsTarget.entry)
                }
            }
            if let armTarget = targets["osx-arm64"] ?? targets["osx-universal"] {
                let fullPath = directory.appendingPathComponent(armTarget.entry).path
                if fm.fileExists(atPath: fullPath) {
                    return .macOSNative(entry: armTarget.entry)
                }
            }
        }

        if let entry = manifest.entry, !entry.isEmpty {
            let lower = entry.lowercased()
            let fullPath = directory.appendingPathComponent(entry).path
            if lower.hasSuffix(".js") && fm.fileExists(atPath: fullPath) {
                return .universalJS(entry: entry)
            }
            if lower.hasSuffix(".dll") {
                return .windowsOnly(entry: entry)
            }
        }

        if let targets = manifest.targets, let win = targets["win-x64"] {
            return .windowsOnly(entry: win.entry)
        }

        return .invalid(reason: L10n.t("未找到适配 macOS 的入口文件", "No macOS-compatible entry file found"))
    }

    private func locatePluginRoot(in tempRoot: URL) throws -> URL {
        let fm = FileManager.default
        let rootManifest = tempRoot.appendingPathComponent("plugin.json")
        if fm.fileExists(atPath: rootManifest.path) {
            return tempRoot
        }

        let children = (try? fm.contentsOfDirectory(
            at: tempRoot,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        )) ?? []
        let filtered = children.filter { $0.lastPathComponent != "__MACOSX" }
        for dir in filtered {
            var isDir: ObjCBool = false
            if fm.fileExists(atPath: dir.path, isDirectory: &isDir), isDir.boolValue {
                if fm.fileExists(atPath: dir.appendingPathComponent("plugin.json").path) {
                    return dir
                }
            }
        }
        throw PluginImportError.manifestNotFound
    }

    private func directorySizeBytes(_ url: URL) -> Int64 {
        let fm = FileManager.default
        guard let enumerator = fm.enumerator(at: url, includingPropertiesForKeys: [.fileSizeKey], options: [.skipsHiddenFiles]) else {
            return 0
        }
        var total: Int64 = 0
        for case let fileURL as URL in enumerator {
            if let values = try? fileURL.resourceValues(forKeys: [.fileSizeKey]),
               let size = values.fileSize {
                total += Int64(size)
            }
        }
        return total
    }

    private func loadEnabledMap() -> [String: Bool] {
        UserDefaults.standard.dictionary(forKey: enabledDefaultsKey) as? [String: Bool] ?? [:]
    }

    private func saveEnabledMap(_ map: [String: Bool]) {
        UserDefaults.standard.set(map, forKey: enabledDefaultsKey)
    }

    private func settingsDefaultsKey(for pluginId: String) -> String {
        "snapfind.plugin.settings.v1.\(pluginId)"
    }

    func loadSettings(for pluginId: String, schema: [PluginSettingDescriptor]?) -> [String: Any] {
        var result: [String: Any] = [:]
        func collectDefaults(_ list: [PluginSettingDescriptor]) {
            for item in list {
                if let sub = item.items, !sub.isEmpty {
                    collectDefaults(sub)
                } else if let def = item.defaultValue {
                    result[item.key] = def.anyValue
                }
            }
        }
        if let schema { collectDefaults(schema) }
        if let saved = UserDefaults.standard.dictionary(forKey: settingsDefaultsKey(for: pluginId)) {
            for (k, v) in saved { result[k] = v }
        }
        return result
    }

    func saveSetting(pluginId: String, key: String, value: Any) {
        let storageKey = settingsDefaultsKey(for: pluginId)
        var current = UserDefaults.standard.dictionary(forKey: storageKey) ?? [:]
        current[key] = value
        UserDefaults.standard.set(current, forKey: storageKey)
    }

    func loadPluginHotKey(pluginId: String, key: String, fallback: String) -> HotKeyBinding {
        let dataKey = "snapfind.plugin.hotkey.v1.\(pluginId).\(key)"
        if let data = UserDefaults.standard.data(forKey: dataKey),
           let decoded = try? JSONDecoder().decode(HotKeyBinding.self, from: data) {
            return decoded
        }
        return HotKeyBinding.from(descriptor: fallback)
    }

    func savePluginHotKey(pluginId: String, key: String, binding: HotKeyBinding?) {
        let dataKey = "snapfind.plugin.hotkey.v1.\(pluginId).\(key)"
        if let binding, let data = try? JSONEncoder().encode(binding) {
            UserDefaults.standard.set(data, forKey: dataKey)
            saveSetting(pluginId: pluginId, key: key, value: binding.display)
        } else {
            UserDefaults.standard.removeObject(forKey: dataKey)
        }
        syncHotKeys()
    }

    func syncHotKeys() {
        var entries: [PluginHotKeyEntry] = []
        for plugin in plugins where plugin.isEnabled && plugin.isRunnableOnMacOS {
            var seen = Set<String>()
            func appendHotKey(commandId: String, fallback: String) {
                guard !seen.contains(commandId) else { return }
                let binding = loadPluginHotKey(pluginId: plugin.id, key: commandId, fallback: fallback)
                if !binding.isEmpty {
                    seen.insert(commandId)
                    entries.append(PluginHotKeyEntry(pluginId: plugin.id, commandId: commandId, binding: binding))
                }
            }
            if let list = plugin.manifest.hotkeys {
                for hk in list {
                    appendHotKey(commandId: hk.id, fallback: hk.default ?? "")
                }
            }
            if let schema = plugin.manifest.settings {
                for item in schema {
                    if item.type.lowercased() == "hotkey" {
                        let defStr = (item.defaultValue?.anyValue as? String) ?? ""
                        appendHotKey(commandId: item.key, fallback: defStr)
                    } else if let subs = item.items {
                        for sub in subs where sub.type.lowercased() == "hotkey" {
                            let defStr = (sub.defaultValue?.anyValue as? String) ?? ""
                            appendHotKey(commandId: sub.key, fallback: defStr)
                        }
                    }
                }
            }
        }
        if let data = try? JSONEncoder().encode(entries) {
            UserDefaults.standard.set(data, forKey: "snapfind.plugin.activeHotKeys.v1")
        }
        HotKeyManager.shared.registerPluginHotKeys(entries)
        DistributedNotificationCenter.default().postNotificationName(
            TrayIPC.settingsChangedNotification,
            object: nil,
            userInfo: nil,
            deliverImmediately: true
        )
    }

    private func runSyncProcess(executable: String, arguments: [String]) -> (status: Int32, stdout: String, stderr: String) {
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: executable)
        proc.arguments = arguments
        let outPipe = Pipe()
        let errPipe = Pipe()
        proc.standardOutput = outPipe
        proc.standardError = errPipe
        do {
            try proc.run()
            let outData = outPipe.fileHandleForReading.readDataToEndOfFile()
            let errData = errPipe.fileHandleForReading.readDataToEndOfFile()
            proc.waitUntilExit()
            return (
                proc.terminationStatus,
                String(data: outData, encoding: .utf8) ?? "",
                String(data: errData, encoding: .utf8) ?? ""
            )
        } catch {
            return (-1, "", error.localizedDescription)
        }
    }
}

/// 跨平台插件宿主运行时（仅在 --ui-worker 内按需激活，不驻留托盘壳进程）。
/// - `universal-js`: macOS 原生 JavaScriptCore，支持 `host.httpFetch`
/// - `osx-arm64`: stdin/stdout JSON-RPC 2.0 独立子进程，10 秒无请求自动退出
@MainActor
final class PluginHostRuntime {
    static let shared = PluginHostRuntime()

    private var nativeProcesses: [String: NativePluginSession] = [:]

    private init() {}

    var hasActiveProcesses: Bool {
        nativeProcesses.values.contains { $0.isRunning }
    }

    func stopProcess(for pluginId: String) {
        nativeProcesses[pluginId]?.terminate()
        nativeProcesses.removeValue(forKey: pluginId)
    }

    func shutdownAll() {
        for session in nativeProcesses.values {
            session.terminate()
        }
        nativeProcesses.removeAll()
    }

    func runOnOCRText(_ text: String) async -> [PluginUiDirective] {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return [] }

        let runnable = PluginManager.shared.plugins.filter { $0.isEnabled && $0.isRunnableOnMacOS }
        guard !runnable.isEmpty else { return [] }

        var allDirectives: [PluginUiDirective] = []
        for plugin in runnable {
            let settings = PluginManager.shared.loadSettings(for: plugin.id, schema: plugin.manifest.settings)
            switch plugin.runtimeKind {
            case .universalJS(let entry):
                let scriptURL = plugin.directoryURL.appendingPathComponent(entry)
                let directives = await runUniversalJS(
                    pluginId: plugin.id,
                    pluginName: plugin.displayName,
                    scriptURL: scriptURL,
                    method: "result.onText",
                    params: ["text": trimmed, "locale": L10n.isEnglish ? "en-US" : "zh-CN", "settings": settings]
                )
                allDirectives.append(contentsOf: directives)
            case .macOSNative(let entry):
                let binURL = plugin.directoryURL.appendingPathComponent(entry)
                let session = nativeProcesses[plugin.id] ?? {
                    let s = NativePluginSession(pluginId: plugin.id, binaryURL: binURL)
                    nativeProcesses[plugin.id] = s
                    return s
                }()
                let directives = await session.sendResultOnText(
                    pluginName: plugin.displayName,
                    text: trimmed,
                    settings: settings
                )
                allDirectives.append(contentsOf: directives)
            case .windowsOnly, .invalid:
                continue
            }
        }
        return allDirectives
    }

    func runAction(for plugin: InstalledPlugin, actionId: String) async -> [PluginUiDirective] {
        let settings = PluginManager.shared.loadSettings(for: plugin.id, schema: plugin.manifest.settings)
        switch plugin.runtimeKind {
        case .macOSNative(let entry):
            let binURL = plugin.directoryURL.appendingPathComponent(entry)
            let session = nativeProcesses[plugin.id] ?? {
                let s = NativePluginSession(pluginId: plugin.id, binaryURL: binURL)
                nativeProcesses[plugin.id] = s
                return s
            }()
            return await session.sendMethod(
                "result.action",
                pluginName: plugin.displayName,
                params: ["actionId": actionId, "settings": settings]
            )
        default:
            return []
        }
    }

    func invokeCommand(pluginId: String, commandId: String) async -> (pluginName: String, directives: [PluginUiDirective]) {
        guard let plugin = PluginManager.shared.plugins.first(where: { $0.id == pluginId }),
              plugin.isEnabled, plugin.isRunnableOnMacOS else {
            return (pluginId, [])
        }
        let settings = PluginManager.shared.loadSettings(for: plugin.id, schema: plugin.manifest.settings)
        let clipText = NSPasteboard.general.string(forType: .string) ?? ""
        let locale = L10n.isEnglish ? "en-US" : "zh-CN"
        let params: [String: Any] = [
            "commandId": commandId,
            "clipboardText": clipText,
            "selectedText": clipText,
            "locale": locale,
            "settings": settings
        ]

        switch plugin.runtimeKind {
        case .universalJS(let entry):
            let scriptURL = plugin.directoryURL.appendingPathComponent(entry)
            let directives = await runUniversalJS(
                pluginId: plugin.id,
                pluginName: plugin.displayName,
                scriptURL: scriptURL,
                method: "command.invoke",
                params: params
            )
            return (plugin.displayName, directives)
        case .macOSNative(let entry):
            let binURL = plugin.directoryURL.appendingPathComponent(entry)
            let session = nativeProcesses[plugin.id] ?? {
                let s = NativePluginSession(pluginId: plugin.id, binaryURL: binURL)
                nativeProcesses[plugin.id] = s
                return s
            }()
            let directives = await session.sendMethod("command.invoke", pluginName: plugin.displayName, params: params)
            return (plugin.displayName, directives)
        case .windowsOnly, .invalid:
            return (plugin.displayName, [])
        }
    }

    private func runUniversalJS(
        pluginId: String,
        pluginName: String,
        scriptURL: URL,
        method: String,
        params: [String: Any]
    ) async -> [PluginUiDirective] {
        let methodName = method
        let paramsObj = params
        return await withCheckedContinuation { continuation in
            DispatchQueue.global(qos: .userInitiated).async {
                guard let source = try? String(contentsOf: scriptURL, encoding: .utf8) else {
                    continuation.resume(returning: [])
                    return
                }

                let requestObj: [String: Any] = [
                    "jsonrpc": "2.0",
                    "id": 1,
                    "method": methodName,
                    "params": paramsObj
                ]
                guard let reqData = try? JSONSerialization.data(withJSONObject: requestObj),
                      let reqJson = String(data: reqData, encoding: .utf8) else {
                    continuation.resume(returning: [])
                    return
                }

                // Execute inside an isolated ephemeral `/usr/bin/osascript -l JavaScript` process
                // so neither SnapFind nor SnapFindUI ever links JavaScriptCore.framework (~30 MB RAM saved).
                let fm = FileManager.default
                let tempScript = fm.temporaryDirectory.appendingPathComponent("snapfind-js-\(UUID().uuidString).js")
                let tempReq = fm.temporaryDirectory.appendingPathComponent("snapfind-req-\(UUID().uuidString).json")
                defer {
                    try? fm.removeItem(at: tempScript)
                    try? fm.removeItem(at: tempReq)
                }

                let wrapper = """
                ObjC.import('Foundation');
                var __app = Application.currentApplication();
                __app.includeStandardAdditions = true;
                var host = {
                    httpFetch: function(url, optionsJson) {
                        try {
                            var u = String(url || '').toLowerCase(); if (u.indexOf('http://') !== 0 && u.indexOf('https://') !== 0) {
                                return JSON.stringify({ ok: false, status: 0, body: '', error: 'invalid_url' });
                            }
                            var opts = optionsJson ? JSON.parse(optionsJson) : {};
                            var method = (opts.method || 'GET').toUpperCase();
                            var parts = ['/usr/bin/curl', '-sS', '--connect-timeout', '5', '--max-time', '8', '-X', method, '-A', 'SnapFind-PluginHost/\(UpdateManager.appVersion)'];
                            if (opts.headers) {
                                for (var k in opts.headers) {
                                    parts.push('-H', k + ': ' + opts.headers[k]);
                                }
                            }
                            if (opts.body !== undefined && opts.body !== null) {
                                parts.push('--data-raw', String(opts.body));
                            }
                            parts.push(String(url));
                            var cmd = parts.map(function(a) { return "'" + String(a).split("'").join("'\"'\"'") + "'"; }).join(' ');
                            var out = __app.doShellScript(cmd);
                            return JSON.stringify({ ok: true, status: 200, body: out });
                        } catch (e) {
                            return JSON.stringify({ ok: false, status: 0, body: '', error: String(e) });
                        }
                    }
                };
                \(source)
                function run(argv) {
                    var reqPath = argv[0];
                    var ns = $.NSString.stringWithContentsOfFileEncodingError(reqPath, $.NSUTF8StringEncoding, null);
                    var reqJson = ObjC.unwrap(ns);
                    var req = JSON.parse(reqJson);
                    var res = null;
                    if (typeof handleRpc === 'function') {
                        res = handleRpc(reqJson);
                    } else if (typeof onResultText === 'function') {
                        res = onResultText(req.params.text);
                    }
                    if (res === undefined || res === null) return '';
                    return (typeof res === 'string') ? res : JSON.stringify(res);
                }
                """

                do {
                    try wrapper.write(to: tempScript, atomically: true, encoding: .utf8)
                    try reqJson.write(to: tempReq, atomically: true, encoding: .utf8)
                } catch {
                    continuation.resume(returning: [])
                    return
                }

                let proc = Process()
                proc.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
                proc.arguments = ["-l", "JavaScript", tempScript.path, tempReq.path]
                let outPipe = Pipe()
                proc.standardOutput = outPipe
                proc.standardError = Pipe()
                do {
                    try proc.run()
                    let data = outPipe.fileHandleForReading.readDataToEndOfFile()
                    proc.waitUntilExit()
                    let output = (String(data: data, encoding: .utf8) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                    if proc.terminationStatus == 0 && !output.isEmpty {
                        let parsed = PluginHostRuntime.parseDirectives(fromJSON: output, pluginId: pluginId, pluginName: pluginName)
                        continuation.resume(returning: parsed)
                        return
                    }
                } catch {}
                continuation.resume(returning: [])
            }
        }
    }
    nonisolated static func parseDirectives(fromJSON jsonString: String, pluginId: String, pluginName: String) -> [PluginUiDirective] {
        guard let data = jsonString.data(using: .utf8),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return []
        }
        let container = (root["result"] as? [String: Any]) ?? root
        let list = (container["directives"] as? [[String: Any]]) ?? []
        return list.compactMap { item in
            let type = (item["type"] as? String) ?? "inline_card"
            let title = (item["title"] as? String) ?? pluginName
            let body = (item["body"] as? String) ?? ""
            guard !body.isEmpty else { return nil }
            let copyable = (item["copyable"] as? Bool) ?? true
            return PluginUiDirective(
                pluginId: pluginId,
                pluginName: pluginName,
                type: type,
                title: title,
                body: body,
                copyable: copyable
            )
        }
    }
}

private final class NativePluginSession: @unchecked Sendable {
    let pluginId: String
    let binaryURL: URL
    private let queue = DispatchQueue(label: "com.snapfind.plugin.stdio")
    private var process: Process?
    private var stdinHandle: FileHandle?
    private var stdoutHandle: FileHandle?
    private var idleTimer: DispatchSourceTimer?
    private var nextId: Int = 1

    var isRunning: Bool {
        queue.sync { process?.isRunning == true }
    }

    init(pluginId: String, binaryURL: URL) {
        self.pluginId = pluginId
        self.binaryURL = binaryURL
    }

    func terminate() {
        queue.sync {
            idleTimer?.cancel()
            idleTimer = nil
            if let proc = process, proc.isRunning {
                proc.terminate()
            }
            process = nil
            stdinHandle = nil
            stdoutHandle = nil
        }
    }

    func sendResultOnText(pluginName: String, text: String, settings: [String: Any]) async -> [PluginUiDirective] {
        await sendMethod("result.onText", pluginName: pluginName, params: ["text": text, "settings": settings])
    }

    func sendMethod(_ method: String, pluginName: String, params: [String: Any]) async -> [PluginUiDirective] {
        await withCheckedContinuation { continuation in
            queue.async { [weak self] in
                guard let self else {
                    continuation.resume(returning: [])
                    return
                }
                guard self.ensureStartedLocked() else {
                    continuation.resume(returning: [])
                    return
                }
                self.resetIdleTimerLocked()

                let reqId = self.nextId
                self.nextId += 1
                let req: [String: Any] = [
                    "jsonrpc": "2.0",
                    "id": reqId,
                    "method": method,
                    "params": params
                ]
                guard let line = self.sendLineAndReadResponseLocked(req) else {
                    continuation.resume(returning: [])
                    return
                }
                let directives = PluginHostRuntime.parseDirectives(
                    fromJSON: line,
                    pluginId: self.pluginId,
                    pluginName: pluginName
                )
                continuation.resume(returning: directives)
            }
        }
    }

    private func ensureStartedLocked() -> Bool {
        if let proc = process, proc.isRunning {
            return true
        }
        let proc = Process()
        proc.executableURL = binaryURL
        proc.currentDirectoryURL = binaryURL.deletingLastPathComponent()
        let inPipe = Pipe()
        let outPipe = Pipe()
        proc.standardInput = inPipe
        proc.standardOutput = outPipe
        proc.standardError = Pipe()
        do {
            try proc.run()
        } catch {
            return false
        }
        process = proc
        stdinHandle = inPipe.fileHandleForWriting
        stdoutHandle = outPipe.fileHandleForReading

        let initReq: [String: Any] = [
            "jsonrpc": "2.0",
            "id": 0,
            "method": "plugin.init",
            "params": ["hostVersion": UpdateManager.appVersion, "platform": "osx-arm64"]
        ]
        _ = sendLineAndReadResponseLocked(initReq)
        resetIdleTimerLocked()
        return true
    }

    private func sendLineAndReadResponseLocked(_ payload: [String: Any]) -> String? {
        guard let stdinHandle, let stdoutHandle,
              var data = try? JSONSerialization.data(withJSONObject: payload) else {
            return nil
        }
        data.append(0x0A)
        do {
            try stdinHandle.write(contentsOf: data)
        } catch {
            return nil
        }

        // Read single newline-terminated JSON line with 4-second poll timeout.
        let fd = stdoutHandle.fileDescriptor
        var buffer = Data()
        let deadline = Date().addingTimeInterval(4.0)
        while Date() < deadline {
            var pfd = pollfd(fd: fd, events: Int16(POLLIN), revents: 0)
            let ret = Darwin.poll(&pfd, 1, 200)
            if ret > 0, (pfd.revents & Int16(POLLIN)) != 0 {
                var byte: UInt8 = 0
                let n = Darwin.read(fd, &byte, 1)
                if n <= 0 { break }
                if byte == 0x0A {
                    return String(data: buffer, encoding: .utf8)
                }
                buffer.append(byte)
            } else if ret < 0 {
                break
            }
        }
        return nil
    }

    private func resetIdleTimerLocked() {
        idleTimer?.cancel()
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now() + 10.0)
        timer.setEventHandler { [weak self] in
            guard let self else { return }
            if let proc = self.process, proc.isRunning {
                proc.terminate()
            }
            self.process = nil
            self.stdinHandle = nil
            self.stdoutHandle = nil
            self.idleTimer?.cancel()
            self.idleTimer = nil
        }
        timer.resume()
        idleTimer = timer
    }
}
