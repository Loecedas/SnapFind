import AppKit
import Carbon.HIToolbox
import Foundation

struct HotKeyBinding: Codable, Equatable {
    var keyCode: UInt32
    var modifiers: UInt32
    var display: String

    var isEmpty: Bool { display.isEmpty || display == "未设置" || display == "Not Set" }

    var keyTokens: [String] {
        guard !isEmpty else { return [] }
        var tokens: [String] = []
        if (modifiers & UInt32(controlKey)) != 0 { tokens.append("⌃") }
        if (modifiers & UInt32(optionKey)) != 0 { tokens.append("⌥") }
        if (modifiers & UInt32(shiftKey)) != 0 { tokens.append("⇧") }
        if (modifiers & UInt32(cmdKey)) != 0 { tokens.append("⌘") }

        let modifierGlyphs: Set<Character> = ["⌃", "⌥", "⇧", "⌘"]
        let remaining = String(display.drop(while: { modifierGlyphs.contains($0) }))
        if !remaining.isEmpty {
            tokens.append(remaining)
        }
        return tokens
    }

    static let empty = HotKeyBinding(keyCode: 0, modifiers: 0, display: "未设置")
    static let defaultCapture = HotKeyBinding(keyCode: UInt32(kVK_ANSI_S), modifiers: UInt32(controlKey | optionKey), display: "⌃⌥S")
    static let defaultControl = HotKeyBinding(keyCode: UInt32(kVK_ANSI_C), modifiers: UInt32(controlKey | optionKey), display: "⌃⌥C")

    static func from(descriptor raw: String) -> HotKeyBinding {
        let parts = raw.split(whereSeparator: { $0 == "," || $0 == "+" })
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }
        guard !parts.isEmpty else { return .empty }

        var mods: UInt32 = 0
        var glyphs = ""
        var keyStr = ""
        for part in parts {
            switch part.lowercased() {
            case "control", "ctrl":
                mods |= UInt32(controlKey); glyphs += "⌃"
            case "alt", "option":
                mods |= UInt32(optionKey); glyphs += "⌥"
            case "shift":
                mods |= UInt32(shiftKey); glyphs += "⇧"
            case "cmd", "command", "super", "win":
                mods |= UInt32(cmdKey); glyphs += "⌘"
            default:
                keyStr = part.uppercased()
            }
        }
        guard mods != 0, !keyStr.isEmpty, let code = keyCode(for: keyStr) else {
            return .empty
        }
        return HotKeyBinding(keyCode: code, modifiers: mods, display: glyphs + keyStr)
    }

    private static func keyCode(for label: String) -> UInt32? {
        switch label.uppercased() {
        case "A": return UInt32(kVK_ANSI_A)
        case "B": return UInt32(kVK_ANSI_B)
        case "C": return UInt32(kVK_ANSI_C)
        case "D": return UInt32(kVK_ANSI_D)
        case "E": return UInt32(kVK_ANSI_E)
        case "F": return UInt32(kVK_ANSI_F)
        case "G": return UInt32(kVK_ANSI_G)
        case "H": return UInt32(kVK_ANSI_H)
        case "I": return UInt32(kVK_ANSI_I)
        case "J": return UInt32(kVK_ANSI_J)
        case "K": return UInt32(kVK_ANSI_K)
        case "L": return UInt32(kVK_ANSI_L)
        case "M": return UInt32(kVK_ANSI_M)
        case "N": return UInt32(kVK_ANSI_N)
        case "O": return UInt32(kVK_ANSI_O)
        case "P": return UInt32(kVK_ANSI_P)
        case "Q": return UInt32(kVK_ANSI_Q)
        case "R": return UInt32(kVK_ANSI_R)
        case "S": return UInt32(kVK_ANSI_S)
        case "T": return UInt32(kVK_ANSI_T)
        case "U": return UInt32(kVK_ANSI_U)
        case "V": return UInt32(kVK_ANSI_V)
        case "W": return UInt32(kVK_ANSI_W)
        case "X": return UInt32(kVK_ANSI_X)
        case "Y": return UInt32(kVK_ANSI_Y)
        case "Z": return UInt32(kVK_ANSI_Z)
        case "0", "D0": return UInt32(kVK_ANSI_0)
        case "1", "D1": return UInt32(kVK_ANSI_1)
        case "2", "D2": return UInt32(kVK_ANSI_2)
        case "3", "D3": return UInt32(kVK_ANSI_3)
        case "4", "D4": return UInt32(kVK_ANSI_4)
        case "5", "D5": return UInt32(kVK_ANSI_5)
        case "6", "D6": return UInt32(kVK_ANSI_6)
        case "7", "D7": return UInt32(kVK_ANSI_7)
        case "8", "D8": return UInt32(kVK_ANSI_8)
        case "9", "D9": return UInt32(kVK_ANSI_9)
        case "SPACE": return UInt32(kVK_Space)
        case "RETURN", "ENTER": return UInt32(kVK_Return)
        case "F1": return UInt32(kVK_F1)
        case "F2": return UInt32(kVK_F2)
        case "F3": return UInt32(kVK_F3)
        case "F4": return UInt32(kVK_F4)
        case "F5": return UInt32(kVK_F5)
        case "F6": return UInt32(kVK_F6)
        case "F7": return UInt32(kVK_F7)
        case "F8": return UInt32(kVK_F8)
        case "F9": return UInt32(kVK_F9)
        case "F10": return UInt32(kVK_F10)
        case "F11": return UInt32(kVK_F11)
        case "F12": return UInt32(kVK_F12)
        default: return nil
        }
    }

    static func from(event: NSEvent) -> HotKeyBinding? {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        var carbonMods: UInt32 = 0
        var prefix = ""
        if flags.contains(.control) { carbonMods |= UInt32(controlKey); prefix += "⌃" }
        if flags.contains(.option) { carbonMods |= UInt32(optionKey); prefix += "⌥" }
        if flags.contains(.shift) { carbonMods |= UInt32(shiftKey); prefix += "⇧" }
        if flags.contains(.command) { carbonMods |= UInt32(cmdKey); prefix += "⌘" }

        guard carbonMods != 0 else { return nil }
        guard let keyName = keyLabel(for: event.keyCode, characters: event.charactersIgnoringModifiers) else {
            return nil
        }
        return HotKeyBinding(keyCode: UInt32(event.keyCode), modifiers: carbonMods, display: prefix + keyName)
    }

    private static func keyLabel(for code: UInt16, characters: String?) -> String? {
        switch Int(code) {
        case kVK_Return: return "↩"
        case kVK_Space: return "Space"
        case kVK_Tab, kVK_Escape, kVK_Delete, kVK_ForwardDelete: return nil
        case kVK_F1: return "F1"
        case kVK_F2: return "F2"
        case kVK_F3: return "F3"
        case kVK_F4: return "F4"
        case kVK_F5: return "F5"
        case kVK_F6: return "F6"
        case kVK_F7: return "F7"
        case kVK_F8: return "F8"
        case kVK_F9: return "F9"
        case kVK_F10: return "F10"
        case kVK_F11: return "F11"
        case kVK_F12: return "F12"
        default:
            if let ch = characters?.trimmingCharacters(in: .whitespacesAndNewlines), !ch.isEmpty {
                return ch.uppercased()
            }
            return nil
        }
    }
}

