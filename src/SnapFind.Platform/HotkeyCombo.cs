using System;
using System.Windows.Input;

namespace SnapFind
{
    /// <summary>核心热键的解析与安全校验：解析失败一律显式报错，不回退到任何默认键。</summary>
    public static class HotkeyCombo
    {
        public const uint ModAlt = 0x0001;
        public const uint ModControl = 0x0002;
        public const uint ModShift = 0x0004;
        public const uint ModWin = 0x0008;

        public static uint ParseModifiers(string? modifiersStr)
        {
            if (string.IsNullOrWhiteSpace(modifiersStr)) return 0;

            uint modifiers = 0;
            foreach (string part in modifiersStr!.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                switch (part.Trim().ToLowerInvariant())
                {
                    case "alt": modifiers |= ModAlt; break;
                    case "control":
                    case "ctrl": modifiers |= ModControl; break;
                    case "shift": modifiers |= ModShift; break;
                    case "win":
                    case "windows": modifiers |= ModWin; break;
                }
            }
            return modifiers;
        }

        public static bool TryParseKey(string? keyStr, out uint vk)
        {
            vk = 0;
            if (string.IsNullOrWhiteSpace(keyStr)) return false;
            if (!Enum.TryParse(keyStr!.Trim(), ignoreCase: true, out Key key) || key == Key.None) return false;

            uint parsed = (uint)KeyInterop.VirtualKeyFromKey(key);
            if (parsed == 0) return false;

            vk = parsed;
            return true;
        }

        /// <summary>无修饰键时只放行功能键 / 多媒体键，字母、数字、标点会吞掉正常输入。</summary>
        public static bool IsBareKeyAllowed(uint vk) =>
            (vk >= 0x70 && vk <= 0x87)
            || (vk >= 0xA6 && vk <= 0xB7)
            || vk == 0x13
            || vk == 0x2C;

        public static bool IsComboAllowed(uint modifiers, uint vk) =>
            vk != 0 && (modifiers != 0 || IsBareKeyAllowed(vk));

        public static bool TryBuild(string? modifiersStr, string? keyStr, out uint modifiers, out uint vk)
        {
            modifiers = ParseModifiers(modifiersStr);
            if (!TryParseKey(keyStr, out vk)) return false;
            return IsComboAllowed(modifiers, vk);
        }
    }
}
