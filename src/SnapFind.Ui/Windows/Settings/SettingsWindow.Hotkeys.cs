using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Microsoft.Win32;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;


namespace SnapFind
{
    public partial class SettingsWindow
    {
        // --- Settings Page Code ---

        /// <summary>取主题画笔：深浅色与系统强调色统一来源，禁止在代码里写死颜色。</summary>
        private System.Windows.Media.Brush ThemeBrush(string key)
            => (TryFindResource(key) as System.Windows.Media.Brush) ?? System.Windows.Media.Brushes.Transparent;

        private System.Windows.Media.Color AccentColor()
            => (ThemeBrush("ThemeAccent") as System.Windows.Media.SolidColorBrush)?.Color ?? System.Windows.Media.Color.FromRgb(0, 103, 192);

        private void RenderKeycaps(StackPanel panel, string modifiers, string key)
        {
            panel.Children.Clear();
            if (string.IsNullOrEmpty(key))
            {
                panel.Children.Add(new TextBlock { Text = Localization.NoHotkey, FontSize = 11.5, Foreground = _brushSubText, VerticalAlignment = VerticalAlignment.Center });
                return;
            }

            var parts = new List<string>();
            if (!string.IsNullOrEmpty(modifiers))
            {
                foreach (var mod in modifiers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    parts.Add(mod switch
                    {
                        "Control" => "Ctrl",
                        "Windows" => "Win",
                        _ => mod
                    });
                }
            }
            parts.Add(DisplayKeyName(key));

            for (int i = 0; i < parts.Count; i++)
            {
                bool isLast = i == parts.Count - 1;
                // v4：键帽统一中性外观（与 HotkeysTab 里的静态 KeycapBorder/KeycapText 同规格）
                var keyBorder = new Border
                {
                    Background = ThemeBrush("SubtleNoteBg"),
                    BorderBrush = ThemeBrush("BorderMedium"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(8, 2, 8, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    SnapsToDevicePixels = true
                };

                keyBorder.Child = new TextBlock
                {
                    Text = parts[i],
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeBrush("TextMain"),
                    VerticalAlignment = VerticalAlignment.Center
                };

                panel.Children.Add(keyBorder);

                if (!isLast)
                {
                    panel.Children.Add(new TextBlock
                    {
                        Text = "+",
                        FontSize = 11,
                        Foreground = _brushSubText,
                        Margin = new Thickness(4, 0, 4, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
            }
        }

        /// <summary>把 WPF Key 枚举名转成界面上显示的键名（Ctrl/Alt 等技术词保持原样，不做翻译）。</summary>
        private static string DisplayKeyName(string key)
        {
            if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]))
            {
                return key.Substring(1);
            }
            if (key.StartsWith("NumPad", StringComparison.Ordinal) && key.Length == 7 && char.IsDigit(key[6]))
            {
                return "Num " + key.Substring(6);
            }
            return key switch
            {
                "OemPlus" => "+",
                "OemMinus" => "-",
                "OemComma" => ",",
                "OemPeriod" => ".",
                "OemQuestion" => "/",
                "OemSemicolon" => ";",
                "OemQuotes" => "'",
                "OemOpenBrackets" => "[",
                "OemCloseBrackets" => "]",
                "OemPipe" => "\\",
                "OemTilde" => "`",
                "Return" => "Enter",
                "Capital" => "CapsLock",
                "Next" => "PageDown",
                "Prior" => "PageUp",
                "Space" => "Space",
                _ => key
            };
        }

        private static void AnimateCrossFade(UIElement element, Action updateAction)
        {
            var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(70));
            fadeOut.Completed += (s, e) =>
            {
                updateAction();
                var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(110))
                {
                    DecelerationRatio = 0.8
                };
                element.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            };
            element.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        /// <summary>正在等待按键的快捷键槽位。旧实现用两个 bool 表示同一件事，
        /// 存在「两个都为 true」「都忘记置回」等非法状态；现在只有一个来源。</summary>
        private enum HotkeySlot { None, Screenshot, ControlPanel, Plugin }

        private HotkeySlot _recordingSlot = HotkeySlot.None;
        // 两个槽位各自的“刚取消”时间戳：防止“失焦取消 → 同一次点击又立刻重开”的抖动。
        private long _lastScreenshotCancelTick = 0;
        private long _lastPanelCancelTick = 0;
        private long _lastPluginCancelTick = 0;

        private bool _isRecordingScreenshot => _recordingSlot == HotkeySlot.Screenshot;
        private bool _isRecordingPanel => _recordingSlot == HotkeySlot.ControlPanel;
        private bool _isRecordingPlugin => _recordingSlot == HotkeySlot.Plugin;

        private string _prevScreenshotModifiers = "";
        private string _prevScreenshotKey = "";
        private string _prevPanelModifiers = "";
        private string _prevPanelKey = "";

        /// <summary>统一入口：录制槽位互斥，切换时不需要调用方手动清理另一个 bool。</summary>
        private void SetRecordingSlot(HotkeySlot slot)
        {
            _recordingSlot = slot;
        }

        /// <summary>结束录制（取消或完成）。取消时记录时间戳，防止同一次点击立刻重开。</summary>
        private void EndRecording(HotkeySlot slot, bool cancelled)
        {
            _recordingSlot = HotkeySlot.None;
            if (cancelled)
            {
                if (slot == HotkeySlot.Screenshot) _lastScreenshotCancelTick = Environment.TickCount64;
                else if (slot == HotkeySlot.ControlPanel) _lastPanelCancelTick = Environment.TickCount64;
                else if (slot == HotkeySlot.Plugin) _lastPluginCancelTick = Environment.TickCount64;
            }
            // 结束录制后把键盘焦点交还窗口，避免后续在同一窗口再次录制时收不到按键/Esc
            try { Keyboard.Focus(this); } catch { }
        }

        private void CancelAnyActiveHotkeyRecording()
        {
            if (_isRecordingScreenshot) CancelScreenshotRecording();
            else if (_isRecordingPanel) CancelControlPanelRecording();
            else if (_isRecordingPlugin) CancelPluginHotkeyRecording();
        }

        private void ClearActiveHotkeyOnBlankClick()
        {
            if (_isRecordingScreenshot) ClearScreenshotRecording();
            else if (_isRecordingPanel) ClearControlPanelRecording();
            else if (_isRecordingPlugin) ClearPluginHotkeyRecording();
        }

        private void StartRecordingScreenshot()
        {
            if (Environment.TickCount64 - _lastScreenshotCancelTick < 200)
            {
                return;
            }

            CancelAnyActiveHotkeyRecording();
            ShowStatusDefault();

            // 暂存旧热键并临时注销系统占用（保证重按原组合键也能成功）；若按 Esc/再点槽位则恢复，若点其他空白处则清空
            _prevScreenshotModifiers = _recordedModifiers;
            _prevScreenshotKey = _recordedKey;
            _recordedModifiers = "";
            _recordedKey = "";
            ApplyRecordedHotkeys();

            SetRecordingSlot(HotkeySlot.Screenshot);
            try { Keyboard.Focus(this); } catch { }

            if (ScreenshotSlotBorder != null)
            {
                ScreenshotSlotBorder.BorderBrush = ThemeBrush("ThemeAccent");
                // 录制等待态：呼吸脉冲，明确提示“正在等待按键”
                Motion.StartBreathing(ScreenshotSlotBorder, AccentColor());
            }

            if (ScreenshotActionText != null)
            {
                AnimateCrossFade(ScreenshotActionText, () => ScreenshotActionText.Text = Localization.HotkeyRecordingHint);
            }

            if (ScreenshotKeycapsPanel != null)
            {
                AnimateCrossFade(ScreenshotKeycapsPanel, () =>
                {
                    ScreenshotKeycapsPanel.Children.Clear();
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
                    ScreenshotKeycapsPanel.Children.Add(dot);
                    ScreenshotKeycapsPanel.Children.Add(text);
                });
            }
        }

        private void CancelScreenshotRecording()
        {
            if (!_isRecordingScreenshot) return;
            _recordedModifiers = _prevScreenshotModifiers;
            _recordedKey = _prevScreenshotKey;
            EndRecording(HotkeySlot.Screenshot, cancelled: true);
            UpdateHotkeyTextBoxDisplay(animate: true);
            ApplyRecordedHotkeys();
        }

        private void ClearScreenshotRecording()
        {
            if (!_isRecordingScreenshot) return;
            _recordedModifiers = "";
            _recordedKey = "";
            EndRecording(HotkeySlot.Screenshot, cancelled: true);
            UpdateHotkeyTextBoxDisplay(animate: true);
            MarkDirty();
            ApplyRecordedHotkeys();
        }

        private void StartRecordingControlPanel()
        {
            if (Environment.TickCount64 - _lastPanelCancelTick < 200)
            {
                return;
            }

            CancelAnyActiveHotkeyRecording();
            ShowStatusDefault();

            // 暂存旧热键并临时注销系统占用（保证重按原组合键也能成功）；若按 Esc/再点槽位则恢复，若点其他空白处则清空
            _prevPanelModifiers = _recordedControlPanelModifiers;
            _prevPanelKey = _recordedControlPanelKey;
            _recordedControlPanelModifiers = "";
            _recordedControlPanelKey = "";
            ApplyRecordedHotkeys();

            SetRecordingSlot(HotkeySlot.ControlPanel);
            try { Keyboard.Focus(this); } catch { }

            if (ControlPanelSlotBorder != null)
            {
                ControlPanelSlotBorder.BorderBrush = ThemeBrush("ThemeAccent");
                // 录制等待态：呼吸脉冲，明确提示“正在等待按键”
                Motion.StartBreathing(ControlPanelSlotBorder, AccentColor());
            }

            if (ControlPanelActionText != null)
            {
                AnimateCrossFade(ControlPanelActionText, () => ControlPanelActionText.Text = Localization.HotkeyRecordingHint);
            }

            if (ControlPanelKeycapsPanel != null)
            {
                AnimateCrossFade(ControlPanelKeycapsPanel, () =>
                {
                    ControlPanelKeycapsPanel.Children.Clear();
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
                    ControlPanelKeycapsPanel.Children.Add(dot);
                    ControlPanelKeycapsPanel.Children.Add(text);
                });
            }
        }

        private void CancelControlPanelRecording()
        {
            if (!_isRecordingPanel) return;
            _recordedControlPanelModifiers = _prevPanelModifiers;
            _recordedControlPanelKey = _prevPanelKey;
            EndRecording(HotkeySlot.ControlPanel, cancelled: true);
            UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
            ApplyRecordedHotkeys();
        }

        private void ClearControlPanelRecording()
        {
            if (!_isRecordingPanel) return;
            _recordedControlPanelModifiers = "";
            _recordedControlPanelKey = "";
            EndRecording(HotkeySlot.ControlPanel, cancelled: true);
            UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
            MarkDirty();
            ApplyRecordedHotkeys();
        }

        internal void HotkeySlot_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_isRecordingScreenshot)
            {
                CancelScreenshotRecording();
                return;
            }

            if (_isRecordingPanel)
            {
                CancelControlPanelRecording();
            }

            StartRecordingScreenshot();
        }

