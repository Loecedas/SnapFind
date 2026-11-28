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
        }
    }
}
