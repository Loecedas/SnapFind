using System;
using System.Windows;
using System.Windows.Controls;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 主题令牌助手：让插件用宿主的资源键，而不是硬编码颜色/字体。
///
/// 设计原则：
/// 1. 只做资源引用（<see cref="FrameworkElement.SetResourceReference"/> /
///    <see cref="FrameworkElement.TryFindResource"/>），不依赖宿主的任何私有类型；
/// 2. 资源缺失、键名拼错、没有 Application 时一律静默跳过——插件面板打不开的代价
///    远大于“样式朴素”；
/// 3. 颜色/画笔用资源引用（主题切换时自动跟随），Style 用 <see cref="TryResource"/>
///    拿到后直接赋值（缺资源时保持控件默认样式）。
/// </summary>
public static class PluginTheme
{
    // ==================== 公开资源键（宿主主题字典里同名存在） ====================

    public const string WindowBackgroundKey = "ThemeWindowBg";
    public const string WindowBorderKey = "ThemeWindowBorder";
    public const string CardBackgroundKey = "CardBg";
    public const string CardBorderKey = "BorderLight";
    public const string InputBackgroundKey = "ThemeInputBg";
    public const string InputBorderKey = "ThemeInputBorder";
    public const string TextMainKey = "TextMain";
    public const string TextSecondaryKey = "TextSecondary";
    public const string TextMutedKey = "TextMuted";
    public const string AccentKey = "ThemeAccent";
    public const string PrimaryButtonStyleKey = "PrimaryButton";
    public const string SecondaryButtonStyleKey = "ModernButton";
    public const string SwitchStyleKey = "FluentSwitchStyle";
    public const string KeycapStyleKey = "KeycapBorder";
    public const string FocusRingStyleKey = "FocusRing";

    /// <summary>
    /// 查找宿主资源；找不到（或没有 Application / 取值抛异常）时返回 null。
    /// 插件可以在需要画笔、几何、模板时先用它试一下。
    /// </summary>
    public static object? TryResource(object key)
    {
        if (key == null) return null;

        try
        {
            return Application.Current?.TryFindResource(key);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>窗口外壳：背景与前景。BorderBrush 不是 Window 的属性，交给内容卡片处理。</summary>
    public static void ApplyWindowChrome(Window window)
    {
        if (window == null) return;

        try
        {
            Resolve(window, Window.BackgroundProperty, WindowBackgroundKey);
            Resolve(window, Control.ForegroundProperty, TextMainKey);
            window.UseLayoutRounding = true;
        }
        catch { }
    }

    /// <summary>卡片容器：背景、描边、圆角。</summary>
    public static void ApplyCard(Border border)
    {
        if (border == null) return;

        try
        {
            Resolve(border, Border.BackgroundProperty, CardBackgroundKey);
            Resolve(border, Border.BorderBrushProperty, CardBorderKey);
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = new CornerRadius(8);
        }
        catch { }
    }

    /// <summary>
    /// 输入控件（TextBox / PasswordBox / ComboBox ...）：背景、前景、描边、焦点框。
    /// 只设置 <see cref="Control"/> 基类上的属性，不假设具体控件类型。
    /// </summary>
    public static void ApplyInput(Control control)
    {
        if (control == null) return;

        try
        {
            Resolve(control, Control.BackgroundProperty, InputBackgroundKey);
            Resolve(control, Control.ForegroundProperty, TextMainKey);
            Resolve(control, Control.BorderBrushProperty, InputBorderKey);

            if (TryResource(FocusRingStyleKey) is Style focusStyle) control.FocusVisualStyle = focusStyle;
        }
        catch { }
    }

    /// <summary>主按钮：优先 PrimaryButton，缺失时回退 ModernButton，再缺失就保持默认样式。</summary>
    public static void ApplyPrimaryButton(Button button)
    {
        ApplyButtonStyle(button, PrimaryButtonStyleKey, SecondaryButtonStyleKey);
    }

    /// <summary>次按钮：ModernButton；缺失时保持默认样式。</summary>
    public static void ApplySecondaryButton(Button button)
    {
        ApplyButtonStyle(button, SecondaryButtonStyleKey, null);
    }

    /// <summary>开关：FluentSwitchStyle；缺失时保持默认 CheckBox 样式。</summary>
    public static void ApplySwitch(CheckBox checkBox)
    {
        if (checkBox == null) return;

        try
        {
            if (TryResource(SwitchStyleKey) is Style style) checkBox.Style = style;
        }
        catch { }
    }

    /// <summary>标题/字段名文本：主文字色。</summary>
    public static void ApplyLabel(TextBlock textBlock)
    {
        if (textBlock == null) return;

        try
        {
            Resolve(textBlock, TextBlock.ForegroundProperty, TextMainKey);
        }
        catch { }
    }

    /// <summary>说明/提示文本：次要文字色 + 自动换行。</summary>
    public static void ApplyHint(TextBlock textBlock)
    {
        if (textBlock == null) return;

        try
        {
            Resolve(textBlock, TextBlock.ForegroundProperty, TextSecondaryKey);
            textBlock.TextWrapping = TextWrapping.Wrap;
        }
        catch { }
    }

    /// <summary>快捷键键帽：优先 KeycapBorder 样式，缺失时用背景/描边/圆角拼一个朴素版本。</summary>
    public static void ApplyKeycap(Border border)
    {
        if (border == null) return;

        try
        {
            if (TryResource(KeycapStyleKey) is Style style)
            {
                border.Style = style;
                return;
            }

            Resolve(border, Border.BackgroundProperty, InputBackgroundKey);
            Resolve(border, Border.BorderBrushProperty, CardBorderKey);
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = new CornerRadius(4);
            if (border.Padding == default) border.Padding = new Thickness(6, 1, 6, 1);
        }
        catch { }
    }

    /// <summary>
    /// 设置资源引用。宿主没有该资源时 WPF 会保留属性默认值（不抛异常），
    /// 这就是“静默回退”的实现方式；主题切换后引用会自动重新解析。
    /// </summary>
    private static void Resolve(FrameworkElement element, DependencyProperty property, string key)
    {
        if (element == null || property == null || string.IsNullOrEmpty(key)) return;

        try
        {
            element.SetResourceReference(property, key);
        }
        catch
        {
            // 极少见（元素已密封等）：忽略，保持默认外观。
        }
    }

    private static void ApplyButtonStyle(Button? button, string primaryKey, string? fallbackKey)
    {
        if (button == null) return;

        try
        {
            if (TryResource(primaryKey) is Style style)
            {
                button.Style = style;
                return;
            }

            if (fallbackKey != null && TryResource(fallbackKey) is Style fallback)
            {
                button.Style = fallback;
            }
        }
        catch { }
    }
}
