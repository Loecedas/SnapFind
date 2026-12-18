using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using Control = System.Windows.Controls.Control;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using PasswordBox = System.Windows.Controls.PasswordBox;
using TextBox = System.Windows.Controls.TextBox;

namespace SnapFind
{
    /// <summary>
    /// 把 <see cref="PluginSettingsSchema"/> 渲染成宿主统一设置弹窗的正文。
    ///
    /// 设计要点：
    /// 1. 纯代码构建控件，不引入 XAML 子窗口；颜色/模板全部走宿主资源键，跟随深浅色切换。
    /// 2. 每个设置项的结构固定为：标签（12px）→ 控件（32px）→ 说明（11.5px，可选）→ 错误文案。
    /// 3. 改动即存：300ms debounce；校验不通过的项只留在控件里，不落盘。
    /// 4. <c>visibleWhen</c> 只切换 <see cref="UIElement.Visibility"/>，不重建面板（避免输入焦点丢失）。
    /// </summary>
    internal sealed partial class PluginSettingsRenderer
    {
        private const double FieldHeight = 32;
        private const double RowSpacing = 16;

        private readonly PluginSettingsSchema _schema;
        private readonly PluginSettingsStore _store;
        private readonly bool _isEnglish;
        private readonly Func<string, bool>? _actionRunner;
        private readonly Func<string, string, (bool Ok, string? Error)>? _hotkeyRebinder;

        private readonly List<Row> _allRows = new();
        private readonly Dictionary<string, Row> _rows = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _pendingKeys = new(StringComparer.OrdinalIgnoreCase);
        private readonly DispatcherTimer _debounce;

        /// <summary>成功写入一个值（debounce 合并后可能一次触发多次，调用方只需重置提示计时）。</summary>
        internal event Action? Saved;

        /// <summary>写盘失败（权限/磁盘/DPAPI 等），调用方必须提示，不能静默丢值。</summary>
        internal event Action<string>? SaveFailed;

        /// <summary>错误项数量或显隐状态变化。</summary>
        internal event Action? ValidationChanged;

        internal PluginSettingsRenderer(
            PluginSettingsSchema schema,
            PluginSettingsStore store,
            bool isEnglish,
            Func<string, bool>? actionRunner = null,
            Func<string, string, (bool Ok, string? Error)>? hotkeyRebinder = null)
        {
            _schema = schema ?? throw new ArgumentNullException(nameof(schema));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _isEnglish = isEnglish;
            _actionRunner = actionRunner;
            _hotkeyRebinder = hotkeyRebinder;

            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _debounce.Tick += (_, _) =>
            {
                _debounce.Stop();
                Flush();
            };
        }

        /// <summary>当前可见且校验失败的设置项数量（隐藏项不计）。</summary>
        internal int ErrorCount => _allRows.Count(row => row.IsVisible && row.HasError);

        internal bool HasErrors => ErrorCount > 0;

        /// <summary>实际渲染出来的行数（含分组标题）；用于“schema 只有被隐藏的 action”时判定为空。</summary>
        internal int RowCount => _allRows.Count;

        /// <summary>构建正文控件；只需调用一次（重复调用会重新建一套控件）。</summary>
        internal FrameworkElement Build()
        {
            var root = new StackPanel();

            var descriptors = _schema.EnumerateAll().ToList();
            bool hasSecret = descriptors.Any(d => d.NormalizedType == PluginSettingTypes.Secret);
            bool hasSensitivePlain = descriptors.Any(LooksSensitivePlain);
            if (hasSecret || hasSensitivePlain)
            {
                TextBlock note = BuildRowHint(
                    _isEnglish
                        ? "Secret fields use Windows DPAPI encryption; other fields are stored as plain JSON."
                        : "密钥字段使用 Windows DPAPI 加密保存；其他字段为明文 JSON。",
                    topMargin: 0);
                note.Margin = new Thickness(0, 0, 0, 10);
                root.Children.Add(note);
            }

            foreach (PluginSettingDescriptor descriptor in _schema.Items)
            {
                Row? row = CreateItem(descriptor, parent: null);
                if (row != null) root.Children.Add(row.Container);
            }

            // 把声明过的默认值落盘：插件 GetSetting 只读已存值，
            // 「没存过 → 用 schema 默认值」必须由持有清单的设置外壳完成。
            SeedDefaults();

            // 初始校验：已存值可能不满足后改的 schema（例如范围收紧）。
            foreach (Row row in _allRows)
            {
                if (!row.IsGroup && !row.IsAction) ValidateRow(row);
            }

            EvaluateVisibility();
            return root;
        }

