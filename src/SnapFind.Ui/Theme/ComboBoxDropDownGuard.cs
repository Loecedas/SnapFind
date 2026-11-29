using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
// 宿主开了 WinForms，隐式 using 会让 ComboBox 与 System.Windows.Forms.ComboBox 歧义
using ComboBox = System.Windows.Controls.ComboBox;

namespace SnapFind
{
    /// <summary>
    /// 下拉浮层「滚动即收起」。
    /// WPF 的 Popup 是独立浮层窗口，页面滚动时不会跟随定位目标，会停在屏幕原处。
    /// 这里在下拉展开时挂住祖先 ScrollViewer 与所在窗口，滚动/滚轮即收起。
    /// </summary>
    public static class ComboBoxDropDownGuard
    {
        /// <summary>在下拉样式里统一设为 True（SettingsResources.xaml 的隐式 ComboBox 样式）。</summary>
        public static readonly DependencyProperty CloseOnScrollProperty = DependencyProperty.RegisterAttached(
            "CloseOnScroll", typeof(bool), typeof(ComboBoxDropDownGuard), new PropertyMetadata(false, OnCloseOnScrollChanged));

        public static void SetCloseOnScroll(DependencyObject element, bool value) => element.SetValue(CloseOnScrollProperty, value);

        public static bool GetCloseOnScroll(DependencyObject element) => (bool)element.GetValue(CloseOnScrollProperty);

        private sealed class Hook
        {
            public readonly List<ScrollViewer> Scrollers = new List<ScrollViewer>();
            public Window? OwnerWindow;
            public ScrollChangedEventHandler? ScrollHandler;
            public MouseWheelEventHandler? WheelHandler;
        }

        private static readonly ConditionalWeakTable<ComboBox, Hook> Hooks = new ConditionalWeakTable<ComboBox, Hook>();

        private static void OnCloseOnScrollChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not ComboBox combo) return;

            combo.DropDownOpened -= Combo_DropDownOpened;
            combo.DropDownClosed -= Combo_DropDownClosed;

            if (e.NewValue is true)
            {
                combo.DropDownOpened += Combo_DropDownOpened;
                combo.DropDownClosed += Combo_DropDownClosed;
            }
            else
            {
                Detach(combo);
            }
        }

        private static void Combo_DropDownOpened(object? sender, EventArgs e)
        {
            if (sender is not ComboBox combo) return;

            Hook hook = Hooks.GetValue(combo, _ => new Hook());
            Detach(combo);

            hook.ScrollHandler ??= (s, args) =>
            {
                if (args.VerticalChange == 0 && args.HorizontalChange == 0) return;
                if (combo.IsDropDownOpen) combo.IsDropDownOpen = false;
            };
            hook.WheelHandler ??= (s, args) =>
            {
                // 只收起，不吞事件：滚轮该继续滚动页面
                if (combo.IsDropDownOpen) combo.IsDropDownOpen = false;
            };

            for (DependencyObject? node = VisualTreeHelper.GetParent(combo); node != null; node = VisualTreeHelper.GetParent(node))
            {
                if (node is ScrollViewer scroller)
                {
                    scroller.ScrollChanged += hook.ScrollHandler;
                    hook.Scrollers.Add(scroller);
                }
                if (node is Window window)
                {
                    window.PreviewMouseWheel += hook.WheelHandler;
                    hook.OwnerWindow = window;
                    break;
                }
            }
        }

        private static void Combo_DropDownClosed(object? sender, EventArgs e)
        {
            if (sender is ComboBox combo) Detach(combo);
        }

        private static void Detach(ComboBox combo)
        {
            if (!Hooks.TryGetValue(combo, out Hook? hook)) return;

            if (hook.ScrollHandler != null)
            {
                foreach (ScrollViewer scroller in hook.Scrollers) scroller.ScrollChanged -= hook.ScrollHandler;
            }
            hook.Scrollers.Clear();

            if (hook.OwnerWindow != null && hook.WheelHandler != null)
            {
                hook.OwnerWindow.PreviewMouseWheel -= hook.WheelHandler;
                hook.OwnerWindow = null;
            }
        }
    }
}
