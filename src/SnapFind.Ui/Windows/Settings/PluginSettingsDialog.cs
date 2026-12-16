using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;

namespace SnapFind
{
    /// <summary>统一设置弹窗的具体内容来源。</summary>
    internal enum PluginSettingsContentKind
    {
        /// <summary>既没有插件自绘内容，也没有 schema。</summary>
        None,
        /// <summary>插件返回了 <c>CreateSettingsDialogContent()</c> 控件，优先使用。</summary>
        Custom,
        /// <summary>用 plugin.json 的 settings 渲染。</summary>
        Schema
    }

    /// <summary>
    /// 插件设置弹窗：复用 <see cref="FluentDialogWindow"/> 外壳，正文有两种来源：
    /// 1. 插件自绘的 <c>CreateSettingsDialogContent()</c>（优先）；
    /// 2. plugin.json 声明的 <see cref="PluginSettingsSchema"/>，由 <see cref="PluginSettingsRenderer"/> 渲染。
    ///
    /// 两者都没有时 <see cref="Show"/> 返回 false，调用方回落到插件旧的 <c>ShowSettingsDialog</c>。
    /// </summary>
    internal sealed class PluginSettingsDialog : FluentDialogWindow
    {
        private readonly PluginSettingsRenderer? _renderer;
        private readonly TextBlock _statusText;
        private readonly DispatcherTimer _savedTimer;

        private string? _saveError;
        private bool _showingSaved;
        private bool _closeWarningShown;

        private PluginSettingsDialog(string title, bool isEnglish, PluginSettingsRenderer? renderer, string? iconSpec = null)
            : base(title, isEnglish)
        {
            _renderer = renderer;

            SetContentPadding(new Thickness(16, 14, 16, 8), new Thickness(16, 6, 16, 10));
            SetHeaderIcon(SettingsWindow.ResolvePluginIconGeometry(iconSpec), Res("BrandBlue") as Brush);

            _statusText = new TextBlock
            {
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            };

            _savedTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _savedTimer.Tick += (_, _) =>
            {
                _savedTimer.Stop();
                _showingSaved = false;
                RefreshStatus();
            };

            if (_renderer != null)
            {
                _renderer.Saved += OnSaved;
                _renderer.SaveFailed += OnSaveFailed;
                _renderer.ValidationChanged += RefreshStatus;
            }

            SetFooterLeading(_statusText);

            Button done = CreateFooterButton(isEnglish ? "Done" : "完成", primary: true);
            done.Click += (_, _) => OnDone();
            SetFooterItems(done);

            RefreshStatus();
            Closing += OnClosing;
            Closed += (_, _) => _savedTimer.Stop();
        }

        /// <summary>
        /// 打开指定插件的统一设置弹窗。
        /// 返回 false 表示没有可渲染的内容（调用方应回落到旧弹窗）。
        /// </summary>
        public static bool Show(string pluginId, Window? owner = null)
        {
            if (string.IsNullOrWhiteSpace(pluginId)) return false;

            if (!PluginManager.LoadedPlugins.TryGetValue(pluginId, out LoadedPluginInstance? instance))
            {
                return false;
            }

            FrameworkElement? customContent = PluginManager.CreateSettingsDialogContent(pluginId);
            // content 优先：有自绘 UI 时不再解析 schema，避免两套设置同时出现。
            PluginSettingsSchema? schema = customContent == null ? PluginManager.GetSettingsSchema(pluginId) : null;

            PluginSettingsContentKind kind = ResolveContentKind(customContent, schema);
            if (kind == PluginSettingsContentKind.None) return false;

            bool isEnglish = Localization.IsEnglish;
            string displayName = isEnglish && !string.IsNullOrWhiteSpace(instance.Manifest.NameEn)
                ? instance.Manifest.NameEn!
                : instance.Manifest.Name;

            if (string.IsNullOrWhiteSpace(displayName)) displayName = pluginId;

            string title = displayName + (isEnglish ? " · Settings" : " · 设置");

            FrameworkElement body;
            PluginSettingsRenderer? renderer = null;

            if (kind == PluginSettingsContentKind.Custom)
            {
                body = customContent!;
            }
            else
            {
                PluginSettingsStore store = instance.Host?.SettingsStore ?? PluginSettingsStore.ForPlugin(pluginId);

                Func<string, bool>? actionRunner = PluginManager.SupportsSettingsActions(pluginId)
                    ? actionId => PluginManager.ExecuteSettingsAction(pluginId, actionId)
                    : null;

                Func<string, string, (bool Ok, string? Error)> hotkeyRebinder = (key, gesture) =>
                    RebindDeclaredHotkey(instance, pluginId, key, gesture);

                renderer = new PluginSettingsRenderer(schema!, store, isEnglish, actionRunner, hotkeyRebinder);
                body = renderer.Build();

                // schema 只包含未实现的 action 时实际没有可渲染行：交回调用方回落旧弹窗。
                if (renderer.RowCount == 0) return false;
            }

            var dialog = new PluginSettingsDialog(title, isEnglish, renderer, instance.Manifest.Icon);
            dialog.DialogBody = body;
            // Build 之后才知道初始校验/默认值状态，补一次页脚提示。
            dialog.RefreshStatus();

            Window? activeOwner = owner ?? GetActiveWindow();
            if (activeOwner != null && !ReferenceEquals(activeOwner, dialog))
            {
                dialog.Owner = activeOwner;
            }

            dialog.ShowDialog();
            return true;
        }