struct PluginHotKeyEntry: Codable, Equatable {
    let pluginId: String
    let commandId: String
    let binding: HotKeyBinding
}

final class HotKeyManager {
    static let shared = HotKeyManager()

    var onCapture: (() -> Void)?
    var onControl: (() -> Void)?
    var onPluginCommand: ((String, String) -> Void)?

    private var hotKeyRefs: [UInt32: EventHotKeyRef] = [:]
    private var pluginActions: [UInt32: (pluginId: String, commandId: String)] = [:]
    private var lastPluginEntries: [PluginHotKeyEntry] = []
    private var eventHandlerRef: EventHandlerRef?
    private let signature: OSType = 0x534E4150 // "SNAP"

    private init() {
        installHandler()
    }

    private func installHandler() {
        var eventSpec = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard),
            eventKind: UInt32(kEventHotKeyPressed)
        )
        InstallEventHandler(
            GetApplicationEventTarget(),
            { _, event, _ -> OSStatus in
                guard let event else { return noErr }
                var hkID = EventHotKeyID()
                let status = GetEventParameter(
                    event,
                    EventParamName(kEventParamDirectObject),
                    EventParamType(typeEventHotKeyID),
                    nil,
                    MemoryLayout<EventHotKeyID>.size,
                    nil,
                    &hkID
                )
                if status == noErr {
                    let triggeredID = hkID.id
                    DispatchQueue.main.async {
                        HotKeyManager.shared.dispatch(id: triggeredID)
                    }
                }
                return noErr
            },
            1,
            &eventSpec,
            nil,
            &eventHandlerRef
        )
    }

    private func dispatch(id: UInt32) {
        switch id {
        case 1: onCapture?()
        case 2: onControl?()
        default:
            if let action = pluginActions[id] {
                onPluginCommand?(action.pluginId, action.commandId)
            }
        }
    }

    func registerAll(capture: HotKeyBinding, control: HotKeyBinding) {
        unregisterAll()
        register(id: 1, binding: capture)
        register(id: 2, binding: control)
        if !lastPluginEntries.isEmpty {
            registerPluginHotKeys(lastPluginEntries)
        }
    }

    func registerPluginHotKeys(_ entries: [PluginHotKeyEntry]) {
        lastPluginEntries = entries
        for id in pluginActions.keys {
            if let ref = hotKeyRefs.removeValue(forKey: id) {
                UnregisterEventHotKey(ref)
            }
        }
        pluginActions.removeAll()

        var nextId: UInt32 = 100
        for item in entries where !item.binding.isEmpty {
            pluginActions[nextId] = (item.pluginId, item.commandId)
            register(id: nextId, binding: item.binding)
            nextId += 1
        }
    }

    func syncSavedPluginHotKeys() {
        guard let data = UserDefaults.standard.data(forKey: "snapfind.plugin.activeHotKeys.v1"),
              let decoded = try? JSONDecoder().decode([PluginHotKeyEntry].self, from: data) else {
            registerPluginHotKeys([])
            return
        }
        registerPluginHotKeys(decoded)
    }

    private func register(id: UInt32, binding: HotKeyBinding) {
        guard !binding.isEmpty else { return }
        let hotKeyID = EventHotKeyID(signature: signature, id: id)
        var ref: EventHotKeyRef?
        let status = RegisterEventHotKey(
            binding.keyCode,
            binding.modifiers,
            hotKeyID,
            GetApplicationEventTarget(),
            0,
            &ref
        )
        if status == noErr, let ref {
            hotKeyRefs[id] = ref
        }
    }

    func unregisterAll() {
        for (_, ref) in hotKeyRefs {
            UnregisterEventHotKey(ref)
        }
        hotKeyRefs.removeAll()
        pluginActions.removeAll()
    }
}
