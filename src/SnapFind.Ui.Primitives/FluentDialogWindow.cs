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
using Path = System.Windows.Shapes.Path;
using ScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility;
using TextFormattingMode = System.Windows.Media.TextFormattingMode;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace SnapFind
{
    /// <summary>
    /// 内容型 Fluent 弹窗的外壳基类（更新日志 / 插件设置等共用）。
    ///
    /// 视觉基准来自 <c>ReleaseNotesWindow</c>：WindowChrome 提供 44px 标题栏与圆角，
    /// DWM 负责 Win11 圆角与深色标题栏，配色全部走主题资源键。
    /// 子类只负责填正文与页脚，不再重复搭建标题栏、滚动区、外框和关闭逻辑。
    /// </summary>
    public class FluentDialogWindow : Window
    {
        /// <summary>正文滚动区上限；窗口整体约 600 DIP。</summary>
        public const double BodyMaxHeight = 500;

        /// <summary>正文内边距：沿用更新日志外壳的原始数值（左右 24 / 上 18 / 下 8）。</summary>
        private static readonly Thickness BodyPadding = new(24, 18, 24, 8);

        private readonly StackPanel _bodyHost;
        private readonly StackPanel _footerActions;
        private readonly Border _footerBorder;
        private readonly ContentControl _footerLeading;
        private readonly Grid _headerGrid;
        private readonly Button _closeButton;
        private readonly Image _headerImage;
        private readonly Path _headerGlyph;
        private readonly Viewbox _headerIconViewbox;
        private FrameworkElement? _dialogBody;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public FluentDialogWindow(string title, bool isEnglish = false)
        {
            Title = title;

            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            double workWidth = SystemParameters.WorkArea.Width;
            Width = workWidth > 0 ? Math.Min(580, Math.Max(360, workWidth * 0.88)) : 580;
            MinWidth = Math.Min(480, Width);
            // 短内容就出小窗口：不用一个固定下限把内容撑出一大块空白
            MinHeight = 200;
            // 高度按内容自适应，超过固定上限时正文区滚动。
            SizeToContent = SizeToContent.Height;
            MaxHeight = BodyMaxHeight + 96;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            RenderOptions.SetClearTypeHint(this, ClearTypeHint.Enabled);
            Background = Brush("ThemeWindowBg", Color.FromRgb(0xFF, 0xFF, 0xFF));
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");

            Motion.AnimateWindowIn(this, fromScale: 1.0);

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
            // Star 行在 SizeToContent 下会填满上限，短内容也会被撑高，这里必须用 Auto。
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ── 标题栏 ──
            var header = new Border
            {
                Background = Brush("TitlebarBg", Color.FromRgb(0xF1, 0xF4, 0xF8)),
                BorderBrush = Brush("BorderLight", Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            _headerGrid = new Grid();
            // 整个标题栏作为客户端区域：拖动由下方 DragMove 处理，关闭按钮可正常点击。
            WindowChrome.SetIsHitTestVisibleInChrome(_headerGrid, true);

            // 左侧品牌图标 + 标题
            var brand = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };

            // 图标位 18×18：默认品牌图；调用 SetHeaderIcon 后换成 24 网格描边几何。
            var iconSlot = new Grid
            {
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerImage = new Image
            {
                Source = AppBrandIcon.Logo,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerGlyph = new Path
            {
                Style = FindAppResource("IconGlyphStyle") as Style,
                Fill = null,
                Visibility = Visibility.Collapsed
            };
            var glyphCanvas = new Canvas { Width = 24, Height = 24 };
            glyphCanvas.Children.Add(_headerGlyph);
            var glyphViewbox = new Viewbox
            {
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                Visibility = Visibility.Collapsed
            };
            glyphViewbox.Child = glyphCanvas;
            iconSlot.Children.Add(_headerImage);
            iconSlot.Children.Add(glyphViewbox);
            _headerIconViewbox = glyphViewbox;

            brand.Children.Add(iconSlot);
            brand.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("TextMain", Color.FromRgb(0x0F, 0x17, 0x2A)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2)
            });
            _headerGrid.Children.Add(brand);

            // 关闭按钮：44x44、透明背景、矢量图标（X），悬停用主题危险色。
            // 直接套用全软件统一的 CloseButtonStyle：WPF 默认按钮模板自带浅蓝悬停触发器，
            // 只设 Background 会被它覆盖，这正是"关闭按钮悬停变蓝"的来源。
            _closeButton = new Button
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
            WindowChrome.SetIsHitTestVisibleInChrome(_closeButton, true);
            _closeButton.Click += (_, _) => Close();
            _headerGrid.Children.Add(_closeButton);

            header.Child = _headerGrid;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // ── 正文（独立滚动） ──
            _bodyHost = new StackPanel { Margin = BodyPadding };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _bodyHost,
                Padding = new Thickness(0),
                MaxHeight = BodyMaxHeight,
                Background = Brush("ThemeWindowBg", Color.FromRgb(0xFF, 0xFF, 0xFF))
            };
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            // ── 底栏：不做成一条带边框和底色的"盒子"，只留一行操作区 ──
            _footerBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                // 正文与页脚之间只要一段小间距（T6）：14+8 叠起来会在最后一行下面留出一大片空白
                Padding = new Thickness(24, 6, 24, 10)
            };
            var footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // 页脚左侧槽位（如「已保存 · 刚刚」），默认留空。
            _footerLeading = new ContentControl
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_footerLeading, 0);
            footerGrid.Children.Add(_footerLeading);

            _footerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_footerActions, 2);
            footerGrid.Children.Add(_footerActions);

            _footerBorder.Child = footerGrid;
            Grid.SetRow(_footerBorder, 2);
            root.Children.Add(_footerBorder);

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
            _headerGrid.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                if (e.OriginalSource is DependencyObject source && IsWithin(source, _closeButton)) return;
                try { DragMove(); } catch (InvalidOperationException) { }
            };

            KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

            Motion.DialogIn(this);
            Motion.EnableAnimatedClose(this);
        }

        /// <summary>
        /// 正文：放进带内边距的滚动宿主，超过 <see cref="BodyMaxHeight"/> 时内部滚动。
        /// 重复赋值会替换旧内容。
        /// </summary>
        public FrameworkElement? DialogBody
        {
            get => _dialogBody;
            set
            {
                _dialogBody = value;
                _bodyHost.Children.Clear();
                if (value != null) _bodyHost.Children.Add(value);
            }
        }

        /// <summary>调整正文与底栏的内边距（例如插件设置页使用较紧凑的 16px 左右边距）。</summary>
        public void SetContentPadding(Thickness bodyPadding, Thickness footerPadding)
        {
            _bodyHost.Margin = bodyPadding;
            _footerBorder.Padding = footerPadding;
        }

        /// <summary>
        /// 替换标题栏图标为 18×18 的描边几何（24 网格）。glyph 为 null（资源缺失）时
        /// 保留默认品牌图标，不抛异常。
        /// </summary>
        public void SetHeaderIcon(Geometry? glyph, Brush? brush)
        {
            if (glyph == null) return;

            _headerGlyph.Data = glyph;
            _headerGlyph.Stroke = brush ?? Brush("TextMain", Color.FromRgb(0x0F, 0x17, 0x2A));
            _headerGlyph.Fill = null;
            _headerGlyph.Visibility = Visibility.Visible;
            _headerImage.Visibility = Visibility.Collapsed;
            _headerIconViewbox.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// 页脚右侧操作区：右对齐，按钮统一 30px 高 / 12px 字号。
        /// 调用方已经设过 Style 的按钮不会被覆盖。
        /// </summary>
        public void SetFooterItems(params UIElement[] items)
        {
            _footerActions.Children.Clear();
            foreach (var item in items)
            {
                if (item == null) continue;
                if (item is Button button) ApplyFooterButtonMetrics(button);
                _footerActions.Children.Add(item);
            }
        }

        /// <summary>页脚左侧槽位（如「已保存 · 刚刚」）；传 null 清空。</summary>
        public void SetFooterLeading(UIElement? element)
        {
            _footerLeading.Content = element;
        }

        /// <summary>
        /// 页脚按钮工厂：优先套用主题里的 PrimaryButton / ModernButton，
        /// 取不到资源时回退到原有的手写逻辑。
        /// </summary>
        public static Button CreateFooterButton(string text, bool primary = false)
        {
            var style = FindAppResource(primary ? "PrimaryButton" : "ModernButton") as Style;

            Button button = style != null
                ? new Button { Content = text, Style = style }
                : MakeButton(text, primary);

            button.Height = 30;
            button.FontSize = 12;
            return button;
        }

        private static void ApplyFooterButtonMetrics(Button button)
        {
            button.Height = 30;
            button.FontSize = 12;

            // 调用方自带 Style 就尊重它，只补统一的尺寸。
            if (button.Style != null) return;

            var style = FindAppResource("ModernButton") as Style;
            if (style != null)
            {
                button.Style = style;
                return;
            }

            // 主题资源缺失时的兜底外观（与旧版页脚按钮一致）。
            button.Padding = new Thickness(11, 0, 11, 0);
            button.FontWeight = FontWeights.SemiBold;
            button.Background = Brush("ThemeBtnBg", Colors.White);
            button.Foreground = Brush("ThemeBtnFg", Color.FromRgb(0x0F, 0x17, 0x2A));
            button.BorderBrush = Brush("ThemeBtnBorder", Color.FromRgb(0xCB, 0xD5, 0xE1));
            button.BorderThickness = new Thickness(1);
            button.Cursor = Cursors.Hand;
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

        private static object? FindAppResource(string key)
        {
            var app = Application.Current;
            return app != null ? app.TryFindResource(key) : null;
        }

        private static Brush Brush(string key, Color fallback)
        {
            if (FindAppResource(key) is Brush brush) return brush;
            return new SolidColorBrush(fallback);
        }
    }
}
