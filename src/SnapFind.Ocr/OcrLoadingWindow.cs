using System;
using System.Windows;

namespace SnapFind
{
    /// <summary>
    /// OCR 引擎初始化期间的"识别中"轻量提示窗口。
    ///
    /// 背景：引擎首次加载需要数秒，如果这段期间屏幕上没有任何反馈，
    /// 用户会以为程序卡死。这里用一个不抢焦点的无边框小窗给出即时反馈，
    /// 引擎就绪后立即关闭，不会影响后续结果窗口的弹出速度。
    ///
    /// 注意：本项目同时引用了 WinForms 与 WPF，System.Drawing / System.Windows.Forms
    /// 的隐式 using 会让 Brushes / Color / ProgressBar 等类型产生歧义，
    /// 因此这里全部使用完全限定名。
    /// </summary>
    internal sealed class OcrLoadingWindow : Window
    {
        public OcrLoadingWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Focusable = false;
            IsHitTestVisible = false;

            var panel = new System.Windows.Controls.StackPanel
            {
                Margin = new Thickness(22, 16, 22, 16)
            };

            var text = new System.Windows.Controls.TextBlock
            {
                Text = Localization.OcrLoadingText,
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 13,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };

            var bar = new System.Windows.Controls.ProgressBar
            {
                IsIndeterminate = true,
                Height = 3,
                Width = 148,
                Margin = new Thickness(0, 10, 0, 0),
                Foreground = (System.Windows.Application.Current?.TryFindResource("ThemeAccent") as System.Windows.Media.Brush) ?? System.Windows.Media.Brushes.DodgerBlue,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(0)
            };

            panel.Children.Add(text);
            panel.Children.Add(bar);

            var border = new System.Windows.Controls.Border
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(225, 32, 32, 36)),
                // 深色 HUD 在浅色背景上同样需要一圈描边才立得住（与弹窗外框同一原则）
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = panel
            };

            Content = border;

            // 进场：内容层淡入（不做位移，它就是一块静止的提示卡）
            Loaded += (_, _) => Motion.Entrance(border, fromOffsetY: 0, durationMs: Motion.EnterMs, fromOpacity: 0);
        }

        /// <summary>
        /// 淡出后再关闭。OCR 就绪时如果硬消失，会显得像“闪了一下”。
        /// </summary>
        public void CloseWithFade()
        {
            bool closed = false;
            void CloseOnce()
            {
                if (closed) return;
                closed = true;
                try { Close(); } catch { }
            }

            if (Content is FrameworkElement content && IsVisible)
            {
                // 防止动画被打断导致窗口未关闭
                var guard = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(320)
                };
                guard.Tick += (_, _) =>
                {
                    guard.Stop();
                    CloseOnce();
                };
                guard.Start();

                Motion.FadeOut(content, () =>
                {
                    guard.Stop();
                    CloseOnce();
                });
            }
            else
            {
                CloseOnce();
            }
        }
    }
}
