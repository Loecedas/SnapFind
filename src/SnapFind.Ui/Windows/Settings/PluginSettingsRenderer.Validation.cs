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
    internal sealed partial class PluginSettingsRenderer
    {
        // ==================== 取值 / 默认值 ====================

        private void SeedDefaults()
        {
            foreach (Row row in _allRows)
            {
                if (row.IsGroup || row.IsAction) continue;

                PluginSettingDescriptor d = row.Descriptor;
                string key = (d.Key ?? "").Trim();
                if (key.Length == 0) continue;

                try
                {
                    switch (d.NormalizedType)
                    {
                        case PluginSettingTypes.Bool:
                            if (_store.GetValue<bool?>(key) == null && d.HasDefault)
                            {
                                _store.SetValue(key, JsonSerializer.SerializeToElement(d.GetDefaultBool()));
                            }
                            break;

                        case PluginSettingTypes.Number:
                            if (_store.GetValue<double?>(key) == null && d.HasDefault)
                            {
                                _store.SetValue(key, JsonSerializer.SerializeToElement(d.GetDefaultNumber(0d)));
                            }
                            break;

                        case PluginSettingTypes.Hotkey:
                            if (_store.GetValue<string>(key) == null
                                && (!string.IsNullOrWhiteSpace(d.DefaultGesture) || d.HasDefault))
                            {
                                _store.SetValue(key, JsonSerializer.SerializeToElement(LoadHotkey(d)));
                            }
                            break;

                        case PluginSettingTypes.Secret:
                            // 密钥没有“默认值”概念，绝不预写。
                            break;

                        default:
                            if (_store.GetValue<string>(key) == null && d.HasDefault)
                            {
                                _store.SetValue(key, JsonSerializer.SerializeToElement(d.GetDefaultString("")));
                            }
                            break;
                    }
                }
                catch (Exception ex)
                {
                    try { DiagLog.Warn("Plugin", $"setting '{key}' default seed failed: {ex.Message}"); } catch { }
                }
            }
        }

        private bool LoadBool(PluginSettingDescriptor d)
        {
            bool? stored = _store.GetValue<bool?>(d.Key);
            return stored ?? d.GetDefaultBool(false);
        }

        private double LoadNumber(PluginSettingDescriptor d)
        {
            double? stored = _store.GetValue<double?>(d.Key);
            if (stored.HasValue) return stored.Value;

            if (d.HasDefault) return d.GetDefaultNumber(0d);

            // 没声明默认值时，别让 0 一上来就落在 Min/Max 之外（设置页一打开就报错）。
            if (d.Min.HasValue) return d.Min.Value;
            if (d.Max.HasValue && d.Max.Value < 0) return d.Max.Value;
            return 0d;
        }

        private string LoadString(PluginSettingDescriptor d)
        {
            string? stored = _store.GetValue<string>(d.Key);
            return stored ?? d.GetDefaultString("");
        }

        private string LoadEnum(PluginSettingDescriptor d)
        {
            string stored = _store.GetValue<string>(d.Key) ?? "";
            if (d.Values.Any(v => string.Equals(v, stored, StringComparison.OrdinalIgnoreCase))) return stored;

            string fallback = d.GetDefaultString("");
            if (d.Values.Any(v => string.Equals(v, fallback, StringComparison.OrdinalIgnoreCase))) return fallback;

            return d.Values.Count > 0 ? d.Values[0] : "";
        }

        private string LoadSecret(PluginSettingDescriptor d)
        {
            return _store.GetSecret(d.Key) ?? "";
        }

        private string LoadHotkey(PluginSettingDescriptor d)
        {
            string? stored = _store.GetValue<string>(d.Key);
            if (!string.IsNullOrWhiteSpace(stored)) return stored!;

            if (!string.IsNullOrWhiteSpace(d.DefaultGesture)) return d.DefaultGesture!;
            return d.GetDefaultString("");
        }

        // ==================== 校验 ====================

        private bool ValidateRow(Row row)
        {
            PluginSettingDescriptor d = row.Descriptor;
            string type = d.NormalizedType;
            string text = row.ReadText();

            string? error = null;

            if (type == PluginSettingTypes.Number)
            {
                if (!TryParseNumber(text, out double number))
                {
                    error = d.ErrorMessage ?? (_isEnglish ? "Enter a number." : "请输入数字。");
                }
                else if ((d.Min.HasValue && number < d.Min.Value) || (d.Max.HasValue && number > d.Max.Value))
                {
                    error = d.ErrorMessage ?? RangeMessage(d);
                }
            }
            else if (type is PluginSettingTypes.String or PluginSettingTypes.Path
                     or PluginSettingTypes.Text or PluginSettingTypes.Secret)
            {
                // 空值不视为错误：schema 没有 required 字段，默认值只是兜底。
                if (text.Length > 0 && !string.IsNullOrWhiteSpace(d.Pattern) && !MatchesPattern(d.Pattern!, text))
                {
                    error = d.ErrorMessage ?? (_isEnglish
                        ? "This value does not match the required format."
                        : "内容格式不符合要求。");
                }
            }

            SetRowError(row, error);
            return error == null;
        }

        private string RangeMessage(PluginSettingDescriptor d)
        {
            string min = d.Min.HasValue ? d.Min.Value.ToString("0.###", CultureInfo.InvariantCulture) : "−∞";
            string max = d.Max.HasValue ? d.Max.Value.ToString("0.###", CultureInfo.InvariantCulture) : "+∞";
            return _isEnglish
                ? $"Must be between {min} and {max}."
                : $"需在 {min} 与 {max} 之间。";
        }

        private static bool MatchesPattern(string pattern, string text)
        {
            try
            {
                // 插件提供的正则可能写错或回溯爆炸：100ms 超时 + 任何失败都按“不校验”处理。
                var regex = new Regex(pattern, RegexOptions.None, TimeSpan.FromMilliseconds(100));
                return regex.IsMatch(text);
            }
            catch
            {
                return true;
            }
        }

        private void SetRowError(Row row, string? message)
        {
            row.HasError = !string.IsNullOrEmpty(message);

            if (row.ErrorText != null)
            {
                row.ErrorText.Text = message ?? "";
                row.ErrorText.Visibility = row.HasError ? Visibility.Visible : Visibility.Collapsed;
            }

            foreach (FrameworkElement target in row.ChromeTargets)
            {
                SetBorderBrush(target, row.HasError ? "ThemeDanger" : "BorderMedium");
            }
        }

        // ==================== 可见性 / 改动 / 持久化 ====================

        private void OnValueChanged(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            if (!_rows.TryGetValue(key, out Row? row)) return;
            if (row.IsAction || row.IsGroup) return;

            EvaluateVisibility();
            bool valid = ValidateRow(row);

            if (valid)
            {
                _pendingKeys.Add(key);
                _debounce.Stop();
                _debounce.Start();
            }
            else
            {
                _pendingKeys.Remove(key);
            }

            ValidationChanged?.Invoke();
        }

        private void EvaluateVisibility()
        {
            // 行按“父在前、子在后”顺序建立，因此单次遍历即可带上父级状态。
            foreach (Row row in _allRows)
            {
                bool parentVisible = row.Parent == null || row.Parent.IsVisible;
                bool visible = parentVisible && row.Descriptor.IsVisible(CurrentText);
                row.IsVisible = visible;
                row.Container.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private string? CurrentText(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            return _rows.TryGetValue(key.Trim(), out Row? row) ? row.ReadText() : null;
        }

        private bool WriteRow(Row row)
        {
            PluginSettingDescriptor d = row.Descriptor;
            bool ok;

            try
            {
                switch (d.NormalizedType)
                {
                    case PluginSettingTypes.Bool:
                        ok = _store.SetValue(d.Key, JsonSerializer.SerializeToElement(row.ReadText() == "true"));
                        break;

                    case PluginSettingTypes.Number:
                        if (!TryParseNumber(row.ReadText(), out double number)) return false;
                        // 整数写成 JSON int，方便插件用 GetSetting<int> 读取；带小数才写 double。
                        if (Math.Abs(number - Math.Round(number)) < 1e-9
                            && number >= long.MinValue && number <= long.MaxValue)
                        {
                            ok = _store.SetValue(d.Key, JsonSerializer.SerializeToElement((long)Math.Round(number)));
                        }
                        else
                        {
                            ok = _store.SetValue(d.Key, JsonSerializer.SerializeToElement(number));
                        }
                        break;

                    case PluginSettingTypes.Secret:
                        // 空字符串等价于清除密钥（PluginSettingsStore 的既有语义）。
                        ok = _store.SetSecret(d.Key, row.ReadText());
                        break;

                    case PluginSettingTypes.Hotkey:
                        string gesture = row.ReadText();
                        if (_hotkeyRebinder != null)
                        {
                            (bool rebindOk, string? rebindError) = _hotkeyRebinder(d.Key, gesture);
                            if (!rebindOk)
                            {
                                string msg = string.IsNullOrWhiteSpace(rebindError)
                                    ? (_isEnglish ? "Hotkey could not be applied." : "快捷键未能生效。")
                                    : rebindError!;
                                SetRowError(row, msg);
                                ValidationChanged?.Invoke();
                                SaveFailed?.Invoke(msg);
                                return false;
                            }
                            SetRowError(row, null);
                            ValidationChanged?.Invoke();
                        }
                        ok = _store.SetValue(d.Key, JsonSerializer.SerializeToElement(gesture));
                        break;

                    default:
                        ok = _store.SetValue(d.Key, JsonSerializer.SerializeToElement(row.ReadText()));
                        break;
                }
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", $"setting '{d.Key}' renderer write failed: {ex.Message}"); } catch { }
                ok = false;
            }

            if (ok)
            {
                Saved?.Invoke();
            }
            else
            {
                SaveFailed?.Invoke(_isEnglish
                    ? "Could not save settings. Check that the plugin data folder is writable."
                    : "设置保存失败，请检查插件数据目录是否可写。");
            }

            return ok;
        }

        // ==================== 小工具 ====================

        private static object? Res(string key) => Application.Current?.TryFindResource(key);

        private static void SetBorderBrush(FrameworkElement element, string resourceKey)
        {
            if (element is Control control) control.SetResourceReference(Control.BorderBrushProperty, resourceKey);
            else if (element is Border border) border.SetResourceReference(Border.BorderBrushProperty, resourceKey);
        }

        private static bool TryParseNumber(string? text, out double value)
        {
            string raw = (text ?? "").Trim();
            value = 0;
            if (raw.Length == 0) return false;

            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static FrameworkElement WrapWithPlaceholder(TextBox textBox, string? placeholder, bool multiline)
        {
            if (string.IsNullOrWhiteSpace(placeholder)) return textBox;

            var grid = new Grid();
            grid.Children.Add(textBox);

            var hint = new TextBlock
            {
                Text = placeholder,
                FontSize = 12,
                IsHitTestVisible = false,
                TextTrimming = TextTrimming.CharacterEllipsis,
                // 13 = 1 边框 + 10 Padding + 2 TextBoxView 固定内缩：hint 要和框内文字首像素对齐，
                // 否则空框时的提示文字会比用户输入的字靠左（见 LESSONS.md 第 9 条）。
                Margin = multiline ? new Thickness(13, 9, 13, 0) : new Thickness(13, 0, 13, 0),
                VerticalAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

            void UpdateHint()
            {
                hint.Visibility = textBox.Text.Length == 0 && !textBox.IsKeyboardFocusWithin
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }

            textBox.TextChanged += (_, _) => UpdateHint();
            textBox.GotKeyboardFocus += (_, _) => UpdateHint();
            textBox.LostKeyboardFocus += (_, _) => UpdateHint();

            grid.Children.Add(hint);
            UpdateHint();
            return grid;
        }

        private static string BuildGesture(ModifierKeys modifiers, string mainKey)
        {
            var parts = new List<string>(4);
            if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Control");
            if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Windows");
            parts.Add(mainKey);
            return string.Join(",", parts);
        }

        private static string BuildGestureText(ModifierKeys modifiers, string? mainKey, bool isEnglish)
        {
            var parts = new List<string>(4);
            if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            if (mainKey != null) parts.Add(FormatKey(mainKey, isEnglish));

            return parts.Count == 0
                ? (isEnglish ? "Press a key combination…" : "按下组合键…")
                : string.Join(" + ", parts);
        }

        private static string FormatGesture(string gesture, bool isEnglish)
        {
            if (string.IsNullOrWhiteSpace(gesture)) return isEnglish ? "Not set" : "未设置";
            return FormatGestureParts(gesture, isEnglish);
        }

        private static string FormatGestureParts(string gesture, bool isEnglish)
        {
            string[] parts = gesture.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" + ", parts.Select(p => FormatKey(p.Trim(), isEnglish)));
        }

        private static string FormatKey(string key, bool isEnglish)
        {
            return key switch
            {
                "Control" => "Ctrl",
                "Windows" => "Win",
                "Return" => isEnglish ? "Enter" : "回车",
                "Escape" => "Esc",
                "Back" => "Backspace",
                "Space" => isEnglish ? "Space" : "空格",
                _ => key
            };
        }

        private static string? ToHotkeyKeyName(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return key.ToString();

            if (key >= Key.D0 && key <= Key.D9) return ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture);

            if (key >= Key.NumPad0 && key <= Key.NumPad9)
            {
                return "NumPad" + (key - Key.NumPad0).ToString(CultureInfo.InvariantCulture);
            }

            if (key >= Key.F1 && key <= Key.F24)
            {
                return "F" + ((int)(key - Key.F1) + 1).ToString(CultureInfo.InvariantCulture);
            }

            return key switch
            {
                Key.Space => "Space",
                Key.Enter => "Return",
                Key.Tab => "Tab",
                Key.Back => "Back",
                Key.Delete => "Delete",
                Key.Insert => "Insert",
                Key.Home => "Home",
                Key.End => "End",
                Key.PageUp => "PageUp",
                Key.PageDown => "PageDown",
                Key.Up => "Up",
                Key.Down => "Down",
                Key.Left => "Left",
                Key.Right => "Right",
                Key.PrintScreen => "PrintScreen",
                Key.Pause => "Pause",
                Key.Scroll => "Scroll",
                Key.Add => "Add",
                Key.Subtract => "Subtract",
                Key.Multiply => "Multiply",
                Key.Divide => "Divide",
                Key.Decimal => "Decimal",
                _ => null
            };
        }

    }
}
