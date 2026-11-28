using System;
using System.Collections.Generic;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 全局热键文本的规范解析（插件与宿主共用同一套语法）。
/// 语法：修饰键用 , 或 + 分隔，最后一段是主键，例如 "Control,Shift+D"、"Ctrl+Alt+T"、"F8"。
/// </summary>
public readonly record struct HotkeyGesture(string Modifiers, string Key)
{
    public bool IsEmpty => string.IsNullOrEmpty(Key);

    public static bool TryParse(string? text, out HotkeyGesture gesture, out string error)
    {
        gesture = default;
        error = "";

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Hotkey is empty.";
            return false;
        }

        string[] parts = text.Split(new[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries);
        var modifiers = new List<string>(4);
        string key = "";

        foreach (string raw in parts)
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;

            string? modifier = NormalizeModifier(part);
            if (modifier != null)
            {
                if (!modifiers.Contains(modifier)) modifiers.Add(modifier);
                continue;
            }

            if (key.Length > 0)
            {
                error = "Only one non-modifier key is allowed.";
                return false;
            }

            string? normalizedKey = NormalizeKey(part);
            if (normalizedKey == null)
            {
                error = $"Unknown key '{part}'.";
                return false;
            }
            key = normalizedKey;
        }

        if (key.Length == 0)
        {
            error = "A non-modifier key is required.";
            return false;
        }

        gesture = new HotkeyGesture(FormatModifiers(modifiers), key);
        return true;
    }

    public override string ToString()
    {
        if (IsEmpty) return "";
        return string.IsNullOrEmpty(Modifiers) ? Key : Modifiers + "," + Key;
    }

    private static string? NormalizeModifier(string part)
    {
        return part.ToLowerInvariant() switch
        {
            "control" or "ctrl" => "Control",
            "alt" => "Alt",
            "shift" => "Shift",
            "win" or "windows" or "meta" or "cmd" or "command" => "Windows",
            _ => null
        };
    }

    private static string FormatModifiers(List<string> modifiers)
    {
        // 统一顺序，保证同一个组合只有一种字符串形式（便于去重与诊断）。
        var ordered = new List<string>(4);
        foreach (string name in new[] { "Control", "Alt", "Shift", "Windows" })
        {
            if (modifiers.Contains(name)) ordered.Add(name);
        }
        return string.Join(",", ordered);
    }

    private static string? NormalizeKey(string part)
    {
        if (part.Length == 1)
        {
            char c = char.ToUpperInvariant(part[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c.ToString();
            return null;
        }

        string lower = part.ToLowerInvariant();

        if (lower.Length >= 2 && lower[0] == 'f' && int.TryParse(lower.Substring(1), out int fn) && fn >= 1 && fn <= 24)
        {
            return "F" + fn;
        }

        return lower switch
        {
            "space" => "Space",
            "enter" or "return" => "Return",
            "esc" or "escape" => "Escape",
            "tab" => "Tab",
            "backspace" or "back" => "Back",
            "delete" or "del" => "Delete",
            "insert" or "ins" => "Insert",
            "home" => "Home",
            "end" => "End",
            "pageup" or "pgup" => "PageUp",
            "pagedown" or "pgdn" => "PageDown",
            "up" => "Up",
            "down" => "Down",
            "left" => "Left",
            "right" => "Right",
            "printscreen" or "prtsc" => "PrintScreen",
            "pause" => "Pause",
            "scroll" or "scrolllock" => "Scroll",
            "numpad0" => "NumPad0",
            "numpad1" => "NumPad1",
            "numpad2" => "NumPad2",
            "numpad3" => "NumPad3",
            "numpad4" => "NumPad4",
            "numpad5" => "NumPad5",
            "numpad6" => "NumPad6",
            "numpad7" => "NumPad7",
            "numpad8" => "NumPad8",
            "numpad9" => "NumPad9",
            "add" => "Add",
            "subtract" => "Subtract",
            "multiply" => "Multiply",
            "divide" => "Divide",
            "decimal" => "Decimal",
            _ => null
        };
    }
}
