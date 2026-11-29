using System;
using System.Collections.Generic;
using System.IO;

namespace SnapFind
{
    /// <summary>
    /// 扩展插件页（导入相关的校验与文案）。
    /// 单独拆一个分部类，避免 SettingsWindow.Plugins.cs 继续膨胀。
    /// </summary>
    public partial class SettingsWindow
    {
        /// <summary>该目录是否已经具备直接加载的条件（plugin.json + entry 指向的 dll 都在）。</summary>
        private static bool LooksLikeLoadablePlugin(string dir, out string missing)
        {
            missing = "";
            bool english = Localization.IsEnglish;

            string manifestPath = Path.Combine(dir, "plugin.json");
            if (!File.Exists(manifestPath))
            {
                missing = english ? "plugin.json was not found." : "没有找到 plugin.json。";
                return false;
            }

            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifestPath));
                var root = doc.RootElement;
                string? entry = root.TryGetProperty("entry", out var e) ? e.GetString()
                              : root.TryGetProperty("entryAssembly", out var e2) ? e2.GetString()
                              : null;

                if (string.IsNullOrWhiteSpace(entry))
                {
                    missing = english ? "plugin.json does not declare an \"entry\" assembly." : "plugin.json 没有声明 \"entry\" 程序集。";
                    return false;
                }

                string entryPath = Path.Combine(dir, entry!);
                if (!File.Exists(entryPath))
                {
                    missing = english
                        ? $"The program file \"{entry}\" declared by plugin.json is missing from this folder."
                        : $"plugin.json 声明的程序文件 \"{entry}\" 不在这个文件夹里。";
                    return false;
                }
            }
            catch (Exception ex)
            {
                missing = english ? "plugin.json could not be parsed: " + ex.Message : "plugin.json 无法解析：" + ex.Message;
                return false;
            }

            return true;
        }

        /// <summary>
        /// 导入成功后的提示：文案与热键**分成两段**返回，提示条里各占一列——
        /// 文案单行、超长省略；键帽不参与压缩，三个 / 四个键也完整可见。
        /// 只有热键**真的注册上了**才把键帽显示出来；声明了但没注册成功时，
        /// 文案明确说是被别的软件占用、可在「设置」里改键。
        /// </summary>
        private static (string Text, string Hotkey) BuildPluginImportMessage(string pluginDir, string fallbackName)
        {
            PluginInfo? info = null;
            try
            {
                foreach (PluginInfo candidate in PluginManager.GetInstalledPlugins())
                {
                    if (candidate.Location != null &&
                        string.Equals(Path.GetFullPath(candidate.Location), Path.GetFullPath(pluginDir), StringComparison.OrdinalIgnoreCase))
                    {
                        info = candidate;
                        break;
                    }
                }
            }
            catch
            {
                info = null;
            }

            if (info == null || (info.Hotkeys == null || info.Hotkeys.Count == 0))
            {
                return (Localization.PluginsImportSuccess, "");
            }

            // 优先报「主热键」（open-translator / default）：那才是用户最常按、也最想知道的那个。
            // 直接取第一个已注册的，会把划词翻译的键当成插件的主快捷键报出来。
            PluginHotkeyInfo? registered = null;
            PluginHotkeyInfo? declared = null;
            foreach (PluginHotkeyInfo hotkey in info.Hotkeys)
            {
                if (declared == null) declared = hotkey;
                if (!hotkey.IsRegistered) continue;

                bool primary = string.Equals(hotkey.Id, "open-translator", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(hotkey.Id, "default", StringComparison.OrdinalIgnoreCase);
                if (primary)
                {
                    registered = hotkey;
                    break;
                }

                registered ??= hotkey;
            }

            PluginHotkeyInfo target = registered ?? declared!;

            // 显示名用清单里的 name；拿不到才退回传进来的文件夹名。
            string displayName = string.IsNullOrWhiteSpace(info.Name) ? fallbackName : info.Name;
            string gesture = FormatHotkeyGesture(target.Gesture);

            string text = registered != null
                ? Localization.MsgPluginImportReady(displayName)
                : Localization.MsgPluginImportHotkeyConflict(displayName);

            return (text, gesture);
        }

        /// <summary>"Control,Alt,Shift,T" → "Ctrl + Alt + Shift + T"（与「设置 → 快捷键」页写法一致）。</summary>
        private static string FormatHotkeyGesture(string? gesture)
        {
            if (string.IsNullOrWhiteSpace(gesture)) return "";

            var parts = new List<string>();
            foreach (string raw in gesture!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                parts.Add(raw switch
                {
                    "Control" => "Ctrl",
                    "Windows" => "Win",
                    _ => raw
                });
            }
            return string.Join(" + ", parts);
        }

    }
}
