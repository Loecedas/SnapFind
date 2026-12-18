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
        // ==================== 构建：容器 / 分组 ====================

        private static readonly SolidColorBrush SuccessBadgeBg = CreateFrozenBrush(0xEE, 0xFB, 0xF0);
        private static readonly SolidColorBrush SuccessBadgeBorder = CreateFrozenBrush(0xCC, 0xE8, 0xCD);
        private static readonly SolidColorBrush SuccessBadgeFg = CreateFrozenBrush(0x10, 0x7C, 0x10);

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private Row? CreateItem(PluginSettingDescriptor descriptor, Row? parent)
        {
            if (descriptor == null) return null;

            string type = descriptor.NormalizedType;
            if (type == PluginSettingTypes.Group) return CreateGroup(descriptor, parent);

            // action 行只在插件实现了 IPluginSettingsAction 时出现。
            if (type == PluginSettingTypes.Action && _actionRunner == null) return null;

            // 没有 Key 的设置项无法持久化；action 可以用 ActionId 兜底，其余直接跳过。
            if (string.IsNullOrWhiteSpace(descriptor.Key) && type != PluginSettingTypes.Action) return null;

            // 重复 Key 只渲染第一项：否则事件按 Key 回查会命中后一项，输入串台。
            string key = (descriptor.Key ?? "").Trim();
            if (key.Length > 0 && _rows.ContainsKey(key)) return null;

            var container = new StackPanel();
            var row = new Row
            {
                Descriptor = descriptor,
                Container = container,
                Parent = parent
            };
            _allRows.Add(row);

            if (key.Length > 0) _rows[key] = row;

            FrameworkElement control = BuildControl(row, type);
            row.Control ??= control;

            string description = descriptor.DescriptionFor(_isEnglish);
            var error = new TextBlock
            {
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            error.SetResourceReference(TextBlock.ForegroundProperty, "ThemeDanger");
            row.ErrorText = error;

            bool inlineRight = type is PluginSettingTypes.Bool or PluginSettingTypes.Enum or PluginSettingTypes.Hotkey or PluginSettingTypes.Action;

            var innerBody = new StackPanel { Margin = new Thickness(0, 11, 0, 11) };
            if (inlineRight)
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var textCol = new StackPanel { Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
                bool hasTextHeader = false;
                if (type != PluginSettingTypes.Action)
                {
                    textCol.Children.Add(BuildRowLabel(descriptor.LabelFor(_isEnglish), bottomMargin: 0));
                    hasTextHeader = true;
                }
                else
                {
                    string actionTitle = descriptor.TitleFor(_isEnglish);
                    string actionBadge = descriptor.BadgeFor(_isEnglish);
                    if (!string.IsNullOrWhiteSpace(actionTitle))
                    {
                        hasTextHeader = true;
                        if (string.IsNullOrWhiteSpace(actionBadge))
                        {
                            textCol.Children.Add(BuildRowLabel(actionTitle, bottomMargin: 0));
                        }
                        else
                        {
                            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                            titleRow.Children.Add(BuildRowLabel(actionTitle, bottomMargin: 0));
                            bool isSuccessTone = string.Equals(descriptor.BadgeTone, "success", StringComparison.OrdinalIgnoreCase);
                            var badgeBorder = new Border
                            {
                                CornerRadius = new CornerRadius(10),
                                BorderThickness = new Thickness(1),
                                Padding = new Thickness(8, 2, 8, 2),
                                Margin = new Thickness(8, 0, 0, 0),
                                VerticalAlignment = VerticalAlignment.Center
                            };
                            var badgeText = new TextBlock { Text = actionBadge, FontSize = 11 };
                            if (isSuccessTone)
                            {
                                badgeBorder.Background = Res("ThemeSuccessBg") as System.Windows.Media.Brush ?? SuccessBadgeBg;
                                badgeBorder.BorderBrush = Res("ThemeSuccessBorder") as System.Windows.Media.Brush ?? SuccessBadgeBorder;
                                badgeText.Foreground = Res("ThemeSuccess") as System.Windows.Media.Brush ?? SuccessBadgeFg;
                            }
                            else
                            {
                                badgeBorder.SetResourceReference(Border.BackgroundProperty, "SubtleNoteBg");
                                badgeBorder.SetResourceReference(Border.BorderBrushProperty, "BorderLight");
                                badgeText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                            }
                            badgeBorder.Child = badgeText;
                            titleRow.Children.Add(badgeBorder);
                            textCol.Children.Add(titleRow);
                        }
                    }
                }
                if (!string.IsNullOrWhiteSpace(description))
                {
                    textCol.Children.Add(BuildRowHint(description, topMargin: hasTextHeader ? 2 : 0));
                }

                if (type is PluginSettingTypes.Enum or PluginSettingTypes.Hotkey)
                {
                    control.MinWidth = 164;
                    control.HorizontalAlignment = HorizontalAlignment.Right;
                }
                control.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(textCol, 0);
                Grid.SetColumn(control, 1);
                grid.Children.Add(textCol);
                grid.Children.Add(control);

                innerBody.Children.Add(grid);
                innerBody.Children.Add(error);
            }
            else
            {
                innerBody.Children.Add(BuildRowLabel(descriptor.LabelFor(_isEnglish), bottomMargin: 6));
                innerBody.Children.Add(control);
                if (!string.IsNullOrWhiteSpace(description))
                {
                    innerBody.Children.Add(BuildRowHint(description, topMargin: 6));
                }
                innerBody.Children.Add(error);
            }

            if (LooksSensitivePlain(descriptor))
            {
                TextBlock warning = BuildRowHint(
                    _isEnglish
                        ? "Looks like a secret: declare this field as type secret (DPAPI-encrypted)."
                        : "疑似密钥字段：请让插件声明为 secret（DPAPI 加密）。",
                    topMargin: 6);
                warning.SetResourceReference(TextBlock.ForegroundProperty, "ThemeWarning");
                innerBody.Children.Add(warning);
            }

            if (parent != null)
            {
                container.Children.Add(innerBody);
            }
            else
            {
                var card = CreateGroupCardBorder(innerBody);
                card.Margin = new Thickness(0, 0, 0, 10);
                container.Children.Add(card);
            }

            return row;
        }

        private TextBlock BuildRowLabel(string text, double bottomMargin)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, bottomMargin)
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextMain");
            return label;
        }

        private TextBlock BuildRowHint(string text, double topMargin)
        {
            var hint = new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 16,
                Margin = new Thickness(0, topMargin, 0, 0)
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            return hint;
        }

        private static Border CreateGroupCardBorder(UIElement child)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 12, 0),
                Child = child
            };
            card.SetResourceReference(Border.BackgroundProperty, "CardBg");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderLight");
            return card;
        }

        private Row? CreateGroup(PluginSettingDescriptor descriptor, Row? parent)
        {
            string key = (descriptor.Key ?? "").Trim();
            if (key.Length > 0 && _rows.ContainsKey(key)) return null;

            var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 12) };
            var row = new Row
            {
                Descriptor = descriptor,
                Container = panel,
                Parent = parent,
                IsGroup = true
            };
            _allRows.Add(row);

            if (key.Length > 0) _rows[key] = row;

            string groupTitle = descriptor.LabelFor(_isEnglish);
            if (!string.IsNullOrWhiteSpace(groupTitle))
            {
                var header = new TextBlock
                {
                    Text = groupTitle,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(2, 0, 0, 6)
                };
                header.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                panel.Children.Add(header);
            }

            var childrenHost = new StackPanel();
            bool any = false;
            foreach (PluginSettingDescriptor child in descriptor.Items)
            {
                Row? childRow = CreateItem(child, row);
                if (childRow == null) continue;
                if (any)
                {
                    var divider = new Border { Height = 1 };
                    divider.SetResourceReference(Border.BackgroundProperty, "BorderLight");
                    childrenHost.Children.Add(divider);
                }
                childrenHost.Children.Add(childRow.Container);
                any = true;
            }

            if (!any)
            {
                // 整个分组都被跳过（例如只有 action 而插件没实现接口）：连标题一起收掉。
                _allRows.Remove(row);
                if (key.Length > 0) _rows.Remove(key);
                return null;
            }

            panel.Children.Add(CreateGroupCardBorder(childrenHost));
            return row;
        }

        // ==================== 构建：各类型控件 ====================

        private FrameworkElement BuildControl(Row row, string type)
        {
            PluginSettingDescriptor d = row.Descriptor;
            string key = (d.Key ?? "").Trim();

            switch (type)
            {
                case PluginSettingTypes.Bool:
                    return BuildBool(row, d);

                case PluginSettingTypes.Number:
                    return BuildTextBox(row, d, LoadNumber(d).ToString("0.###", CultureInfo.InvariantCulture), multiline: false, browse: false);

                case PluginSettingTypes.Text:
                    return BuildTextBox(row, d, LoadString(d), multiline: d.Multiline, browse: false);

                case PluginSettingTypes.Path:
                    return BuildTextBox(row, d, LoadString(d), multiline: false, browse: true);

                case PluginSettingTypes.Enum:
                    return BuildEnum(row, d);

                case PluginSettingTypes.Secret:
                    return BuildSecret(row, d);

                case PluginSettingTypes.Hotkey:
                    return BuildHotkey(row, d);

                case PluginSettingTypes.Action:
                    return BuildAction(row, d);

                default:
                    return BuildTextBox(row, d, LoadString(d), multiline: false, browse: false);
            }
        }

        private CheckBox BuildBool(Row row, PluginSettingDescriptor d)
        {
            var check = new CheckBox
            {
                IsChecked = LoadBool(d),
                Style = Res("FluentSwitchStyle") as Style ?? Res("FluentCheckBoxStyle") as Style,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            check.Checked += (_, _) => OnValueChanged((d.Key ?? "").Trim());
            check.Unchecked += (_, _) => OnValueChanged((d.Key ?? "").Trim());

            row.ReadText = () => check.IsChecked == true ? "true" : "false";
            return check;
        }

        private FrameworkElement BuildTextBox(Row row, PluginSettingDescriptor d, string initial, bool multiline, bool browse)
        {
            var textBox = new TextBox
            {
                Text = initial,
                Style = Res("PluginTextBoxStyle") as Style,
                VerticalAlignment = VerticalAlignment.Center
            };

            // 主题资源缺失时的兜底尺寸（颜色仍走 SetResourceReference）。
            if (textBox.Style == null)
            {
                textBox.Height = FieldHeight;
                textBox.Padding = new Thickness(10, 0, 10, 0);
                textBox.FontSize = 12.5;
                textBox.VerticalContentAlignment = VerticalAlignment.Center;
                textBox.BorderThickness = new Thickness(1);
            }

            textBox.SetResourceReference(Control.BackgroundProperty, "InputBg");
            textBox.SetResourceReference(Control.ForegroundProperty, "TextMain");
            textBox.SetResourceReference(Control.BorderBrushProperty, "BorderMedium");

            if (multiline)
            {
                textBox.AcceptsReturn = true;
                textBox.TextWrapping = TextWrapping.Wrap;
                textBox.MinHeight = 72;
                textBox.MaxHeight = 200;
                textBox.Height = double.NaN;
                textBox.Padding = new Thickness(10, 8, 10, 8);
                textBox.VerticalContentAlignment = VerticalAlignment.Top;
                textBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            }

            row.ChromeTargets.Add(textBox);
            row.Control = textBox;

            string key = (d.Key ?? "").Trim();
            row.ReadText = () => textBox.Text;

            if (!browse)
            {
                textBox.TextChanged += (_, _) => OnValueChanged(key);
                return WrapWithPlaceholder(textBox, d.Placeholder, multiline);
            }

            // path：输入框 + 「浏览…」按钮（不强制文件存在，用户也可以直接粘贴路径）。
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement decorated = WrapWithPlaceholder(textBox, d.Placeholder, multiline: false);
            Grid.SetColumn(decorated, 0);
            grid.Children.Add(decorated);

            var browseButton = new Button
            {
                Content = _isEnglish ? "Browse…" : "浏览…",
                Style = Res("ModernButton") as Style,
                Height = 30,
                FontSize = 12,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Focusable = false
            };
            browseButton.Click += (_, _) =>
            {
                try
                {
                    var dialog = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = _isEnglish ? "Select a file" : "选择文件",
                        CheckFileExists = false,
                        ValidateNames = false
                    };

                    string current = (textBox.Text ?? "").Trim();
                    if (current.Length > 0)
                    {
                        try
                        {
                            string? dir = System.IO.Path.GetDirectoryName(current);
                            if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir))
                            {
                                dialog.InitialDirectory = dir;
                            }
                        }
                        catch { }
                    }

                    Window? owner = Window.GetWindow(textBox);
                    bool? picked = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
                    if (picked == true && !string.IsNullOrWhiteSpace(dialog.FileName))
                    {
                        textBox.Text = dialog.FileName;
                    }
                }
                catch (Exception ex)
                {
                    try { DiagLog.Warn("Plugin", "settings browse failed: " + ex.Message); } catch { }
                }
            };
            Grid.SetColumn(browseButton, 1);
            grid.Children.Add(browseButton);

            textBox.TextChanged += (_, _) => OnValueChanged(key);
            return grid;
        }

        private ComboBox BuildEnum(Row row, PluginSettingDescriptor d)
        {
            var combo = new ComboBox
            {
                Height = FieldHeight,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 164
            };

            if (Res("ThemeComboBoxTemplate") is ControlTemplate template) combo.Template = template;
            if (Res("ThemeComboBoxItemStyle") is Style itemStyle) combo.ItemContainerStyle = itemStyle;
            combo.SetResourceReference(Control.BackgroundProperty, "InputBg");
            combo.SetResourceReference(Control.ForegroundProperty, "TextMain");
            combo.SetResourceReference(Control.BorderBrushProperty, "BorderMedium");

            for (int i = 0; i < d.Values.Count; i++)
            {
                // 显示名与存储值分离：Items 放显示名，SelectedIndex 映射回 Values。
                combo.Items.Add(d.ValueLabelAt(i, _isEnglish));
            }

            int selected = d.Values.FindIndex(v => string.Equals(v, LoadEnum(d), StringComparison.OrdinalIgnoreCase));
            combo.SelectedIndex = selected >= 0 ? selected : (d.Values.Count > 0 ? 0 : -1);

            row.ChromeTargets.Add(combo);
            row.ReadText = () =>
            {
                int index = combo.SelectedIndex;
                return index >= 0 && index < d.Values.Count ? d.Values[index] : "";
            };

            string key = (d.Key ?? "").Trim();
            combo.SelectionChanged += (_, _) => OnValueChanged(key);
            return combo;
        }

        private FrameworkElement BuildSecret(Row row, PluginSettingDescriptor d)
        {
            string initial = LoadSecret(d);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var password = new PasswordBox
            {
                Height = FieldHeight,
                FontSize = 12.5,
                Padding = new Thickness(10, 0, 10, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            if (Res("PluginPasswordBoxStyle") is Style passwordStyle) password.Style = passwordStyle;
            password.SetResourceReference(Control.BackgroundProperty, "InputBg");
            password.SetResourceReference(Control.ForegroundProperty, "TextMain");
            password.SetResourceReference(Control.BorderBrushProperty, "BorderMedium");

            var revealedBox = new TextBox
            {
                Text = initial,
                Style = Res("PluginTextBoxStyle") as Style,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (revealedBox.Style == null)
            {
                revealedBox.Height = FieldHeight;
                revealedBox.Padding = new Thickness(10, 0, 10, 0);
                revealedBox.FontSize = 12.5;
                revealedBox.BorderThickness = new Thickness(1);
            }
            revealedBox.SetResourceReference(Control.BackgroundProperty, "InputBg");
            revealedBox.SetResourceReference(Control.ForegroundProperty, "TextMain");
            revealedBox.SetResourceReference(Control.BorderBrushProperty, "BorderMedium");

            password.Password = initial;

            var toggle = new Button
            {
                Content = _isEnglish ? "Show" : "显示",
                Style = Res("ModernButton") as Style,
                Height = 30,
                FontSize = 12,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Focusable = false
            };

            bool revealed = false;
            bool syncing = false;

            row.ChromeTargets.Add(password);
            row.ChromeTargets.Add(revealedBox);
            row.Control = password;
            row.ReadText = () => revealed ? revealedBox.Text : password.Password;

            string key = (d.Key ?? "").Trim();

            password.PasswordChanged += (_, _) =>
            {
                if (syncing) return;

                syncing = true;
                revealedBox.Text = password.Password;
                syncing = false;
                OnValueChanged(key);
            };

            revealedBox.TextChanged += (_, _) =>
            {
                if (syncing) return;

                syncing = true;
                password.Password = revealedBox.Text;
                syncing = false;
                OnValueChanged(key);
            };

            toggle.Click += (_, _) =>
            {
                revealed = !revealed;
                syncing = true;
                if (revealed) revealedBox.Text = password.Password;
                else password.Password = revealedBox.Text;
                syncing = false;

                password.Visibility = revealed ? Visibility.Collapsed : Visibility.Visible;
                revealedBox.Visibility = revealed ? Visibility.Visible : Visibility.Collapsed;
                toggle.Content = revealed
                    ? (_isEnglish ? "Hide" : "隐藏")
                    : (_isEnglish ? "Show" : "显示");

                if (revealed)
                {
                    revealedBox.Focus();
                    revealedBox.CaretIndex = revealedBox.Text.Length;
                }
                else
                {
                    password.Focus();
                }
            };

            Grid.SetColumn(password, 0);
            grid.Children.Add(password);
            Grid.SetColumn(revealedBox, 0);
            grid.Children.Add(revealedBox);

            Grid.SetColumn(toggle, 1);
            grid.Children.Add(toggle);
            return grid;
        }

        private FrameworkElement BuildHotkey(Row row, PluginSettingDescriptor d)
        {
            string gesture = LoadHotkey(d);

            var border = new Border
            {
                Height = FieldHeight,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Focusable = true,
                Cursor = Cursors.Hand,
                FocusVisualStyle = Res("FocusRing") as Style
            };
            border.SetResourceReference(Border.BackgroundProperty, "InputBg");
            border.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var gestureText = new TextBlock
            {
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            gestureText.SetResourceReference(TextBlock.ForegroundProperty, "TextMain");
            Grid.SetColumn(gestureText, 0);
            grid.Children.Add(gestureText);

            var status = new TextBlock
            {
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            status.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            Grid.SetColumn(status, 1);
            grid.Children.Add(status);

            border.Child = grid;

            bool capturing = false;
            string current = gesture;

            void ApplyText()
            {
                gestureText.Text = FormatGesture(current, _isEnglish);
                status.Text = string.IsNullOrWhiteSpace(current)
                    ? (_isEnglish ? "Not set" : "未设置")
                    : (_isEnglish ? "Active" : "已生效");
            }

            void EndCapture()
            {
                capturing = false;
                border.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");
                ApplyText();
            }

            void BeginCapture()
            {
                capturing = true;
                border.SetResourceReference(Border.BorderBrushProperty, "BrandBlue");
                gestureText.Text = _isEnglish ? "Press a key combination…" : "按下组合键…";
                status.Text = _isEnglish ? "Esc cancels" : "Esc 取消";
            }

            row.ChromeTargets.Add(border);
            row.ReadText = () => current;

            string key = (d.Key ?? "").Trim();

            border.MouseLeftButtonDown += (_, e) =>
            {
                if (!capturing) BeginCapture();
                border.Focus();
                e.Handled = true;
            };

            border.LostKeyboardFocus += (_, _) =>
            {
                if (capturing) EndCapture();
            };

            border.PreviewKeyDown += (_, e) =>
            {
                if (!capturing)
                {
                    // 键盘用户也能进入捕获态；Esc 仍然交给弹窗关闭。
                    if (e.Key is Key.Enter or Key.Space)
                    {
                        BeginCapture();
                        e.Handled = true;
                    }
                    return;
                }

                e.Handled = true;
                Key keyPressed = e.Key == Key.System ? e.SystemKey : e.Key;

                if (keyPressed == Key.Escape)
                {
                    EndCapture();
                    return;
                }

                if (keyPressed == Key.Back)
                {
                    current = "";
                    EndCapture();
                    OnValueChanged(key);
                    return;
                }

                // 只按修饰键：等待主键，不写入。
                if (keyPressed is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                    or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                {
                    gestureText.Text = BuildGestureText(Keyboard.Modifiers, null, _isEnglish);
                    return;
                }

                string? mainKey = ToHotkeyKeyName(keyPressed);
                if (mainKey == null)
                {
                    gestureText.Text = _isEnglish ? "This key is not supported" : "该按键不支持";
                    return;
                }

                string candidate = BuildGesture(Keyboard.Modifiers, mainKey);
                if (!HotkeyGesture.TryParse(candidate, out HotkeyGesture parsed, out string _))
                {
                    gestureText.Text = _isEnglish ? "Invalid combination" : "组合不合法";
                    return;
                }

                current = parsed.ToString();
                EndCapture();
                OnValueChanged(key);
            };

            ApplyText();
            return border;
        }

        private FrameworkElement BuildAction(Row row, PluginSettingDescriptor d)
        {
            string actionId = string.IsNullOrWhiteSpace(d.ActionId) ? (d.Key ?? "").Trim() : d.ActionId!.Trim();

            bool isPrimary = string.Equals(d.ButtonStyle, "primary", StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Content = d.LabelFor(_isEnglish),
                Style = Res(isPrimary ? "PrimaryButton" : "ModernButton") as Style,
                Height = 30,
                FontSize = 12,
                Padding = new Thickness(14, 0, 14, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };

            row.IsAction = true;
            row.ChromeTargets.Add(button);
            row.ReadText = () => "";

            button.Click += (_, _) =>
            {
                bool ok;
                try
                {
                    ok = _actionRunner?.Invoke(actionId) == true;
                }
                catch
                {
                    ok = false;
                }

                SetRowError(row, ok
                    ? null
                    : (_isEnglish ? "The plugin did not handle this action." : "插件未处理该操作（未实现或执行失败）。"));
            };

            return button;
        }

    }
}
