using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Application = System.Windows.Application;
using Button = System.Windows.Controls.Button;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;

namespace SnapFind
{
    /// <summary>
    /// 无焦点轻量级自绘 Toast 弹窗（懒加载单实例，关闭即销毁，不驻留内存、不进入系统通知中心）。
    /// 有可见宿主窗口时贴近窗口底部居中；无可见窗口时落在工作区右下角。
    /// </summary>
    public sealed class ToastWindow : Window
    {
        private static ToastWindow? _current;

        private readonly TextBlock _titleText;
        private readonly TextBlock _messageText;
        private readonly DispatcherTimer _closeTimer;
        private bool _isHovered;

        private ToastWindow(int durationMs)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            _titleText = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextMain");

            _messageText = new TextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            _messageText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            var iconBox = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Image
                {
                    Width = 18,
                    Height = 18,
                    Source = AppBrandIcon.Logo,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            iconBox.SetResourceReference(Border.BackgroundProperty, "BrandBlueSoft");
            iconBox.SetResourceReference(Border.BorderBrushProperty, "BrandBlueBorder");

            var textStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 8, 0),
                MaxWidth = 260
            };
            textStack.Children.Add(_titleText);
            textStack.Children.Add(_messageText);

            var closeBtn = new Button
            {
                Content = "✕",
                FontSize = 11,
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                Cursor = Cursors.Hand,
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Top
            };
            closeBtn.SetResourceReference(Control.ForegroundProperty, "TextSecondary");
            closeBtn.Click += (_, _) => Close();

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(iconBox, 0);
            Grid.SetColumn(textStack, 1);
            Grid.SetColumn(closeBtn, 2);
            row.Children.Add(iconBox);
            row.Children.Add(textStack);
            row.Children.Add(closeBtn);

            // 不用 DropShadowEffect，避免额外离屏位图内存开销
            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 8, 10),
                MinWidth = 220,
                MaxWidth = 360,
                Child = row
            };
            card.SetResourceReference(Border.BackgroundProperty, "CardBg");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderMedium");

            Content = card;

            _closeTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(1000, durationMs))
            };
            _closeTimer.Tick += (_, _) =>
            {
                _closeTimer.Stop();
                Close();
            };

            MouseEnter += (_, _) =>
            {
                _isHovered = true;
                _closeTimer.Stop();
            };
            MouseLeave += (_, _) =>
            {
                _isHovered = false;
                _closeTimer.Start();
            };
        }

        public static void ShowToast(string title, string message, Window? anchorWindow = null, int durationMs = 2600)
        {
            Dispatcher? dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            if (!dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() => ShowToast(title, message, anchorWindow, durationMs)));
                return;
            }

            try
            {
                bool created = _current == null;
                ToastWindow toast = _current ??= new ToastWindow(durationMs);
                toast._titleText.Text = string.IsNullOrWhiteSpace(title) ? "SnapFind" : title.Trim();
                toast._messageText.Text = message?.Trim() ?? string.Empty;
                toast._messageText.Visibility = string.IsNullOrEmpty(toast._messageText.Text) ? Visibility.Collapsed : Visibility.Visible;

                toast._closeTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1000, durationMs));
                toast._closeTimer.Stop();

                if (created)
                {
                    // 先不可见测出实际尺寸再定位，防止首帧左上角闪烁
                    toast.Opacity = 0;
                    toast.Show();
                    toast.UpdateLayout();
                    toast.PositionNearAnchor(anchorWindow);
                    toast.Opacity = 1;
                }
                else
                {
                    toast.UpdateLayout();
                    toast.PositionNearAnchor(anchorWindow);
                }

                if (!toast._isHovered) toast._closeTimer.Start();
            }
            catch { }
        }

        protected override void OnClosed(EventArgs e)
        {
            _closeTimer.Stop();
            if (ReferenceEquals(_current, this)) _current = null;
            base.OnClosed(e);
        }

        private void PositionNearAnchor(Window? explicitAnchor)
        {
            Window? anchor = ResolveAnchorWindow(explicitAnchor);
            Rect? anchorRect = anchor != null
                ? new Rect(anchor.Left, anchor.Top, anchor.ActualWidth > 0 ? anchor.ActualWidth : anchor.Width, anchor.ActualHeight > 0 ? anchor.ActualHeight : anchor.Height)
                : null;

            double w = ActualWidth > 0 ? ActualWidth : 280;
            double h = ActualHeight > 0 ? ActualHeight : 56;
            System.Windows.Point pos = ComputePlacement(anchorRect, SystemParameters.WorkArea, w, h);
            Left = pos.X;
            Top = pos.Y;
        }

        private static Window? ResolveAnchorWindow(Window? explicitAnchor)
        {
            if (IsUsableAnchor(explicitAnchor)) return explicitAnchor;

            Application? app = Application.Current;
            if (app == null) return null;

            Window? fallback = null;
            foreach (Window win in app.Windows)
            {
                if (!IsUsableAnchor(win)) continue;
                if (win.IsActive) return win;
                fallback ??= win;
            }
            return fallback;
        }

        private static bool IsUsableAnchor(Window? win)
        {
            return win != null
                && win is not ToastWindow
                && win is not CaptureOverlayWindow
                && win.IsVisible
                && win.WindowState != WindowState.Minimized;
        }

        /// <summary>
        /// 计算 Toast 弹窗位置：有可见锚点窗口时贴近窗口底部居中，无锚点时贴在工作区右下角。
        /// </summary>
        internal static System.Windows.Point ComputePlacement(Rect? anchorRect, Rect workArea, double toastWidth, double toastHeight)
        {
            const double margin = 16;
            double x;
            double y;

            if (anchorRect is { Width: > 0, Height: > 0 } rect)
            {
                x = rect.Left + (rect.Width - toastWidth) / 2.0;
                y = rect.Bottom - toastHeight - margin;
            }
            else
            {
                x = workArea.Right - toastWidth - margin;
                y = workArea.Bottom - toastHeight - margin;
            }

            double maxX = Math.Max(workArea.Left, workArea.Right - toastWidth - margin);
            double maxY = Math.Max(workArea.Top, workArea.Bottom - toastHeight - margin);
            x = Math.Clamp(x, workArea.Left + margin, maxX);
            y = Math.Clamp(y, workArea.Top + margin, maxY);
            return new System.Windows.Point(Math.Round(x), Math.Round(y));
        }
    }
}
