using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WpfButton = System.Windows.Controls.Button;
using WpfCursors = System.Windows.Input.Cursors;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;
using WpfCornerRadius = System.Windows.CornerRadius;

namespace SnapFind
{
    /// <summary>
    /// 插件热键重绑：单独一个分部类，避免 SettingsWindow.Plugins.cs 继续膨胀
    /// （结构测试限制单个分部类 ≤1500 行）。
    ///
    /// 交互约定：**不是输入框**。热键不是文本，让用户手打 "Control,Shift,A" 既反直觉
    /// 又容易输错语法。这里用宿主「快捷键」页同款的**按键槽**：点一下槽位，直接按组合键。
    /// </summary>
    public partial class SettingsWindow
    {
        private void RebindPluginHotkey(PluginInfo plugin, PluginHotkeyInfo hotkey)
        {
            string idleText = string.IsNullOrWhiteSpace(hotkey.Gesture)
                ? Localization.NoHotkey
                : hotkey.Gesture.Replace(",", " + ");
            string waitingText = Localization.IsEnglish ? "Press a combination…" : "请按下组合键…";

            bool recording = false;
            string recorded = "";

            WpfBrush textMain = TryFindResource("TextMain") as WpfBrush
                ?? new WpfSolidColorBrush(WpfColor.FromRgb(0x0F, 0x17, 0x2A));
            WpfBrush textSub = TryFindResource("TextSecondary") as WpfBrush
                ?? new WpfSolidColorBrush(WpfColor.FromRgb(0x47, 0x55, 0x69));
            WpfBrush warn = TryFindResource("WarningInk") as WpfBrush
                ?? new WpfSolidColorBrush(WpfColor.FromRgb(0xB4, 0x53, 0x09));

            var slotText = new TextBlock
            {
                Text = idleText,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = textMain,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };

            // 按键槽：Stretch 撑满内容宽，高 40、圆角 6，底/描边跟随宿主输入框资源；
            // 不再用被拉宽的 ModernButton + MinWidth 死值，右侧不会多出空白方框。
            var slot = new Border
            {
                Height = 40,
                CornerRadius = new WpfCornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 12, 0),
                Cursor = WpfCursors.Hand,
                Focusable = true,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                ToolTip = Localization.IsEnglish
                    ? "Click here, then press the combination."
                    : "点这里后直接按下组合键。",
                Child = slotText
            };
            slot.SetResourceReference(Border.BackgroundProperty, "InputBg");
            slot.SetResourceReference(Border.BorderBrushProperty, "BorderLight");

            var status = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Foreground = textSub
            };

            void SetStatus(string text, bool isError)
            {
                status.Text = text;
                status.Foreground = isError ? warn : textSub;
            }

            void EnterRecording()
            {
                recording = true;
                recorded = "";
                slotText.Text = waitingText;
                slotText.FontWeight = FontWeights.Normal;
                SetStatus(Localization.IsEnglish
                    ? "Listening… press Esc to cancel."
                    : "正在录制…按 Esc 取消。", false);
            }

            void LeaveRecording(string text)
            {
                recording = false;
                slotText.Text = text;
                slotText.FontWeight = FontWeights.SemiBold;
                status.Text = "";
            }

            slot.MouseLeftButtonDown += (_, e) =>
            {
                if (recording) { LeaveRecording(idleText); return; }
                EnterRecording();
                slot.Focus();
                e.Handled = true;
            };

