using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>
    /// 翻译插件的宿主侧桥接（反射调用插件公开成员）。
    /// 独立成 partial 文件：PluginManager 本体保持“通用插件平台”，不掺入具体插件知识。
    /// </summary>
    public static partial class PluginManager
    {
        public static bool IsTranslationPluginAvailable
        {
            get
            {
                if (!ConfigManager.Current.EnableTranslation) return false;
                return _loadedPlugins.ContainsKey("SnapFind.Plugin.Translation");
            }
        }

        public static void UpdateTranslationOptions()
        {
            if (!_loadedPlugins.TryGetValue("SnapFind.Plugin.Translation", out var instance)) return;
            try
            {
                var plugin = instance.Plugin;
                var pluginType = plugin.GetType();
                var configureMethod = pluginType.GetMethod("Configure", BindingFlags.Public | BindingFlags.Instance);
                if (configureMethod != null)
                {
                    var parameters = configureMethod.GetParameters();
                    if (parameters.Length > 0)
                    {
                        var optionsType = parameters[0].ParameterType;
                        var optionsObj = Activator.CreateInstance(optionsType);
                        var targetProp = optionsType.GetProperty("DefaultTargetLanguage");
                        targetProp?.SetValue(optionsObj, ConfigManager.Current.DefaultTargetLanguage);
                        configureMethod.Invoke(plugin, new object?[] { optionsObj });
                    }
                }
            }
            catch
            {
            }
        }

        public static void ShowTranslationWindow(string text = "", Window? owner = null)
        {
            if (!_loadedPlugins.TryGetValue("SnapFind.Plugin.Translation", out var instance)) return;
            try
            {
                UpdateTranslationOptions();
                var plugin = instance.Plugin;
                var method = plugin.GetType().GetMethod("OpenTranslateWindow", BindingFlags.Public | BindingFlags.Instance);
                if (method != null)
                {
                    method.Invoke(plugin, new object?[] { text, owner });
                }
            }
            catch (Exception ex)
            {
                string msg = Localization.MsgTranslatePluginFailed;
                ModernDialog.Show(msg, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner, details: ex.Message);
            }
        }

        public static async System.Threading.Tasks.Task<string> TranslateAsync(string text, string from = "auto", string to = "zh-CN")
        {
            if (!_loadedPlugins.TryGetValue("SnapFind.Plugin.Translation", out var instance)) return text;
            try
            {
                var plugin = instance.Plugin;
                var method = plugin.GetType().GetMethod("TranslateAsync", BindingFlags.Public | BindingFlags.Instance);
                if (method != null)
                {
                    var task = method.Invoke(plugin, new object[] { text, "Microsoft", from, to }) as System.Threading.Tasks.Task<string>;
                    if (task != null)
                    {
                        return await task;
                    }
                }
            }
            catch { }
            return text;
        }

        public static string ConvertToTraditional(string text)
        {
            if (!_loadedPlugins.TryGetValue("SnapFind.Plugin.Translation", out var instance)) return text;
            try
            {
                var plugin = instance.Plugin;
                var method = plugin.GetType().GetMethod("ToTraditional", BindingFlags.Public | BindingFlags.Instance);
                if (method != null)
                {
                    return method.Invoke(plugin, new object[] { text }) as string ?? text;
                }
            }
            catch { }
            return text;
        }

        public static string ConvertToSimplified(string text)
        {
            if (!_loadedPlugins.TryGetValue("SnapFind.Plugin.Translation", out var instance)) return text;
            try
            {
                var plugin = instance.Plugin;
                var method = plugin.GetType().GetMethod("ToSimplified", BindingFlags.Public | BindingFlags.Instance);
                if (method != null)
                {
                    return method.Invoke(plugin, new object[] { text }) as string ?? text;
                }
            }
            catch { }
            return text;
        }

    }
}