        internal void ControlPanelHotkeySlot_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_isRecordingPanel)
            {
                CancelControlPanelRecording();
                return;
            }

            if (_isRecordingScreenshot)
            {
                CancelScreenshotRecording();
            }

            StartRecordingControlPanel();
        }

        internal void HotkeyTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            CancelScreenshotRecording();
        }

        internal void ControlPanelHotkeyTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            CancelControlPanelRecording();
        }

        private void UpdateHotkeyTextBoxDisplay(bool animate = false)
        {
            void Apply()
            {
                if (ScreenshotActionText != null)
                {
                    ScreenshotActionText.Text = Localization.BtnEditHotkey;
                }
                if (ScreenshotSlotBorder != null)
                {
                    ScreenshotSlotBorder.BorderBrush = (System.Windows.Media.Brush)FindResource("BorderLight");
                    Motion.StopBreathing(ScreenshotSlotBorder);
                }
                if (ScreenshotKeycapsPanel != null)
                {
                    RenderKeycaps(ScreenshotKeycapsPanel, _recordedModifiers, _recordedKey);
                }
                if (string.IsNullOrEmpty(_recordedKey))
                {
                    HotkeyTextBox.Text = Localization.NoHotkey;
                    return;
                }
                string mods = _recordedModifiers.Replace(",", " + ");
                if (string.IsNullOrEmpty(mods))
                {
                    HotkeyTextBox.Text = _recordedKey;
                }
                else
                {
                    HotkeyTextBox.Text = mods + " + " + _recordedKey;
                }
            }

            if (animate && ScreenshotKeycapsPanel != null && ScreenshotActionText != null)
            {
                AnimateCrossFade(ScreenshotActionText, () => ScreenshotActionText.Text = Localization.BtnEditHotkey);
                AnimateCrossFade(ScreenshotKeycapsPanel, Apply);
            }
            else
            {
                Apply();
            }
        }

        internal void HotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            HandleHotkeyKey(false, e);
        }

        private void UpdateControlPanelHotkeyTextBoxDisplay(bool animate = false)
        {
            void Apply()
            {
                if (ControlPanelActionText != null)
                {
                    ControlPanelActionText.Text = Localization.BtnEditHotkey;
                }
                if (ControlPanelSlotBorder != null)
                {
                    ControlPanelSlotBorder.BorderBrush = (System.Windows.Media.Brush)FindResource("BorderLight");
                    Motion.StopBreathing(ControlPanelSlotBorder);
                }
                if (ControlPanelKeycapsPanel != null)
                {
                    RenderKeycaps(ControlPanelKeycapsPanel, _recordedControlPanelModifiers, _recordedControlPanelKey);
                }
                if (string.IsNullOrEmpty(_recordedControlPanelKey))
                {
                    ControlPanelHotkeyTextBox.Text = Localization.NoHotkey;
                    return;
                }
                string mods = _recordedControlPanelModifiers.Replace(",", " + ");
                if (string.IsNullOrEmpty(mods))
                {
                    ControlPanelHotkeyTextBox.Text = _recordedControlPanelKey;
                }
                else
                {
                    ControlPanelHotkeyTextBox.Text = mods + " + " + _recordedControlPanelKey;
                }
            }

            if (animate && ControlPanelKeycapsPanel != null && ControlPanelActionText != null)
            {
                AnimateCrossFade(ControlPanelActionText, () => ControlPanelActionText.Text = Localization.BtnEditHotkey);
                AnimateCrossFade(ControlPanelKeycapsPanel, Apply);
            }
            else
            {
                Apply();
            }
        }

        internal void ControlPanelHotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            HandleHotkeyKey(true, e);
        }

        /// <summary>录制态下窗口级按键捕获：不再依赖隐藏 TextBox 的焦点，避免触发滚动。</summary>
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_isRecordingScreenshot)
            {
                HandleHotkeyKey(false, e);
            }
            else if (_isRecordingPanel)
            {
                HandleHotkeyKey(true, e);
            }
            else if (_isRecordingPlugin)
            {
                HandlePluginHotkeyKey(e);
            }
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (_recordingSlot == HotkeySlot.None) return;

            DependencyObject? source = e.OriginalSource as DependencyObject;
            if (_isRecordingScreenshot && ScreenshotSlotBorder != null && IsDescendantOf(source, ScreenshotSlotBorder)) return;
            if (_isRecordingPanel && ControlPanelSlotBorder != null && IsDescendantOf(source, ControlPanelSlotBorder)) return;
            if (_isRecordingPlugin && _recordingPluginSlotBorder != null && IsDescendantOf(source, _recordingPluginSlotBorder)) return;

            // 点击其他空白处才算清空此快捷键
            ClearActiveHotkeyOnBlankClick();
        }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            if (_recordingSlot != HotkeySlot.None)
            {
                CancelAnyActiveHotkeyRecording();
            }
        }

        private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
        {
            while (node != null)
            {
                if (ReferenceEquals(node, ancestor)) return true;
                node = node is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(node)
                    : LogicalTreeHelper.GetParent(node);
            }
            return false;
        }

        private void CancelHotkeyRecord_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (_isRecordingScreenshot)
            {
                CancelScreenshotRecording();
            }
            else if (_isRecordingPanel)
            {
                CancelControlPanelRecording();
            }
        }

        private void HandleHotkeyKey(bool isPanel, KeyEventArgs e)
        {
            e.Handled = true;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.Escape)
            {
                if (isPanel) CancelControlPanelRecording(); else CancelScreenshotRecording();
                return;
            }

            if (key == Key.LeftCtrl || key == Key.RightCtrl ||
                key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift ||
                key == Key.LWin || key == Key.RWin)
            {
                return;
            }

            if ((key == Key.Back || key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None)
            {
                if (isPanel)
                {
                    _recordedControlPanelModifiers = "";
                    _recordedControlPanelKey = "";
                    EndRecording(HotkeySlot.ControlPanel, cancelled: false);
                    UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
                }
                else
                {
                    _recordedModifiers = "";
                    _recordedKey = "";
                    EndRecording(HotkeySlot.Screenshot, cancelled: false);
                    UpdateHotkeyTextBoxDisplay(animate: true);
                }
                MarkDirty();
                ApplyRecordedHotkeys();
                return;
            }

            var sb = new StringBuilder();
            var modifiers = Keyboard.Modifiers;
            if ((modifiers & ModifierKeys.Control) != 0) sb.Append("Control,");
            if ((modifiers & ModifierKeys.Alt) != 0) sb.Append("Alt,");
            if ((modifiers & ModifierKeys.Shift) != 0) sb.Append("Shift,");
            if ((modifiers & ModifierKeys.Windows) != 0) sb.Append("Windows,");

            string modStr = sb.ToString();
            if (modStr.EndsWith(","))
            {
                modStr = modStr.Substring(0, modStr.Length - 1);
            }

            // 无修饰键的裸键会吞掉正常输入：直接忽略并保持录制状态，不弹提示（规则已写在卡片说明里）。
            string keyName = key.ToString();
            if (NeedsModifier(modStr, keyName)) return;

            // 仅记录到界面，点击“保存”后再写入配置并重新注册
            if (isPanel)
            {
                _recordedControlPanelModifiers = modStr;
                _recordedControlPanelKey = keyName;
                EndRecording(HotkeySlot.ControlPanel, cancelled: false);
                UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
            }
            else
            {
                _recordedModifiers = modStr;
                _recordedKey = keyName;
                EndRecording(HotkeySlot.Screenshot, cancelled: false);
                UpdateHotkeyTextBoxDisplay(animate: true);
            }
            MarkDirty();
            ApplyRecordedHotkeys();
        }

        /// <summary>录制完成后立即写入配置并重新注册全局热键，并校验注册结果。</summary>
        private void ApplyRecordedHotkeys()
        {
            bool screenshotDisabled = string.IsNullOrWhiteSpace(_recordedKey);
            bool panelDisabled = string.IsNullOrWhiteSpace(_recordedControlPanelKey);

            if (NeedsModifier(_recordedModifiers, _recordedKey))
            {
                _recordedModifiers = ConfigManager.Current.HotkeyModifiers;
                _recordedKey = ConfigManager.Current.HotkeyKey;
                UpdateHotkeyTextBoxDisplay(animate: true);
                return;
            }

            if (NeedsModifier(_recordedControlPanelModifiers, _recordedControlPanelKey))
            {
                _recordedControlPanelModifiers = ConfigManager.Current.ControlPanelHotkeyModifiers;
                _recordedControlPanelKey = ConfigManager.Current.ControlPanelHotkeyKey;
                UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
                return;
            }

            bool sameCombo =
                !screenshotDisabled && !panelDisabled &&
                string.Equals(_recordedModifiers, _recordedControlPanelModifiers, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_recordedKey, _recordedControlPanelKey, StringComparison.OrdinalIgnoreCase);
            if (sameCombo)
            {
                ShowStatusError(Localization.MsgHotkeyConflict);
                return;
            }

            string previousMods = ConfigManager.Current.HotkeyModifiers;
            string previousKey = ConfigManager.Current.HotkeyKey;
            string previousCpMods = ConfigManager.Current.ControlPanelHotkeyModifiers;
            string previousCpKey = ConfigManager.Current.ControlPanelHotkeyKey;

            ConfigManager.Current.HotkeyModifiers = _recordedModifiers;
            ConfigManager.Current.HotkeyKey = _recordedKey;
            ConfigManager.Current.ControlPanelHotkeyModifiers = _recordedControlPanelModifiers;
            ConfigManager.Current.ControlPanelHotkeyKey = _recordedControlPanelKey;
            ConfigManager.Save();

            try { HostActions.Current?.ReRegisterHotkey(); } catch { }

            HotkeyRegistrationResult hotkeyStatus = RuntimeStatus.HotkeyRegistration;
            if (!hotkeyStatus.CoreRegistered)
            {
                // 注册失败（被占用/无效组合）：回滚配置并重新注册旧热键，避免“看起来改了但没生效”
                ConfigManager.Current.HotkeyModifiers = previousMods;
                ConfigManager.Current.HotkeyKey = previousKey;
                ConfigManager.Current.ControlPanelHotkeyModifiers = previousCpMods;
                ConfigManager.Current.ControlPanelHotkeyKey = previousCpKey;
                ConfigManager.Save();
                try { HostActions.Current?.ReRegisterHotkey(); } catch { }

                _recordedModifiers = previousMods;
                _recordedKey = previousKey;
                _recordedControlPanelModifiers = previousCpMods;
                _recordedControlPanelKey = previousCpKey;
                UpdateHotkeyTextBoxDisplay(animate: true);
                UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
                ShowStatusError(Localization.MsgHotkeyRegisterFailedShort);
                return;
            }

            ShowSavedStatus();
        }

        private static bool NeedsModifier(string? modifiers, string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            if (HotkeyCombo.ParseModifiers(modifiers) != 0) return false;
            return !HotkeyCombo.TryParseKey(key, out uint vk) || !HotkeyCombo.IsBareKeyAllowed(vk);
        }

        internal void BtnResetScreenshotHotkey_Click(object sender, RoutedEventArgs e)
        {
            CancelAnyActiveHotkeyRecording();
            _recordedModifiers = "Control,Shift";
            _recordedKey = "G";
            UpdateHotkeyTextBoxDisplay(animate: true);
            ApplyRecordedHotkeys();
            MarkDirty();
        }

        internal void BtnResetControlPanelHotkey_Click(object sender, RoutedEventArgs e)
        {
            CancelAnyActiveHotkeyRecording();
            _recordedControlPanelModifiers = "Control,Alt";
            _recordedControlPanelKey = "C";
            UpdateControlPanelHotkeyTextBoxDisplay(animate: true);
            ApplyRecordedHotkeys();
            MarkDirty();
        }

        internal void BtnResetHotkeys_Click(object sender, RoutedEventArgs e)
        {
            CancelAnyActiveHotkeyRecording();

            _recordedModifiers = "Control,Shift";
            _recordedKey = "G";
            _recordedControlPanelModifiers = "Control,Alt";
            _recordedControlPanelKey = "C";
            UpdateHotkeyTextBoxDisplay();
            UpdateControlPanelHotkeyTextBoxDisplay();
            ApplyRecordedHotkeys();
            ResetAllPluginHotkeysToDefault();
            MarkDirty();
        }

        internal void AutoStartCheckBox_Click(object sender, RoutedEventArgs e)
        {
            // 仅标记待保存，点击“保存”后再写入配置并应用开机自启
            MarkDirty();
        }

        internal void AutoCheckUpdateCheckBox_Click(object sender, RoutedEventArgs e)
        {
            MarkDirty();
        }

        internal void AutoCopyCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool isAutoCopy = AutoCopyCheckBox.IsChecked == true;
            DoNotOpenEditWindowCheckBox.IsEnabled = isAutoCopy;
            if (!isAutoCopy)
            {
                DoNotOpenEditWindowCheckBox.IsChecked = false;
            }
            MarkDirty();
        }

        private void SetAutoStart(bool enable)
        {
            try
            {
                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName
                    ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SnapFind.exe");

                using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (key != null)
                {
                    if (enable)
                    {
                        key.SetValue("SnapFind", $"\"{exePath}\"");
                        using var approvedKey = Registry.CurrentUser.OpenSubKey(
                            @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true);
                        approvedKey?.DeleteValue("SnapFind", false);
                        ConfigManager.ClearAutoStartDisabledFlag();
                        if (LabelAutoStartDescText != null)
                        {
                            LabelAutoStartDescText.Text = Localization.CheckAutoStartDesc;
                        }
                    }
                    else
                    {
                        key.DeleteValue("SnapFind", false);
                    }
                }
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgAutoStartFailed, Localization.TitleWarning, MessageBoxButton.OK, MessageBoxImage.Warning, details: ex.Message);
            }
        }

    }
}