        /// <summary>
        /// 内容来源判定（抽出来便于单测，不需要真的 ShowDialog）。
        /// content 优先于 schema；两者都没有返回 None。
        /// </summary>
        internal static PluginSettingsContentKind ResolveContentKind(
            FrameworkElement? customContent,
            PluginSettingsSchema? schema)
        {
            if (customContent != null) return PluginSettingsContentKind.Custom;
            if (schema != null && !schema.IsEmpty) return PluginSettingsContentKind.Schema;
            return PluginSettingsContentKind.None;
        }

        private void OnDone()
        {
            if (_renderer != null)
            {
                // 有校验错误：不关窗，定位到第一个问题项（合法项的改动仍由 debounce 照常保存）。
                if (_renderer.ErrorCount > 0)
                {
                    _renderer.FocusFirstError();
                    RefreshStatus();
                    return;
                }

                // 写盘失败也先不关：让用户能重试，值仍然在控件里。
                if (!_renderer.Flush())
                {
                    RefreshStatus();
                    return;
                }
            }

            Close();
        }

        private void OnClosing(object? sender, CancelEventArgs e)
        {
            if (_renderer == null) return;

            // 关闭时 flush；成功后放行。
            if (_renderer.Flush()) return;

            if (_closeWarningShown) return;

            // 第一次尝试关闭时拦一次并明确告知；再次关闭放行，避免把用户困在弹窗里。
            _closeWarningShown = true;
            e.Cancel = true;
            RefreshStatus();

            ModernDialog.Show(
                Localization.IsEnglish
                    ? "Some settings could not be saved. Check that the plugin data folder is writable, then close this window again."
                    : "部分设置未能保存。请检查插件数据目录是否可写，然后再次关闭本窗口。",
                Localization.IsEnglish ? "Settings not saved" : "设置未保存",
                MessageBoxButton.OK,
                MessageBoxImage.Warning,
                owner: this);
        }

        private void OnSaved()
        {
            _saveError = null;
            _showingSaved = true;
            _savedTimer.Stop();
            _savedTimer.Start();
            RefreshStatus();
        }

        private void OnSaveFailed(string message)
        {
            _saveError = message;
            _showingSaved = false;
            _savedTimer.Stop();
            RefreshStatus();
        }

        /// <summary>页脚左侧状态：错误 &gt; 保存失败 &gt; 已保存（2 秒）&gt; 默认「修改自动保存」。</summary>
        private void RefreshStatus()
        {
            if (_renderer != null && _renderer.ErrorCount > 0)
            {
                int count = _renderer.ErrorCount;
                _statusText.Text = Localization.IsEnglish
                    ? $"{count} setting{(count == 1 ? "" : "s")} need attention"
                    : $"有 {count} 项需要修正";
                _statusText.ToolTip = null;
                _statusText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeDanger");
                return;
            }

            if (!string.IsNullOrEmpty(_saveError))
            {
                _statusText.Text = Localization.IsEnglish ? "Save failed" : "保存失败";
                _statusText.ToolTip = _saveError;
                _statusText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeDanger");
                return;
            }

            if (_showingSaved)
            {
                _statusText.Text = Localization.IsEnglish ? "Saved · just now" : "已保存 · 刚刚";
                _statusText.ToolTip = null;
                _statusText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessGreen");
                return;
            }

            _statusText.Text = Localization.IsEnglish ? "Changes save automatically" : "修改自动保存";
            _statusText.ToolTip = null;
            _statusText.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
        }

        private static Window? GetActiveWindow()
        {
            Application? app = Application.Current;
            if (app == null) return null;

            foreach (Window window in app.Windows)
            {
                if (window.IsActive) return window;
            }

            return app.MainWindow;
        }

        private static (bool Ok, string? Error) RebindDeclaredHotkey(
            LoadedPluginInstance instance,
            string pluginId,
            string key,
            string gesture)
        {
            bool hasDeclared = (instance.Manifest.Hotkeys?.Any(h =>
                string.Equals(h.Id, key, StringComparison.OrdinalIgnoreCase)) == true)
                || (instance.Manifest.HasHotkey && string.Equals(key, "default", StringComparison.OrdinalIgnoreCase));
            bool hasHandle = instance.Host?.GetRegisteredHotkeys()
                .Any(b => string.Equals(b.Id, key, StringComparison.OrdinalIgnoreCase)) == true;
            if (!hasDeclared && !hasHandle) return (true, null);

            if (string.IsNullOrWhiteSpace(gesture))
            {
                if (hasHandle)
                {
                    try { instance.Host?.TryRebindHotkey(key, ""); } catch { }
                }
                else
                {
                    try { instance.Plugin.TryRebindHotkey(key, ""); } catch { }
                }
                ConfigManager.Current.PluginHotkeyGestures.Remove(pluginId + "|" + key);
                ConfigManager.Save();
                return (true, null);
            }

            (bool ok, string error) = PluginManager.TrySetPluginHotkey(pluginId, key, gesture);
            return (ok, error);
        }

        private static object? Res(string key) => Application.Current?.TryFindResource(key);
    }

    /// <summary>
    /// UI 层对 App 暴露的注册入口。
    ///
    /// <c>SnapFind.Plugins</c> 只认 <see cref="PluginSettingsDialogRouting"/> 上的委托，
    /// App 启动时把这里挂上去，从而保持「Ui → Plugins」单向引用。
    /// </summary>
    public static class PluginSettingsDialogHost
    {
        public static bool Show(string pluginId, Window? owner = null) => PluginSettingsDialog.Show(pluginId, owner);
    }
}
