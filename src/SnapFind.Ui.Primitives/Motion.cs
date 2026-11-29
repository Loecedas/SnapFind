using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Color = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseEventHandler = System.Windows.Input.MouseEventHandler;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using CheckBox = System.Windows.Controls.CheckBox;
using RadioButton = System.Windows.Controls.RadioButton;

namespace SnapFind;

/// <summary>统一动效层：仅做过渡（终点=静态样式）、纯 WPF、可被系统“减少动画”降级。</summary>
public static class Motion
{
    // 动效 token（与 docs/motion-preview.html 的 token 表一致）
    public const int FastMs = 90;     // 按压、图标切换、开关滑块
    public const int EnterMs = 120;   // 进入：页面单层入场
    public const int ExitMs = 120;    // 退出：删除、收起、关闭前淡出
    public const int BaseMs = 160;    // 页面/Tooltip/折叠
    public const int SlowMs = 240;    // 窗口进场、抽屉展开

    private static bool _installed;
    private static bool _reduceMotion;

    // ─────────────────────────────────────────────────────────────────────
    // 安装全局行为
    // ─────────────────────────────────────────────────────────────────────

    public static void InstallGlobalBehaviors()
    {
        if (_installed) return;
        _installed = true;

        RefreshReduceMotion();
        // 用户中途在「辅助功能 → 显示动画」里改动时即时生效（原先只在启动时读一次）
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;

        // 平滑滚轮：一次注册，所有 ScrollViewer 生效（含后续动态创建的）
        EventManager.RegisterClassHandler(
            typeof(ScrollViewer),
            UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(OnScrollViewerPreviewWheel),
            handledEventsToo: true);

        // 按下微缩放曾经覆盖全软件所有 Button，但缩放的是按钮整块外框：
        // 44×44 的图标按钮会明显向内缩、四周露出缝隙，看起来像布局抖动。
        // 现在按钮的按下反馈只由各自的样式（背景色/描边）表达，这里不再缩放按钮。
        // 需要按压反馈的非按钮元素（卡片、链接）仍可用附加属性 Motion.PressScale。
    }

