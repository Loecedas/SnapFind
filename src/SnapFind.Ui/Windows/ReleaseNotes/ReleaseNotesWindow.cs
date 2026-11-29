using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using ClearTypeHint = System.Windows.Media.ClearTypeHint;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using Panel = System.Windows.Controls.Panel;
using Path = System.Windows.Shapes.Path;
using ScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility;
using TextFormattingMode = System.Windows.Media.TextFormattingMode;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace SnapFind
{
    /// <summary>
    /// 更新日志弹窗。
    ///
    /// 外壳与主设置窗口（SettingsWindow）保持一致的 Fluent 观感：WindowChrome 提供
    /// 44px 标题栏与圆角，DWM 负责 Win11 圆角与深色标题栏，配色全部走主题资源键。
    /// </summary>
    internal sealed class ReleaseNotesWindow : Window
    {
        private readonly Panel _bodyHost;
        private ScrollViewer? _scroll;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public ReleaseNotesWindow(string tagName, string? releaseUrl, string markdown, bool isEnglish)
        {
            Title = isEnglish
                ? $"{tagName} release notes"
                : $"{tagName} 更新日志";

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Width = 580;
            Height = 540;
            MinWidth = 480;
            // 短日志就出小窗口：不再用 380 的下限把内容撑出一大块空白
            MinHeight = 200;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            RenderOptions.SetClearTypeHint(this, ClearTypeHint.Enabled);
            Background = Brush("ThemeWindowBg", Color.FromRgb(0xFF, 0xFF, 0xFF));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");

            // ── Fluent 外壳：WindowChrome（44px 标题栏 / 圆角 / 无 Aero 按钮）──
            var chrome = new WindowChrome
            {
                CaptionHeight = 44,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false,
                CornerRadius = new CornerRadius(8, 8, 0, 0)
            };
            WindowChrome.SetWindowChrome(this, chrome);

            // ── 圆角 + 深色标题栏（DWM）：attr 33 = 圆角偏好，attr 20 = 深色模式 ──
            SourceInitialized += (_, _) =>
            {
                try
                {
                    var hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd == IntPtr.Zero) return;

                    int corner = 2; // DWMWCP_ROUND
                    _ = DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));

                    int dark = ThemeService.IsWindowsDarkMode() ? 1 : 0;
                    _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                }
                catch { }
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ── 标题栏 ──
            var header = new Border
            {
                Background = Brush("TitlebarBg", Color.FromRgb(0xF1, 0xF4, 0xF8)),
                BorderBrush = Brush("BorderLight", Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            var headerGrid = new Grid();
            // 整个标题栏作为客户端区域：拖动由下方 DragMove 处理，关闭按钮可正常点击。
            WindowChrome.SetIsHitTestVisibleInChrome(headerGrid, true);

            // 左侧品牌图标 + 标题
            var brand = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            var brandIcon = new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/Assets/app.png")),
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 10, 0),
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center
            };
            brand.Children.Add(brandIcon);
            brand.Children.Add(new TextBlock
            {
                Text = Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("TextMain", Color.FromRgb(0x0F, 0x17, 0x2A)),
                VerticalAlignment = VerticalAlignment.Center
            });
            headerGrid.Children.Add(brand);

            // 标题栏右侧只保留关闭按钮，不放任何文字标识。

            // 关闭按钮：44x44、透明背景、矢量图标（X），悬停用 BorderSubLight 背景
            // 关闭按钮直接套用全软件统一的 CloseButtonStyle。
            // 关键点：不能给 Button 只设 Background 就了事——WPF 默认按钮模板自带
            // 悬停/按下触发器（悬停是浅蓝色），会把背景色覆盖掉，
            // 这正是"更新日志的关闭按钮悬停变蓝"的原因。
            var closeBtn = new Button
            {
                Style = TryFindResource("CloseButtonStyle") as Style,
                Width = 44,
                Height = 44,
                Focusable = false,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0),
                ToolTip = isEnglish ? "Close" : "关闭"
            };
            WindowChrome.SetIsHitTestVisibleInChrome(closeBtn, true);
            closeBtn.Click += (_, _) => Close();
            headerGrid.Children.Add(closeBtn);

            header.Child = headerGrid;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // ── 正文（独立滚动） ──
            _bodyHost = new StackPanel { Margin = new Thickness(24, 18, 24, 8) };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _bodyHost,
                Padding = new Thickness(0),
                Background = Brush("ThemeWindowBg", Color.FromRgb(0xFF, 0xFF, 0xFF))
            };
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            // ── 底栏：不再做成一条带边框和底色的"盒子"，只留一行注释 + 右侧操作 ──
            var footer = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                // 正文与页脚之间只要一段小间距（T6）：以前 14+8 叠起来会在最后一行下面留出一大片空白
                Padding = new Thickness(24, 6, 24, 10)
            };
            var footerGrid = new Grid();

            var footerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (!string.IsNullOrWhiteSpace(releaseUrl))
            {
                var openBtn = CreateFooterButton(isEnglish ? "Open release page" : "打开发布页", false);
                openBtn.Margin = new Thickness(0, 0, 8, 0);
                openBtn.Click += (_, _) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(releaseUrl) { UseShellExecute = true }); }
                    catch { }
                };
                footerActions.Children.Add(openBtn);
            }

            // 不再加底部「关闭」按钮：标题栏右上角已经有 ✕，两个关闭按钮重复。
            // 底部只保留"打开发布页"这类真正的操作。

            footerGrid.Children.Add(footerActions);
            footer.Child = footerGrid;
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            // 全软件弹窗/窗口统一外框：白底白窗没有这圈边就完全糊在一起
            var shell = new Border
            {
                BorderBrush = Brush("DialogBorder", Color.FromRgb(0xCB, 0xD5, 0xE1)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = root
            };
            Content = shell;

            // 拖动标题栏移动窗口（关闭按钮区域不参与，避免抢占其点击）
            headerGrid.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                if (e.OriginalSource is DependencyObject source && IsWithin(source, closeBtn)) return;
                try { DragMove(); } catch (InvalidOperationException) { }
            };

            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

            // 正文由调用方填充（复用关于页同一套 markdown 渲染）
            SettingsWindow.RenderChangelog(_bodyHost, markdown);
            _scroll = scroll;
            _footer = footer;

            // 先量好高度再显示：否则窗口会先按默认尺寸出现、渲染完成后再跳高
            ApplyContentHeight();

            Motion.DialogIn(this);
        }

        private Border? _footer;

        /// <summary>正文可用宽度（窗口宽 − 边框 − 左右内边距；不扣滚动条，宁可多换一行）。</summary>
        private double BodyMeasureWidth => Math.Max(200, Width - 2 - 48);

        /// <summary>把窗口高度设成 标题栏 + 正文 + 页脚（显示前也能算）。</summary>
        private void ApplyContentHeight()
        {
            if (_scroll == null) return;

            // 离屏测量，不计入布局
            _bodyHost.Measure(new System.Windows.Size(BodyMeasureWidth, double.PositiveInfinity));
            double bodyHeight = _bodyHost.DesiredSize.Height;

            double footerHeight = 0;
            if (_footer != null)
            {
                _footer.Measure(new System.Windows.Size(Width, double.PositiveInfinity));
                footerHeight = _footer.DesiredSize.Height;
            }

            const double HeaderHeight = 44;
            const double BorderHeight = 2;
            double target = HeaderHeight + bodyHeight + footerHeight + BorderHeight;
            double max = Math.Max(MinHeight, SystemParameters.WorkArea.Height * 0.85);
            Height = Math.Clamp(target, MinHeight, max);
        }

        private void FitHeightToContent() => ApplyContentHeight();

        /// <summary>供测试与外部填充正文。</summary>
        public Panel BodyHost => _bodyHost;

        /// <summary>替换正文（用于“先打开再异步填充”）。</summary>
        public void UpdateBody(string markdown)
        {
            SettingsWindow.RenderChangelog(_bodyHost, markdown);
            ApplyContentHeight();
        }

        /// <summary>
        /// 页脚按钮：优先套用主题里的 PrimaryButton / ModernButton 样式，
        /// 取不到资源时回退到原有的手写 MakeButton 逻辑。
        /// </summary>
        private static Button CreateFooterButton(string text, bool primary)
        {
            Style? style = null;
            var app = Application.Current;
            if (app != null)
            {
                style = app.TryFindResource(primary ? "PrimaryButton" : "ModernButton") as Style;
            }

            Button button = style != null
                ? new Button { Content = text, Style = style }
                : MakeButton(text, primary);

            button.Height = 30;
            button.FontSize = 12;
            return button;
        }

        private static bool IsWithin(DependencyObject? node, DependencyObject ancestor)
        {
            while (node != null)
            {
                if (ReferenceEquals(node, ancestor)) return true;
                node = node is Visual || node is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(node)
                    : LogicalTreeHelper.GetParent(node);
            }
            return false;
        }

        private static Button MakeButton(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                Height = 30,
                Padding = new Thickness(11, 0, 11, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Background = primary ? Brush("ThemeAccent", Color.FromRgb(0x00, 0x67, 0xC0)) : Brush("ThemeBtnBg", Colors.White),
                Foreground = primary ? Brushes.White : Brush("ThemeBtnFg", Color.FromRgb(0x0F, 0x17, 0x2A)),
                BorderBrush = primary ? Brush("ThemeAccent", Color.FromRgb(0x00, 0x67, 0xC0)) : Brush("ThemeBtnBorder", Color.FromRgb(0xCB, 0xD5, 0xE1)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
        }

        private static Brush Brush(string key, Color fallback)
        {
            if (Application.Current != null)
            {
                object? res = Application.Current.TryFindResource(key);
                if (res is Brush b) return b;
            }
            return new SolidColorBrush(fallback);
        }
    }
}