            slot.PreviewKeyDown += (_, e) =>
            {
                if (!recording) return;
                e.Handled = true;

                if (e.Key == Key.Escape)
                {
                    recorded = "";
                    LeaveRecording(idleText);
                    return;
                }

                Key key = e.Key == Key.System ? e.SystemKey : e.Key;

                // 纯修饰键不算组合，继续等主键
                if (key is Key.LeftCtrl or Key.RightCtrl
                    or Key.LeftAlt or Key.RightAlt
                    or Key.LeftShift or Key.RightShift
                    or Key.LWin or Key.RWin)
                {
                    return;
                }

                ModifierKeys modifiers = Keyboard.Modifiers;
                if (modifiers == ModifierKeys.None)
                {
                    SetStatus(Localization.IsEnglish
                        ? "Hold Ctrl, Alt, Shift or Win together with the key."
                        : "请同时按住 Ctrl / Alt / Shift / Win 之一。", true);
                    return;
                }

                var parts = new List<string>();
                if ((modifiers & ModifierKeys.Control) != 0) parts.Add("Control");
                if ((modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
                if ((modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
                if ((modifiers & ModifierKeys.Windows) != 0) parts.Add("Win");

                recorded = string.Join(",", parts) + "," + key;
                LeaveRecording(recorded.Replace(",", " + "));
            };

            // 内容宽 320、Stretch；提示语在上，状态语在下。
            var content = new StackPanel
            {
                Width = 320,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch
            };
            content.Children.Add(new TextBlock
            {
                Text = Localization.PluginHotkeyRebindHint,
                FontSize = 11.5,
                Foreground = textSub,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
            content.Children.Add(slot);
            content.Children.Add(status);

            // 打开即进入录制：少一次点击，也让用户立刻明白"这里要按组合键"而不是"填内容"
            slot.Loaded += (_, _) =>
            {
                slot.Focus();
                EnterRecording();
            };

            MessageBoxResult result = ModernDialog.Show(
                Localization.PluginHotkeyRebindTitle,
                Localization.WindowTitle,
                MessageBoxButton.OKCancel,
                MessageBoxImage.None,
                owner: this,
                confirmLabel: Localization.BtnSaveHotkey,
                cancelLabel: Localization.BtnCancel,
                customContent: content);

            if (result != MessageBoxResult.OK) return;

            // 没按任何键就点保存 = 保持原值，不要误清空
            string gestureToApply = string.IsNullOrWhiteSpace(recorded) ? hotkey.Gesture : recorded;
            (bool ok, string error) = PluginManager.TrySetPluginHotkey(plugin.Id, hotkey.Id, gestureToApply);
            if (!ok)
            {
                ModernDialog.Show(Localization.MsgInvalidHotkey, Localization.TitleWarning,
                    MessageBoxButton.OK, MessageBoxImage.Warning, owner: this, details: error);
                return;
            }

            // 保存热键只做热键层面的重绑，绝不重跑插件 Activate/Initialize 等 UI 副作用。
            if (string.Equals(plugin.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
            {
                try { HostActions.Current?.ReRegisterHotkeysOnly(); } catch { }
            }

            // 改键后条目数不变，必须强制重建卡片，新组合键才会重绘到胶囊上。
            RefreshPluginsList(force: true);
            RefreshPluginHotkeysInHotkeysTab();
        }

        private PluginInfo? _recordingPluginInfo;
        private PluginHotkeyInfo? _recordingPluginHotkey;
        private Border? _recordingPluginSlotBorder;
        private StackPanel? _recordingPluginKeycapsPanel;
        private string _recordingPluginPrevGesture = "";

        /// <summary>在控制中心「快捷键」页同步展示所有已启用插件的快捷键（合并在全局快捷键卡片内，支持行内录制与单独恢复默认）。</summary>
        private void RefreshPluginHotkeysInHotkeysTab()
        {
            if (PluginHotkeysListPanel == null || _isRecordingPlugin) return;

            List<PluginInfo> plugins;
            try
            {
                plugins = PluginManager.GetInstalledPlugins();
            }
            catch
            {
                PluginHotkeysListPanel.Children.Clear();
                PluginHotkeysListPanel.Visibility = Visibility.Collapsed;
                return;
            }

            var items = new List<(PluginInfo Plugin, PluginHotkeyInfo Hotkey)>();
            foreach (PluginInfo plugin in plugins)
            {
                if (!plugin.IsActive || plugin.Hotkeys.Count == 0) continue;
                foreach (PluginHotkeyInfo hk in plugin.Hotkeys)
                {
                    items.Add((plugin, hk));
                }
            }

            PluginHotkeysListPanel.Children.Clear();
            if (items.Count == 0)
            {
                PluginHotkeysListPanel.Visibility = Visibility.Collapsed;
                return;
            }

            PluginHotkeysListPanel.Visibility = Visibility.Visible;
            WpfBrush textMain = ThemeBrush("TextMain");
            WpfBrush textSub = ThemeBrush("TextSecondary");
            WpfBrush warnBrush = ThemeBrush("WarningInk");

            foreach ((PluginInfo plugin, PluginHotkeyInfo hotkey) in items)
            {
                var rowCard = new Border
                {
                    CornerRadius = new WpfCornerRadius(8),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                rowCard.SetResourceReference(Border.BackgroundProperty, "SubtleNoteBg");
                rowCard.SetResourceReference(Border.BorderBrushProperty, "BorderLight");

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var infoStack = new StackPanel
                {
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                infoStack.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrWhiteSpace(hotkey.Description) ? hotkey.Description : plugin.Name,
                    FontSize = 14,
                    Foreground = textMain,
                    TextWrapping = TextWrapping.Wrap
                });

                var subLine = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                subLine.Children.Add(new TextBlock
                {
                    Text = plugin.Name,
                    FontSize = 12,
                    Foreground = textSub,
                    VerticalAlignment = VerticalAlignment.Center
                });
                if (!hotkey.IsRegistered && !string.IsNullOrWhiteSpace(hotkey.Gesture))
                {
                    subLine.Children.Add(new TextBlock
                    {
                        Text = " · " + Localization.PluginHotkeyConflict,
                        FontSize = 11.5,
                        Foreground = warnBrush,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                infoStack.Children.Add(subLine);
                Grid.SetColumn(infoStack, 0);
                grid.Children.Add(infoStack);

                var rightPanel = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var keycapsPanel = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                ParseGestureParts(hotkey.Gesture, out string modifiers, out string key);
                RenderKeycaps(keycapsPanel, modifiers, key);

                var slotBorder = new Border
                {
                    Width = 200,
                    Height = 38,
                    CornerRadius = new WpfCornerRadius(4),
                    BorderThickness = new Thickness(1),
                    Cursor = WpfCursors.Hand,
                    Child = keycapsPanel
                };
                slotBorder.SetResourceReference(Border.BackgroundProperty, "CardBg");
                slotBorder.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");
                Motion.SetPressScale(slotBorder, true);
                slotBorder.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    if (_isRecordingPlugin && ReferenceEquals(_recordingPluginSlotBorder, slotBorder))
                    {
                        CancelPluginHotkeyRecording();
                        return;
                    }
                    StartRecordingPluginHotkey(plugin, hotkey, slotBorder, keycapsPanel);
                };

                var resetBtn = new WpfButton
                {
                    Style = _styleModernButton,
                    Width = 32,
                    Height = 32,
                    Padding = new Thickness(0),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = Localization.BtnResetHotkeys
                };
                if (TryFindResource("GeoRotate") is System.Windows.Media.Geometry geoRotate)
                {
                    var path = new System.Windows.Shapes.Path
                    {
                        Data = geoRotate,
                        Style = TryFindResource("IconGlyphStyle") as Style
                    };
                    path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextSecondary");
                    var canvas = new Canvas { Width = 24, Height = 24 };
                    canvas.Children.Add(path);
                    resetBtn.Content = new Viewbox
                    {
                        Width = 13,
                        Height = 13,
                        Stretch = System.Windows.Media.Stretch.Uniform,
                        Child = canvas
                    };
                }
                resetBtn.Click += (_, e) =>
                {
                    e.Handled = true;
                    ResetSinglePluginHotkeyToDefault(plugin, hotkey);
                };

                rightPanel.Children.Add(slotBorder);
                rightPanel.Children.Add(resetBtn);
                Grid.SetColumn(rightPanel, 1);
                grid.Children.Add(rightPanel);

                rowCard.Child = grid;
                PluginHotkeysListPanel.Children.Add(rowCard);
            }
        }

        private void StartRecordingPluginHotkey(PluginInfo plugin, PluginHotkeyInfo hotkey, Border slotBorder, StackPanel keycapsPanel)
        {
            if (Environment.TickCount64 - _lastPluginCancelTick < 200) return;

            CancelAnyActiveHotkeyRecording();
            ShowStatusDefault();

            // 必须先标记录制状态，再做热键注销，避免 RefreshPluginsList 重建列表把当前槽位拆离可视树
            _recordingPluginPrevGesture = hotkey.Gesture ?? "";
            _recordingPluginInfo = plugin;
            _recordingPluginHotkey = hotkey;
            _recordingPluginSlotBorder = slotBorder;
            _recordingPluginKeycapsPanel = keycapsPanel;
            SetRecordingSlot(HotkeySlot.Plugin);
            try { Keyboard.Focus(this); } catch { }

            // 临时注销原热键（保证重按原组合键也能成功）；若点其他空白处则保持清空，若按 Esc 则恢复原热键
            PluginManager.ClearPluginHotkey(plugin.Id, hotkey.Id);
            if (string.Equals(plugin.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
            {
                try { HostActions.Current?.ReRegisterHotkeysOnly(); } catch { }
            }

            slotBorder.BorderBrush = ThemeBrush("ThemeAccent");
            Motion.StartBreathing(slotBorder, AccentColor());

            AnimateCrossFade(keycapsPanel, () =>
            {
                keycapsPanel.Children.Clear();
                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Fill = ThemeBrush("ThemeAccent"),
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var text = new TextBlock
                {
                    Text = Localization.TipPressHotkeyPrompt,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeBrush("ThemeAccent"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                keycapsPanel.Children.Add(dot);
                keycapsPanel.Children.Add(text);
            });
        }

        private void CancelPluginHotkeyRecording()
        {
            if (!_isRecordingPlugin) return;
            Border? slotBorder = _recordingPluginSlotBorder;
            StackPanel? keycapsPanel = _recordingPluginKeycapsPanel;
            PluginInfo? plugin = _recordingPluginInfo;
            PluginHotkeyInfo? hk = _recordingPluginHotkey;
            string prevGesture = _recordingPluginPrevGesture;

            _recordingPluginInfo = null;
            _recordingPluginHotkey = null;
            _recordingPluginSlotBorder = null;
            _recordingPluginKeycapsPanel = null;
            _recordingPluginPrevGesture = "";
            EndRecording(HotkeySlot.Plugin, cancelled: true);

            if (plugin != null && hk != null && !string.IsNullOrWhiteSpace(prevGesture))
            {
                PluginManager.TrySetPluginHotkey(plugin.Id, hk.Id, prevGesture);
                if (string.Equals(plugin.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
                {
                    try { HostActions.Current?.ReRegisterHotkeysOnly(); } catch { }
                }
                hk.Gesture = prevGesture;
            }

            if (slotBorder != null)
            {
                slotBorder.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");
                Motion.StopBreathing(slotBorder);
            }
            if (keycapsPanel != null)
            {
                ParseGestureParts(prevGesture, out string modifiers, out string key);
                AnimateCrossFade(keycapsPanel, () => RenderKeycaps(keycapsPanel, modifiers, key));
            }
            RefreshPluginsList(force: true);
        }

        private void ClearPluginHotkeyRecording()
        {
            if (!_isRecordingPlugin) return;
            Border? slotBorder = _recordingPluginSlotBorder;
            StackPanel? keycapsPanel = _recordingPluginKeycapsPanel;
            PluginHotkeyInfo? hk = _recordingPluginHotkey;

            if (hk != null) hk.Gesture = "";
            _recordingPluginInfo = null;
            _recordingPluginHotkey = null;
            _recordingPluginSlotBorder = null;
            _recordingPluginKeycapsPanel = null;
            _recordingPluginPrevGesture = "";
            EndRecording(HotkeySlot.Plugin, cancelled: true);

            if (slotBorder != null)
            {
                slotBorder.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");
                Motion.StopBreathing(slotBorder);
            }
            if (keycapsPanel != null)
            {
                AnimateCrossFade(keycapsPanel, () => RenderKeycaps(keycapsPanel, "", ""));
            }
            ShowSavedStatus();
            RefreshPluginsList(force: true);
        }

        private void HandlePluginHotkeyKey(System.Windows.Input.KeyEventArgs e)
        {
            e.Handled = true;
            if (!_isRecordingPlugin || _recordingPluginInfo == null || _recordingPluginHotkey == null) return;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                CancelPluginHotkeyRecording();
                return;
            }
            if ((key == Key.Back || key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None)
            {
                ClearPluginHotkeyRecording();
                return;
            }

            if (key is Key.LeftCtrl or Key.RightCtrl
                or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift
                or Key.LWin or Key.RWin)
            {
                return;
            }

            var sb = new System.Text.StringBuilder();
            ModifierKeys modifiers = Keyboard.Modifiers;
            if ((modifiers & ModifierKeys.Control) != 0) sb.Append("Control,");
            if ((modifiers & ModifierKeys.Alt) != 0) sb.Append("Alt,");
            if ((modifiers & ModifierKeys.Shift) != 0) sb.Append("Shift,");
            if ((modifiers & ModifierKeys.Windows) != 0) sb.Append("Windows,");
            string modStr = sb.ToString().TrimEnd(',');
            string keyName = key.ToString();

            if (NeedsModifier(modStr, keyName)) return;

            string gesture = string.IsNullOrEmpty(modStr) ? keyName : $"{modStr},{keyName}";
            PluginInfo plugin = _recordingPluginInfo;
            PluginHotkeyInfo hotkey = _recordingPluginHotkey;

            (bool ok, string error) = PluginManager.TrySetPluginHotkey(plugin.Id, hotkey.Id, gesture);
            if (!ok)
            {
                ShowStatusError(error);
                CancelPluginHotkeyRecording();
                return;
            }

            if (string.Equals(plugin.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
            {
                try { HostActions.Current?.ReRegisterHotkeysOnly(); } catch { }
            }

            hotkey.Gesture = gesture;
            Border? slotBorder = _recordingPluginSlotBorder;
            StackPanel? keycapsPanel = _recordingPluginKeycapsPanel;
            _recordingPluginInfo = null;
            _recordingPluginHotkey = null;
            _recordingPluginSlotBorder = null;
            _recordingPluginKeycapsPanel = null;
            EndRecording(HotkeySlot.Plugin, cancelled: false);

            if (slotBorder != null)
            {
                slotBorder.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");
                Motion.StopBreathing(slotBorder);
            }
            if (keycapsPanel != null)
            {
                AnimateCrossFade(keycapsPanel, () => RenderKeycaps(keycapsPanel, modStr, keyName));
            }

            ShowSavedStatus();
            RefreshPluginsList(force: true);
        }

        private void ResetSinglePluginHotkeyToDefault(PluginInfo plugin, PluginHotkeyInfo hotkey)
        {
            CancelAnyActiveHotkeyRecording();
            (bool ok, string error) = PluginManager.ResetPluginHotkeyToDefault(plugin.Id, hotkey.Id);
            if (!ok)
            {
                ShowStatusError(error);
                return;
            }
            if (string.Equals(plugin.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
            {
                try { HostActions.Current?.ReRegisterHotkeysOnly(); } catch { }
            }
            ShowSavedStatus();
            RefreshPluginsList(force: true);
            RefreshPluginHotkeysInHotkeysTab();
        }

        private void ResetAllPluginHotkeysToDefault()
        {
            List<PluginInfo> plugins;
            try { plugins = PluginManager.GetInstalledPlugins(); }
            catch { return; }

            bool anyTranslation = false;
            foreach (PluginInfo plugin in plugins)
            {
                if (!plugin.IsActive || plugin.Hotkeys.Count == 0) continue;
                foreach (PluginHotkeyInfo hk in plugin.Hotkeys)
                {
                    PluginManager.ResetPluginHotkeyToDefault(plugin.Id, hk.Id);
                    if (string.Equals(plugin.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
                    {
                        anyTranslation = true;
                    }
                }
            }
            if (anyTranslation)
            {
                try { HostActions.Current?.ReRegisterHotkeysOnly(); } catch { }
            }
            RefreshPluginsList(force: true);
            RefreshPluginHotkeysInHotkeysTab();
        }

        private static void ParseGestureParts(string? gesture, out string modifiers, out string key)
        {
            modifiers = "";
            key = "";
            if (string.IsNullOrWhiteSpace(gesture)) return;

            string[] parts = gesture.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) return;
            key = parts[^1];
            if (parts.Length > 1)
            {
                modifiers = string.Join(",", parts, 0, parts.Length - 1);
            }
        }
    }
}
