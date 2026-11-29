using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
// 同 PluginTestHost.cs：挡住 WinForms / Drawing 隐式 using 带来的二义引用。
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace SnapFind.Plugin.Testing
{
    /// <summary>
    /// 几何断言：把"看着还行"变成数字。
    ///
    /// 事故驱动的三条（每一条都对应 SKILL.md / wpf-pitfalls.md 里记录过的真实坑）：
    /// · 右侧控件没贴到"容器宽 − 内边距" → 行用 Grid 两列写成了 StackPanel；
    /// · 两个元素重叠 → 窄窗口下文字与控件打架；
    /// · 占位文字与输入文字基线不同 → TextBox 模板里多套了一层 Padding。
    /// </summary>
    public static class TestGeometry
    {
        /// <summary>元素在 <paramref name="root"/> 坐标系里的矩形。</summary>
        public static Rect Bounds(FrameworkElement element, FrameworkElement root)
        {
            Point origin = element.TransformToAncestor(root).Transform(new Point(0, 0));
            return new Rect(origin.X, origin.Y, element.ActualWidth, element.ActualHeight);
        }

        /// <summary>元素右边缘到容器右边缘的距离（DIP）。用来断言"贴齐、间距符合令牌"。</summary>
        public static double RightGap(FrameworkElement element, FrameworkElement root)
            => root.ActualWidth - Bounds(element, root).Right;

        public static double LeftGap(FrameworkElement element, FrameworkElement root)
            => Bounds(element, root).Left;

        /// <summary>竖直中线的偏移差：底栏"一行基线"就靠它断言。</summary>
        public static double VerticalCenterDelta(FrameworkElement a, FrameworkElement b, FrameworkElement root)
        {
            Rect ra = Bounds(a, root), rb = Bounds(b, root);
            return Math.Abs((ra.Top + ra.Height / 2) - (rb.Top + rb.Height / 2));
        }

        /// <summary>
        /// 位图里"墨迹"（与背景色不同的像素）的包围盒。
        /// 用来断言占位文字与输入文字起点一致、图标真的画在按钮中央。
        /// 返回 null 表示整张图都是背景色 —— 通常意味着资源字典没装上，画刷全是空的。
        /// </summary>
        public static Int32Rect? InkBounds(BitmapSource bitmap, Color? background = null, int tolerance = 8)
        {
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight, stride = w * 4;
            var pixels = new byte[stride * h];
            bitmap.CopyPixels(pixels, stride, 0);

            Color bg = background ?? ReadPixel(pixels, stride, 0, 0);
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * stride + x * 4;
                    if (Math.Abs(pixels[i] - bg.B) > tolerance ||
                        Math.Abs(pixels[i + 1] - bg.G) > tolerance ||
                        Math.Abs(pixels[i + 2] - bg.R) > tolerance)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < 0) return null;
            return new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>某个竖直条带内第一处墨迹的 y 坐标：比对"占位文字"和"真实输入"的基线。</summary>
        public static int? FirstInkY(BitmapSource bitmap, int fromX, int toX, Color? background = null, int tolerance = 8)
        {
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight, stride = w * 4;
            var pixels = new byte[stride * h];
            bitmap.CopyPixels(pixels, stride, 0);

            Color bg = background ?? ReadPixel(pixels, stride, 0, 0);
            fromX = Math.Max(0, fromX);
            toX = Math.Min(w - 1, toX);

            for (int y = 0; y < h; y++)
            {
                for (int x = fromX; x <= toX; x++)
                {
                    int i = y * stride + x * 4;
                    if (Math.Abs(pixels[i] - bg.B) > tolerance ||
                        Math.Abs(pixels[i + 1] - bg.G) > tolerance ||
                        Math.Abs(pixels[i + 2] - bg.R) > tolerance)
                        return y;
                }
            }
            return null;
        }

        private static Color ReadPixel(byte[] pixels, int stride, int x, int y)
        {
            int i = y * stride + x * 4;
            return Color.FromArgb(pixels[i + 3], pixels[i + 2], pixels[i + 1], pixels[i]);
        }

        // ───────────────────────── 断言 ─────────────────────────

        /// <summary>同一行里的元素不许重叠（窄窗口下"文字被控件压住"就是这条）。</summary>
        public static void AssertNoOverlap(FrameworkElement root, params FrameworkElement[] elements)
        {
            var boxes = elements.Where(e => e != null).Select(e => (Element: e, Box: Bounds(e, root))).ToArray();
            for (int i = 0; i < boxes.Length; i++)
            {
                for (int j = i + 1; j < boxes.Length; j++)
                {
                    Rect a = boxes[i].Box, b = boxes[j].Box;
                    if (a.Width <= 0 || b.Width <= 0) continue;
                    Rect overlap = Rect.Intersect(a, b);
                    if (overlap.IsEmpty) continue;
                    throw new Xunit.Sdk.XunitException(
                        $"{Name(boxes[i].Element)} 与 {Name(boxes[j].Element)} 重叠 {overlap.Width:0.#}×{overlap.Height:0.#} DIP：" +
                        $"{a} / {b}。行结构应为 Grid 两列（* 文字 / Auto 控件），不是同一格叠放。");
                }
            }
        }

        /// <summary>
        /// 两列行的契约：右侧控件贴在「容器宽 − 右内边距」上，左文字不越过控件左边。
        /// 这就是 SKILL.md 里"行永远是 * 文字列 + Auto 控件列"的可执行版本。
        /// </summary>
        public static void AssertTwoColumnRow(FrameworkElement root, FrameworkElement left, FrameworkElement right, double paddingRight = 0, double tolerance = 1.5)
        {
            double gap = RightGap(right, root);
            if (Math.Abs(gap - paddingRight) > tolerance)
                throw new Xunit.Sdk.XunitException(
                    $"右侧控件 {Name(right)} 距容器右边 {gap:0.##} DIP，应为 {paddingRight:0.##} DIP。" +
                    $"通常是把行写成了 StackPanel / 忘了 Grid.SetColumn，或容器 Padding 被重复应用。");

            if (Bounds(left, root).Right > Bounds(right, root).Left + tolerance)
                throw new Xunit.Sdk.XunitException(
                    $"左侧 {Name(left)} 的右边缘 {Bounds(left, root).Right:0.##} 越过了右侧 {Name(right)} 的左边缘 " +
                    $"{Bounds(right, root).Left:0.##}：窄窗口下会盖住控件。列宽应为 Star 而不是 Auto/固定值。");
        }

        /// <summary>底栏基线：状态文字与按钮组的中线对齐（SKILL.md 的"一条基线、两列"）。</summary>
        public static void AssertSameBaseline(FrameworkElement root, FrameworkElement a, FrameworkElement b, double tolerance = 1.5)
        {
            double delta = VerticalCenterDelta(a, b, root);
            if (delta > tolerance)
                throw new Xunit.Sdk.XunitException(
                    $"{Name(a)} 与 {Name(b)} 的竖直中线相差 {delta:0.##} DIP（上限 {tolerance}）。" +
                    $"图标按钮必须显式 Width/Height，否则比主按钮矮一截。");
        }

        /// <summary>渲染出来不能是一张纯背景图（等于"资源没装上，控件全透明"）。</summary>
        public static void AssertHasInk(BitmapSource bitmap, string what = "控件")
        {
            if (InkBounds(bitmap) == null)
                throw new Xunit.Sdk.XunitException(
                    $"{what} 渲染后整张图都是背景色：主题资源字典没加载，或控件的画刷是空的。");
        }

        private static string Name(FrameworkElement element)
            => string.IsNullOrEmpty(element.Name) ? element.GetType().Name : $"{element.GetType().Name}#{element.Name}";

        /// <summary>按名字在可视树里找一个元素（插件自绘 UI 通常没有 x:Name，用类型找也一样）。</summary>
        public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) yield return match;
                foreach (T nested in Descendants<T>(child)) yield return nested;
            }
        }
    }
}