        /// <summary>立即写入所有等待中的改动。返回 false 表示至少有一项写盘失败。</summary>
        internal bool Flush()
        {
            _debounce.Stop();

            bool allOk = true;
            foreach (string key in _pendingKeys.ToList())
            {
                if (!_rows.TryGetValue(key, out Row? row)) continue;

                if (!ValidateRow(row))
                {
                    _pendingKeys.Remove(key);
                    continue;
                }

                if (WriteRow(row)) _pendingKeys.Remove(key);
                else allOk = false;
            }

            return allOk;
        }

        /// <summary>把焦点移到第一个可见的错误项，并滚动到它。</summary>
        internal void FocusFirstError()
        {
            Row? row = _allRows.FirstOrDefault(r => r.IsVisible && r.HasError);
            if (row == null) return;

            row.Container.BringIntoView();
            if (row.ChromeTargets.Count > 0)
            {
                row.ChromeTargets[0].Focus();
            }
        }

        // ==================== 测试/诊断用的轻量访问器 ====================

        internal FrameworkElement? ControlFor(string key) => FindRow(key)?.Control;

        internal FrameworkElement? ContainerFor(string key) => FindRow(key)?.Container;

        internal Visibility VisibilityFor(string key) => FindRow(key)?.Container.Visibility ?? Visibility.Collapsed;

        internal string? TextValueFor(string key) => FindRow(key)?.ReadText();

        internal double? NumberValueFor(string key)
        {
            string? text = TextValueFor(key);
            if (text == null) return null;
            return TryParseNumber(text, out double value) ? value : null;
        }

        internal int? SelectedIndexFor(string key) =>
            FindRow(key)?.Control is ComboBox combo ? combo.SelectedIndex : null;

        private static readonly string[] SensitiveKeywords =
        {
            "token", "secret", "password", "passwd", "apikey", "api_key", "api-key",
            "accesskey", "access_key", "credential", "密钥", "令牌", "密码", "凭据"
        };

        internal static bool LooksSensitivePlain(PluginSettingDescriptor descriptor)
        {
            if (descriptor == null) return false;
            string type = descriptor.NormalizedType;
            if (type == PluginSettingTypes.Secret) return false;
            if (type is not (PluginSettingTypes.String or PluginSettingTypes.Text)) return false;

            string haystack = ((descriptor.Key ?? "") + " " + (descriptor.Label ?? "") + " " + (descriptor.LabelEn ?? ""))
                .ToLowerInvariant();
            return SensitiveKeywords.Any(k => haystack.Contains(k, StringComparison.Ordinal));
        }

        private Row? FindRow(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            return _rows.TryGetValue(key.Trim(), out Row? row) ? row : null;
        }

        /// <summary>渲染器内部的行模型：容器、读值、校验状态都挂在这里。</summary>
        private sealed class Row
        {
            public PluginSettingDescriptor Descriptor { get; init; } = new();
            public FrameworkElement Container { get; init; } = new StackPanel();
            public Row? Parent { get; init; }
            public FrameworkElement? Control { get; set; }
            public TextBlock? ErrorText { get; set; }
            public Func<string> ReadText { get; set; } = () => "";
            public List<FrameworkElement> ChromeTargets { get; } = new();
            public bool HasError { get; set; }
            public bool IsVisible { get; set; } = true;
            public bool IsGroup { get; init; }
            public bool IsAction { get; set; }
            public string ActionId { get; set; } = "";
        }
    }
}
