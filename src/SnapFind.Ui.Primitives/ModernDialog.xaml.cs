using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Application = System.Windows.Application;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace SnapFind
{
    public partial class ModernDialog : Window
    {
        private readonly MessageBoxButton _buttonMode;
        private readonly string? _details;
        private readonly string? _confirmLabel;
        private readonly string? _cancelLabel;

        /// <summary>
        /// 主操作按钮是否靠右（Windows/Fluent 习惯）；默认沿用本工程既有的“主操作在左”。
        /// </summary>
        private readonly bool _primaryLast;
        private readonly bool _destructiveConfirm;
        public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

        /// <summary>
        /// details / confirmLabel / cancelLabel 让错误与破坏性操作可以：
        /// 正文保持短句，异常详情收进「复制详情」，按钮直接点名动作。
        /// customContent 可选：在正文下方注入自定义内容（如「下载源」下拉），null 时保持旧行为。
        /// </summary>
        private static Color ThemeAccentColor()
            => (System.Windows.Application.Current?.TryFindResource("ThemeAccent") as SolidColorBrush)?.Color
               ?? Color.FromRgb(0, 103, 192);

        public ModernDialog(string message, string title, MessageBoxButton button, MessageBoxImage image,
            Window? owner = null, string? details = null, string? confirmLabel = null, string? cancelLabel = null,
            FrameworkElement? customContent = null, bool primaryLast = false, bool destructiveConfirm = false)
        {
            ThemeService.ApplyTheme();
            InitializeComponent();
            var shellRadius = WindowCornerHelper.GetShellCornerRadius(8);
            if (ShadowLayerBorder != null) ShadowLayerBorder.CornerRadius = shellRadius;
            if (DialogShellBorder != null) DialogShellBorder.CornerRadius = shellRadius;
            _buttonMode = button;
            _details = details;
            _confirmLabel = confirmLabel;
            _cancelLabel = cancelLabel;
            _primaryLast = primaryLast;
            _destructiveConfirm = destructiveConfirm;

            Title = title;
            TitleText.Text = title;
            MessageText.Text = message;
            AttachCustomContent(customContent);

            if (DialogCloseBtn != null)
            {
                DialogCloseBtn.ToolTip = Localization.TipClose;
            }

            ConfigureIcon(image);
            ConfigureButtons(button);

            var resolvedOwner = owner ?? ResolveActiveWindow();
            if (resolvedOwner != null && resolvedOwner.IsVisible)
            {
                Owner = resolvedOwner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                Owner = null;
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            // 弹窗入场：淡入 + 轻微缩放
            Motion.AnimateWindowIn(this);
            Motion.EnableAnimatedClose(this);
        }

        /// <summary>
        /// 把调用方提供的控件挂到正文下方：XAML 未改，运行时把 ScrollViewer 的内容
        /// 从「只有 MessageText」换成「MessageText + customContent」的 StackPanel。
        /// </summary>
        private void AttachCustomContent(FrameworkElement? customContent)
        {
            if (customContent == null) return;
            if (MessageText.Parent is not System.Windows.Controls.ScrollViewer host) return;

            host.Content = null;
            MessageText.Margin = new Thickness(22, 2, 22, 6);
            customContent.Margin = new Thickness(22, 0, 22, 18);

            var stack = new System.Windows.Controls.StackPanel();
            stack.Children.Add(MessageText);
            stack.Children.Add(customContent);
            host.Content = stack;
        }

        private static Window? ResolveActiveWindow()
        {
            if (Application.Current == null || !Application.Current.CheckAccess()) return null;
            try
            {
                foreach (Window win in Application.Current.Windows)
                {
                    if (win.IsActive && win is not ModernDialog && win.IsVisible) return win;
                }
                var main = Application.Current.MainWindow;
                return (main != null && main is not ModernDialog && main.IsVisible) ? main : null;
            }
            catch
            {
                return null;
            }
        }

        private void ConfigureIcon(MessageBoxImage image)
        {
            // 语义只靠图标颜色区分，不再铺浅色圆角色块——色块是旧版弹窗的视觉，
            // 与设置窗/结果窗现在的扁平 Fluent 风格不是一套。
            IconBadgeBorder.Background = Brushes.Transparent;
            switch (image)
            {
                case MessageBoxImage.Information:
                    ApplyHeaderIcon("GeoInfo", ThemeAccentColor());
                    IconBadgeBorder.Visibility = Visibility.Visible;
                    break;
                case MessageBoxImage.Warning:
                    ApplyHeaderIcon("GeoWarning", Color.FromRgb(217, 119, 6)); // #D97706
                    IconBadgeBorder.Visibility = Visibility.Visible;
                    break;
                case MessageBoxImage.Error:
                    ApplyHeaderIcon("GeoError", Color.FromRgb(220, 38, 38)); // #DC2626
                    IconBadgeBorder.Visibility = Visibility.Visible;
                    break;
                case MessageBoxImage.Question:
                    ApplyHeaderIcon("GeoQuestion", ThemeAccentColor());
                    IconBadgeBorder.Visibility = Visibility.Visible;
                    break;
                default:
                    IconBadgeBorder.Visibility = Visibility.Collapsed;
                    break;
            }
        }

        /// <summary>
        /// 标题徽标图标统一使用 Icons.xaml 的描边几何（24 网格 / 1.8 笔宽 / Round 端点，
        /// 笔宽与端点由 IconGlyphStyle 统一定义），不再内联 Material 实心路径；
        /// 资源缺失时 Data 置空而不是抛异常。
        /// </summary>
        private void ApplyHeaderIcon(string geometryKey, Color color)
        {
            Geometry? geometry = Application.Current?.TryFindResource(geometryKey) as Geometry
                                 ?? TryFindResource(geometryKey) as Geometry;
            HeaderIconPath.Data = geometry;
            HeaderIconPath.Fill = null;
            HeaderIconPath.Stroke = new SolidColorBrush(color);
        }

        private void ConfigureButtons(MessageBoxButton button)
        {
            ButtonsPanel.Children.Clear();

            string ok = _confirmLabel ?? (Localization.IsEnglish ? "OK" : "确定");
            string cancel = _cancelLabel ?? (Localization.IsEnglish ? "Cancel" : "取消");
            string yes = _confirmLabel ?? (Localization.IsEnglish ? "Yes" : "是");
            string no = _cancelLabel ?? (Localization.IsEnglish ? "No" : "否");

            // 异常详情不再出现在正文里，改为可选的「复制详情」按钮。
            if (!string.IsNullOrEmpty(_details))
            {
                var detailsBtn = new Button
                {
                    Content = Localization.BtnCopyDetails,
                    Style = (Style)FindResource("ModernButton"),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                detailsBtn.Click += (s, e) =>
                {
                    try { System.Windows.Clipboard.SetText(_details ?? string.Empty); } catch { }
                    detailsBtn.Content = Localization.MsgCopiedDetails;
                };
                ButtonsPanel.Children.Add(detailsBtn);
            }

            switch (button)
            {
                case MessageBoxButton.OK:
                    AddButton(ok, MessageBoxResult.OK, isPrimary: true, destructive: _destructiveConfirm);
                    return;
            }

            // 先按“主操作在前”的既有顺序组表，再按 _primaryLast 决定是否把主操作摆到最右。
            var items = new List<(string Text, MessageBoxResult Result, bool IsPrimary)>();
            switch (button)
            {
                case MessageBoxButton.OKCancel:
                    items.Add((ok, MessageBoxResult.OK, true));
                    items.Add((cancel, MessageBoxResult.Cancel, false));
                    break;

                case MessageBoxButton.YesNo:
                    items.Add((yes, MessageBoxResult.Yes, true));
                    items.Add((no, MessageBoxResult.No, false));
                    break;

                case MessageBoxButton.YesNoCancel:
                    items.Add((yes, MessageBoxResult.Yes, true));
                    items.Add((no, MessageBoxResult.No, false));
                    items.Add((cancel, MessageBoxResult.Cancel, false));
                    break;
            }

            // OrderBy 是稳定排序：次要按钮之间的原有先后保持不变。
            if (_primaryLast) items = items.OrderBy(item => item.IsPrimary ? 1 : 0).ToList();

            foreach (var item in items)
            {
                AddButton(item.Text, item.Result, item.IsPrimary,
                    ButtonsPanel.Children.Count == 0 ? null : new Thickness(8, 0, 0, 0),
                    destructive: _destructiveConfirm && item.IsPrimary);
            }
        }

        private void AddButton(string text, MessageBoxResult result, bool isPrimary, Thickness? margin = null, bool destructive = false)
        {
            string styleKey = isPrimary ? (destructive ? "DangerButton" : "PrimaryButton") : "ModernButton";
            // 所有对话框按钮统一宽高、内边距和字重，避免主/次按钮尺寸不一致
            var btn = new Button
            {
                Content = text,
                Style = (Style)FindResource(styleKey),
                Margin = margin ?? new Thickness(0),
                Height = 32,
                MinWidth = 88,
                Padding = new Thickness(16, 0, 16, 0),
                FontSize = 12.5,
                FontWeight = FontWeights.Normal
            };
            btn.Click += (s, e) =>
            {
                Result = result;
                Close();
            };
            ButtonsPanel.Children.Add(btn);
        }

        private MessageBoxResult GetDismissResult()
        {
            return _buttonMode switch
            {
                MessageBoxButton.OK => MessageBoxResult.OK,
                MessageBoxButton.YesNo => MessageBoxResult.No,
                _ => MessageBoxResult.Cancel
            };
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Result = GetDismissResult();
            Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Result = GetDismissResult();
                Close();
            }
            else if (e.Key == Key.Enter)
            {
                if (Keyboard.FocusedElement is Button focusedBtn && ButtonsPanel.Children.Contains(focusedBtn))
                {
                    focusedBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                else if (ButtonsPanel.Children.Count > 0 && ButtonsPanel.Children[0] is Button firstBtn)
                {
                    firstBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
            else if (_buttonMode is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel)
            {
                if (e.Key == Key.Y)
                {
                    Result = MessageBoxResult.Yes;
                    Close();
                }
                else if (e.Key == Key.N)
                {
                    Result = MessageBoxResult.No;
                    Close();
                }
            }
        }

        private static T? FindAncestorOrSelf<T>(DependencyObject? child) where T : DependencyObject
        {
            DependencyObject? current = child;
            while (current != null)
            {
                if (current is T correctlyTyped) return correctlyTyped;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 只允许从标题区域拖动，正文区保留正常的文字选择/点击行为
            if (e.OriginalSource is not DependencyObject origin)
            {
                return;
            }
            bool insideHeader = false;
            for (DependencyObject? node = origin; node != null; node = VisualTreeHelper.GetParent(node))
            {
                if (ReferenceEquals(node, HeaderArea))
                {
                    insideHeader = true;
                    break;
                }
            }
            if (!insideHeader)
            {
                return;
            }

            if (e.OriginalSource is DependencyObject dep && FindAncestorOrSelf<System.Windows.Controls.Primitives.ButtonBase>(dep) != null)
            {
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException) { }
            }
        }

        public static MessageBoxResult Show(string message, string title = "SnapFind",
            MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None,
            Window? owner = null, string? details = null, string? confirmLabel = null, string? cancelLabel = null,
            FrameworkElement? customContent = null, bool primaryLast = false, bool destructiveConfirm = false)
        {
            if (Application.Current != null && !Application.Current.Dispatcher.CheckAccess())
            {
                return Application.Current.Dispatcher.Invoke(() =>
                    Show(message, title, button, image, owner, details, confirmLabel, cancelLabel, customContent, primaryLast, destructiveConfirm));
            }

            var dlg = new ModernDialog(message, title, button, image, owner, details, confirmLabel, cancelLabel, customContent, primaryLast, destructiveConfirm);
            dlg.ShowDialog();
            return dlg.Result;
        }
    }
}