    private static void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
        {
            RefreshReduceMotion();
        }
    }

    private static void RefreshReduceMotion()
    {
        try
        {
            _reduceMotion = !SystemParameters.ClientAreaAnimation;
        }
        catch
        {
            _reduceMotion = false;
        }
    }

    private static Duration Ms(int milliseconds) => new(TimeSpan.FromMilliseconds(milliseconds));

    private static IEasingFunction EaseOut() => new CubicEase { EasingMode = EasingMode.EaseOut };

    private static IEasingFunction EaseIn() => new CubicEase { EasingMode = EasingMode.EaseIn };

    private static IEasingFunction EaseInOut() => new SineEase { EasingMode = EasingMode.EaseInOut };

    private static IEasingFunction SpringBack() => new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.28 };

    // ─────────────────────────────────────────────────────────────────────
    // 1. 平滑滚动
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>滚轮滚动动画时长（只作用于滚动，不影响页面切换/展开等 BaseMs 动画）。</summary>
    private const int ScrollMs = 220;

    /// <summary>每行滚轮对应的像素位移（系统只给“行数”，像素换算由应用决定）。</summary>
    private const double PixelsPerWheelLine = 40.0;

    /// <summary>每格滚轮对应的像素位移（与系统“每次滚动行数”一致）。</summary>
    private static double WheelStep(ScrollViewer sv)
    {
        int lines = SystemParameters.WheelScrollLines;
        if (lines > 0) return lines * PixelsPerWheelLine;
        // lines < 0 表示“整页滚动”
        return Math.Max(80.0, sv.ViewportHeight * 0.9);
    }

    /// <summary>动画化的滚动偏移。ScrollViewer.VerticalOffset 是只读属性，因此用附加属性驱动。</summary>
    private static readonly DependencyProperty AnimatedOffsetProperty = DependencyProperty.RegisterAttached(
        "AnimatedOffset", typeof(double), typeof(Motion), new PropertyMetadata(0.0, OnAnimatedOffsetChanged));

    /// <summary>滚轮累积后的目标偏移，连续滚动时以它为准，避免动画中途丢步。</summary>
    private static readonly DependencyProperty TargetOffsetProperty = DependencyProperty.RegisterAttached(
        "TargetOffset", typeof(double), typeof(Motion), new PropertyMetadata(0.0));

    private static readonly HashSet<ScrollViewer> s_scrollHooked = new();

    private static void OnAnimatedOffsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv)
        {
            double value = (double)e.NewValue;

            // 吸附到整设备像素：亚像素偏移会让文字每帧重算抗锯齿，看起来在闪
            double scale = VisualTreeHelper.GetDpi(sv).DpiScaleY;
            if (scale > 0.01) value = Math.Round(value * scale) / scale;

            sv.ScrollToVerticalOffset(value);
        }
    }

    private static bool IsInsidePopup(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is Popup) return true;
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    /// <summary>事件源是否位于文本框内部（文本编辑区的滚动必须保持原生逐行行为）。</summary>
    private static bool HasTextBoxAncestor(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is System.Windows.Controls.Primitives.TextBoxBase) return true;
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    private static void OnScrollViewerPreviewWheel(object sender, MouseWheelEventArgs e)
    {
        if (_reduceMotion) return;
        if (e.Handled || sender is not ScrollViewer sv) return;

        // 只有“按像素滚动”的竖直滚动区才接管；列表式滚动、下拉弹层保持原生行为
        if (sv.CanContentScroll) return;
        if (sv.ScrollableHeight <= 0.5) return;
        if (SystemParameters.WheelScrollLines == 0) return;   // 系统设成“不滚动”，必须放行
        if (IsInsidePopup(sv) || IsInsidePopup(e.OriginalSource as DependencyObject)) return;

        // ResultWindow 的 OCR 结果框等文本区域保持原生逐行滚动：
        // 编辑区里 150 ms 缓动会让内容“追着”光标走。
        if (HasTextBoxAncestor(e.OriginalSource as DependencyObject)) return;

        double baseOffset = sv.GetValue(TargetOffsetProperty) is double tracked && !double.IsNaN(tracked)
            ? tracked
            : sv.VerticalOffset;
        double step = WheelStep(sv) * (Math.Abs(e.Delta) / 120.0);
        double target = Math.Clamp(baseOffset + (e.Delta > 0 ? -step : step), 0, sv.ScrollableHeight);

        // 已到边界：不吞事件，交回原生滚动与父级容器
        if (Math.Abs(target - sv.VerticalOffset) < 0.01) return;

        HookScrollViewer(sv);
        e.Handled = true;
        AnimateScrollOffset(sv, target);
    }

    private static void HookScrollViewer(ScrollViewer sv)
    {
        if (!s_scrollHooked.Add(sv)) return;

        // 用户直接拖动滚动条或点击轨道时，立即交还控制权
        sv.PreviewMouseDown += (_, _) => StopScrollAnimation(sv);
        sv.Unloaded += (_, _) =>
        {
            StopScrollAnimation(sv);
            s_scrollHooked.Remove(sv);
        };
    }

    private static void StopScrollAnimation(ScrollViewer sv)
    {
        double current = sv.VerticalOffset;
        sv.BeginAnimation(AnimatedOffsetProperty, null);
        sv.SetValue(TargetOffsetProperty, current);
    }

    private static void AnimateScrollOffset(ScrollViewer sv, double target)
    {
        sv.SetValue(TargetOffsetProperty, target);
        double from = sv.VerticalOffset;

        var anim = new DoubleAnimation(from, target, Ms(ScrollMs))
        {
            EasingFunction = EaseOut(),
            FillBehavior = FillBehavior.HoldEnd
        };
        anim.Completed += (_, _) =>
        {
            // 先把基值落到目标位置再撤销动画，避免结束后回弹到起点
            sv.SetValue(AnimatedOffsetProperty, target);
            sv.BeginAnimation(AnimatedOffsetProperty, null);
            sv.SetValue(TargetOffsetProperty, target);
        };

        sv.BeginAnimation(AnimatedOffsetProperty, anim);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 2. 按下微缩放
    // ─────────────────────────────────────────────────────────────────────

    private static readonly DependencyProperty PressScaleTransformProperty = DependencyProperty.RegisterAttached(
        "PressScaleTransform", typeof(ScaleTransform), typeof(Motion), new PropertyMetadata(null));

    private static bool SupportsPressFeedback(FrameworkElement element)
    {
        if (!element.IsEnabled) return false;
        if (element is CheckBox or RadioButton) return false;   // 开关/单选自带走位动画，避免打架

        // 已有自定义变换的元素不动它，避免破坏既有布局
        return element.RenderTransform == null || element.RenderTransform.Value.IsIdentity;
    }

    private static ScaleTransform? EnsurePressScale(FrameworkElement element)
    {
        if (element.GetValue(PressScaleTransformProperty) is ScaleTransform existing) return existing;

        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.SetValue(PressScaleTransformProperty, scale);
        return scale;
    }

    private static void AnimatePressScale(FrameworkElement element, double to, int durationMs, IEasingFunction? easing)
    {
        ScaleTransform? scale = EnsurePressScale(element);
        if (scale == null) return;

        var anim = new DoubleAnimation(to, Ms(durationMs)) { EasingFunction = easing ?? EaseOut() };

        if (Math.Abs(to - 1.0) < 0.0001)
        {
            // 回弹结束：把 transform 还原，不在每个按钮上永久留一层 ScaleTransform。
            // 仅当 DP 仍指向同一个实例时才清理，避开连点时的竞态。
            anim.Completed += (_, _) =>
            {
                if (!ReferenceEquals(element.GetValue(PressScaleTransformProperty), scale)) return;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                element.ClearValue(PressScaleTransformProperty);
                element.RenderTransform = null;
                element.RenderTransformOrigin = new Point(0, 0);
            };
        }

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    private static void OnButtonBasePressed(object sender, MouseButtonEventArgs e)
    {
        if (_reduceMotion) return;
        if (sender is not FrameworkElement fe) return;
        if (e.ChangedButton != MouseButton.Left) return;
        if (!SupportsPressFeedback(fe)) return;

        AnimatePressScale(fe, 0.965, FastMs, EaseOut());
    }

    private static void OnButtonBaseReleased(object sender, MouseEventArgs e)
    {
        if (_reduceMotion) return;
        if (sender is not FrameworkElement fe) return;
        if (fe.GetValue(PressScaleTransformProperty) is not ScaleTransform) return;

        AnimatePressScale(fe, 1.0, 220, SpringBack());
    }

    // ─────────────────────────────────────────────────────────────────────
    // 3. 可点击卡片/链接的按下反馈（附加属性，供非 Button 元素使用）
    // ─────────────────────────────────────────────────────────────────────

    public static readonly DependencyProperty PressScaleProperty = DependencyProperty.RegisterAttached(
        "PressScale", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPressScaleChanged));

    public static bool GetPressScale(DependencyObject element) => (bool)element.GetValue(PressScaleProperty);

    public static void SetPressScale(DependencyObject element, bool value) => element.SetValue(PressScaleProperty, value);

    private static void OnPressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;

        if ((bool)e.NewValue)
        {
            fe.PreviewMouseLeftButtonDown += (_, args) =>
            {
                if (_reduceMotion || args.ChangedButton != MouseButton.Left) return;
                AnimatePressScale(fe, 0.97, 90, EaseOut());
            };
            fe.PreviewMouseLeftButtonUp += (_, _) =>
            {
                if (_reduceMotion) return;
                AnimatePressScale(fe, 1.0, 220, SpringBack());
            };
            fe.MouseLeave += (_, _) =>
            {
                if (_reduceMotion) return;
                if (fe.GetValue(PressScaleTransformProperty) is not ScaleTransform) return;
                AnimatePressScale(fe, 1.0, 200, EaseOut());
            };
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // 4. 页面切换：单层入场 / 退场
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>当前正在运行的入场动画时钟，用于连点切页时防旧动画回头改状态。</summary>
    private static readonly DependencyProperty EntranceClockProperty = DependencyProperty.RegisterAttached(
        "EntranceClock", typeof(object), typeof(Motion), new PropertyMetadata(null));

    /// <summary>
    /// 单层入场（页面切换的标准做法）：调用前内容已经替换完成，
    /// 这里只对当前这一层做 <c>120 ms / 8 px / 0.85→1</c> 的入场。
    ///
    /// 要点：
    /// * 永远只有一层参与动画，不可能出现两层文字交叠造成的“双影”；
    /// * 起点是 0.85 而不是 0，避免“先空一帧再浮现”；
    /// * 结束时把 Opacity 与 Y 落回基值，不留动画时钟。
    /// </summary>
    public static void Entrance(FrameworkElement element, double fromOffsetY = 8, int durationMs = EnterMs, double fromOpacity = 0.85)
    {
        if (element == null) return;

        if (_reduceMotion)
        {
            element.RenderTransform = null;
            SettleOpacity(element);
            return;
        }

        TranslateTransform translate;
        if (element.RenderTransform is TranslateTransform existing)
        {
            translate = existing;
        }
        else
        {
            translate = new TranslateTransform(0, fromOffsetY);
            element.RenderTransform = translate;
        }

        element.Opacity = 1;
        translate.Y = fromOffsetY;

        // fromOffsetY == 0 时只需要不透明度，不建位移
        if (Math.Abs(fromOffsetY) > 0.0001)
        {
            var slide = new DoubleAnimation(fromOffsetY, 0, Ms(durationMs)) { EasingFunction = EaseOut() };
            slide.Completed += (_, _) =>
            {
                translate.BeginAnimation(TranslateTransform.YProperty, null);
                translate.Y = 0;
            };
            translate.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        var fade = new DoubleAnimation(fromOpacity, 1, Ms(durationMs)) { EasingFunction = EaseOut() };
        element.SetValue(EntranceClockProperty, fade);
        fade.Completed += (_, _) =>
        {
            if (!ReferenceEquals(element.GetValue(EntranceClockProperty), fade)) return;
            SettleOpacity(element);
        };
        element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>淡出，完成后执行回调（用于关闭前的收尾）。</summary>
    public static void FadeOut(FrameworkElement? element, Action? onCompleted = null, int durationMs = ExitMs)
    {
        if (element == null)
        {
            onCompleted?.Invoke();
            return;
        }

        if (_reduceMotion || !element.IsVisible)
        {
            SettleOpacity(element, 0);
            onCompleted?.Invoke();
            return;
        }

        var fade = new DoubleAnimation(element.Opacity, 0, Ms(durationMs)) { EasingFunction = EaseIn() };
        fade.Completed += (_, _) =>
        {
            SettleOpacity(element, 0);
            onCompleted?.Invoke();
        };
        element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>
    /// 退场并折叠：120 ms 淡出 + 高度收 0，用于列表项删除。
    /// 结束时元素置为 Collapsed，调用方可安全地重建列表。
    /// </summary>
    public static void Dismiss(FrameworkElement? element, Action? onCompleted = null, int durationMs = ExitMs)
    {
        if (element == null)
        {
            onCompleted?.Invoke();
            return;
        }

        if (_reduceMotion || !element.IsVisible)
        {
            element.Visibility = Visibility.Collapsed;
            onCompleted?.Invoke();
            return;
        }

        double height = element.ActualHeight;
        element.ClipToBounds = true;

        var fade = new DoubleAnimation(element.Opacity, 0, Ms(durationMs)) { EasingFunction = EaseIn() };
        element.BeginAnimation(UIElement.OpacityProperty, fade);

        if (height <= 0)
        {
            fade.Completed += (_, _) =>
            {
                SettleOpacity(element, 0);
                element.Visibility = Visibility.Collapsed;
                onCompleted?.Invoke();
            };
            return;
        }

        var shrink = new DoubleAnimation(height, 0, Ms(durationMs)) { EasingFunction = EaseInOut() };
        shrink.Completed += (_, _) =>
        {
            element.BeginAnimation(FrameworkElement.HeightProperty, null);
            element.ClearValue(FrameworkElement.HeightProperty);
            element.ClipToBounds = false;
            // 先复位再交还给调用方，避免这个行被复用时是不可见状态
            SettleOpacity(element, 1);
            element.Visibility = Visibility.Collapsed;
            onCompleted?.Invoke();
        };
        element.BeginAnimation(FrameworkElement.HeightProperty, shrink);
    }

    /// <summary>取消 Opacity 动画并把基值锁定到指定值。</summary>
    private static void SettleOpacity(UIElement element, double value = 1)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = value;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 5. 快捷键录制态：呼吸脉冲
    // ─────────────────────────────────────────────────────────────────────

    private static readonly Duration BreathDuration = new(TimeSpan.FromMilliseconds(1100));

    public static void StartBreathing(FrameworkElement element, Color accent)
    {
        if (element == null) return;

        var glow = new DropShadowEffect
        {
            Color = accent,
            ShadowDepth = 0,
            Direction = 0,
            BlurRadius = 8,
            Opacity = 0.5
        };

        if (!_reduceMotion)
        {
            glow.BeginAnimation(DropShadowEffect.OpacityProperty,
                new DoubleAnimation(0.22, 0.85, BreathDuration) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut() });
            glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty,
                new DoubleAnimation(6, 16, BreathDuration) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut() });
        }

        element.Effect = glow;
    }

    public static void StopBreathing(FrameworkElement? element)
    {
        if (element == null) return;

        if (element.Effect is DropShadowEffect glow)
        {
            glow.BeginAnimation(DropShadowEffect.OpacityProperty, null);
            glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);
        }
        element.Effect = null;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 6. 弹窗：淡入 + 轻微缩放
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 窗口进场：内容层 240 ms 淡入 + 0.98→1 缩放。
    ///
    /// 故意不对 Window.Opacity 做动画：窗口透明度动画会让整窗走分层合成，
    /// 动画期间 ClearType 失效、文字发虚。窗口本身始终保持不透明。
    /// </summary>
    public static void AnimateWindowIn(Window? window, double fromScale = 0.98, int durationMs = SlowMs)
    {
        if (window == null) return;

        window.Opacity = 1;
        if (_reduceMotion) return;

        void Play(object? s, RoutedEventArgs e)
        {
            window.Loaded -= Play;

            if (window.Content is not FrameworkElement host) return;

            var originalTransform = host.RenderTransform;
            var originalOrigin = host.RenderTransformOrigin;

            // fromScale == 1 时直接跳过缩放，省掉一层无意义的 ScaleTransform
            if (Math.Abs(fromScale - 1.0) > 0.0001)
            {
                var scale = new ScaleTransform(fromScale, fromScale);
                host.RenderTransformOrigin = new Point(0.5, 0.5);
                host.RenderTransform = scale;

                var grow = new DoubleAnimation(fromScale, 1, Ms(durationMs)) { EasingFunction = EaseOut() };
                grow.Completed += (_, _) =>
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    // 还原，不在窗口内容上永久留一层 ScaleTransform
                    host.RenderTransform = originalTransform;
                    host.RenderTransformOrigin = originalOrigin;
                };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            }

            host.Opacity = 1;
            var fade = new DoubleAnimation(0, 1, Ms(durationMs)) { EasingFunction = EaseInOut() };
            fade.Completed += (_, _) => SettleOpacity(host);
            host.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        if (window.IsLoaded) Play(null, new RoutedEventArgs());
        else window.Loaded += Play;
    }

    private static readonly DependencyProperty AnimatedCloseEnabledProperty = DependencyProperty.RegisterAttached(
        "AnimatedCloseEnabled", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    /// <summary>
    /// 为自定义边框窗口（WindowStyle=None）补上关闭动画：首次 Close() 先淡出内容，
    /// 动画结束后再真正关闭。系统"减少动画"或应用退出时直接放行。
    /// </summary>
    public static void EnableAnimatedClose(Window? window, int durationMs = ExitMs)
    {
        if (window == null) return;
        // 幂等：重复调用只挂一次
        if (window.GetValue(AnimatedCloseEnabledProperty) is true) return;
        window.SetValue(AnimatedCloseEnabledProperty, true);

        const int idle = 0, animating = 1, allowed = 2;
        int state = idle;

        window.Closing += (_, e) =>
        {
            if (state == allowed) return;              // 动画结束后的第二次 Close()
            if (state == animating) { e.Cancel = true; return; }  // 动画期间重复关闭直接忽略
            if (e.Cancel) return;                      // 其它处理器已取消
            if (_reduceMotion || !window.IsVisible) return;
            if (Application.Current is { } app && app.Dispatcher.HasShutdownStarted) return;
            if (window.Content is not FrameworkElement host) return;

            e.Cancel = true;
            state = animating;
            FadeOut(host, () =>
            {
                state = allowed;
                window.Close();
            }, durationMs);
        };
    }

    /// <summary>
    /// 弹窗进场：内容层上浮 12px + 淡入（160 ms）。
    /// 不缩放（正文密集，缩放期文字发虚）；先置 opacity 0 再在 Loaded 播，
    /// 所以 Show() 与 ShowDialog() 都能看到完整动画。
    /// </summary>
    public static void DialogIn(Window? window, double fromOffsetY = 12, int durationMs = BaseMs)
    {
        if (window?.Content is not FrameworkElement host) return;

        if (_reduceMotion)
        {
            host.Opacity = 1;
            return;
        }

        // 首帧前就把内容藏起来
        host.Opacity = 0;

        void Play(object? s, RoutedEventArgs e)
        {
            window.Loaded -= Play;

            var translate = host.RenderTransform as TranslateTransform ?? new TranslateTransform(0, fromOffsetY);
            host.RenderTransform = translate;
            translate.Y = fromOffsetY;

            var slide = new DoubleAnimation(fromOffsetY, 0, Ms(durationMs)) { EasingFunction = EaseOut() };
            slide.Completed += (_, _) =>
            {
                translate.BeginAnimation(TranslateTransform.YProperty, null);
                translate.Y = 0;
            };
            translate.BeginAnimation(TranslateTransform.YProperty, slide);

            var fade = new DoubleAnimation(0, 1, Ms(durationMs)) { EasingFunction = EaseOut() };
            fade.Completed += (_, _) => SettleOpacity(host);
            host.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        if (window.IsLoaded) Play(null, new RoutedEventArgs());
        else window.Loaded += Play;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 7. 折叠面板：高度展开 / 收起
    // ─────────────────────────────────────────────────────────────────────

    public static void Expand(FrameworkElement element, int durationMs = SlowMs)
    {
        if (element == null) return;

        if (_reduceMotion)
        {
            element.Visibility = Visibility.Visible;
            return;
        }

        element.Visibility = Visibility.Visible;
        element.ClipToBounds = true;

        // 先量出目标高度，再从 0 过渡过去
        element.Height = double.NaN;
        element.Measure(new Size(element.ActualWidth > 0 ? element.ActualWidth : 480, double.PositiveInfinity));
        double target = element.DesiredSize.Height;
        if (target <= 0) target = element.ActualHeight;
        if (target <= 0) return;

        var anim = new DoubleAnimation(0, target, Ms(durationMs)) { EasingFunction = EaseOut() };
        anim.Completed += (_, _) =>
        {
            element.BeginAnimation(FrameworkElement.HeightProperty, null);
            element.ClearValue(FrameworkElement.HeightProperty);
            element.ClipToBounds = false;
        };
        element.BeginAnimation(FrameworkElement.HeightProperty, anim);
    }

    public static void Collapse(FrameworkElement element, int durationMs = SlowMs)
    {
        if (element == null) return;

        if (_reduceMotion || element.Visibility != Visibility.Visible)
        {
            element.Visibility = Visibility.Collapsed;
            return;
        }

        element.ClipToBounds = true;
        double from = element.ActualHeight;

        var anim = new DoubleAnimation(from, 0, Ms(durationMs)) { EasingFunction = EaseInOut() };
        anim.Completed += (_, _) =>
        {
            element.BeginAnimation(FrameworkElement.HeightProperty, null);
            element.ClearValue(FrameworkElement.HeightProperty);
            element.ClipToBounds = false;
            element.Visibility = Visibility.Collapsed;
        };
        element.BeginAnimation(FrameworkElement.HeightProperty, anim);
    }

    /// <summary>按当前可见状态切换展开 / 收起，返回切换后是否展开。</summary>
    public static bool ToggleExpand(FrameworkElement element, int durationMs = SlowMs)
    {
        bool expand = element.Visibility != Visibility.Visible;
        if (expand) Expand(element, durationMs);
        else Collapse(element, durationMs);
        return expand;
    }
}
