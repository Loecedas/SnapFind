using System;
using System.Windows;
using System.Windows.Media;

namespace SnapFind
{
    /// <summary>软件品牌图标纯矢量 DrawingImage（任意 DPI 无损渲染，供窗口标题栏、关于页与弹窗复用）。</summary>
    public static class AppBrandIcon
    {
        private static readonly Lazy<DrawingImage> CachedLogo = new(BuildVectorLogo);

        public static DrawingImage Logo => CachedLogo.Value;

        private static DrawingImage BuildVectorLogo()
        {
            var root = new DrawingGroup();

            // 裁切至主体紧凑边界，保持高饱满度
            root.ClipGeometry = new RectangleGeometry(new Rect(18, 16, 220, 220));

            // 1. 后方淡蓝微倾斜卡片 (-5°)
            var backGroup = new DrawingGroup
            {
                Transform = new RotateTransform(-5, 118, 118)
            };
            var backBrush = new LinearGradientBrush(
                Color.FromRgb(0xDB, 0xEA, 0xFE),
                Color.FromRgb(0x93, 0xC5, 0xFD),
                new Point(0, 0),
                new Point(1, 1));
            var backPen = new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x3B, 0x82, 0xF6)), 2);
            backGroup.Children.Add(new GeometryDrawing(
                backBrush,
                backPen,
                new RectangleGeometry(new Rect(26, 24, 182, 182), 22, 22)));
            root.Children.Add(backGroup);

            // 2. 前方陶瓷白主卡片
            var frontBrush = new LinearGradientBrush(
                Colors.White,
                Color.FromRgb(0xF6, 0xF9, 0xFD),
                new Point(0, 0),
                new Point(1, 1));
            var frontPen = new Pen(new SolidColorBrush(Color.FromArgb(0x28, 0x0F, 0x17, 0x2A)), 2);
            root.Children.Add(new GeometryDrawing(
                frontBrush,
                frontPen,
                new RectangleGeometry(new Rect(46, 44, 186, 186), 22, 22)));

            // 3. 品牌蓝取景角
            var brandBrush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(0x14, 0x9E, 0xF5), 0.0),
                    new GradientStop(Color.FromRgb(0x00, 0x78, 0xD4), 0.6),
                    new GradientStop(Color.FromRgb(0x00, 0x5A, 0x9E), 1.0)
                },
                new Point(0, 0),
                new Point(1, 1));
            var cornerPen = new Pen(brandBrush, 11)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            var corners = Geometry.Parse(
                "M74,102 V84 A8,8 0 0 1 82,76 H100 " +
                "M176,76 H194 A8,8 0 0 1 202,84 V102 " +
                "M74,174 V192 A8,8 0 0 0 82,200 H100");
            root.Children.Add(new GeometryDrawing(null, cornerPen, corners));

            // 4. 识别文本横条
            root.Children.Add(new GeometryDrawing(
                new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)), null,
                new RectangleGeometry(new Rect(94, 102, 70, 11), 5.5, 5.5)));
            root.Children.Add(new GeometryDrawing(
                new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)), null,
                new RectangleGeometry(new Rect(94, 124, 48, 11), 5.5, 5.5)));
            root.Children.Add(new GeometryDrawing(
                new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)), null,
                new RectangleGeometry(new Rect(94, 146, 32, 11), 5.5, 5.5)));

            // 5. 搜索放大镜
            var lensBrush = new LinearGradientBrush(
                Color.FromArgb(0xEB, 0xE0, 0xF2, 0xFE),
                Color.FromArgb(0xA6, 0xBA, 0xE6, 0xFD),
                new Point(0, 0),
                new Point(1, 1));
            var lensRingPen = new Pen(brandBrush, 12);
            root.Children.Add(new GeometryDrawing(
                lensBrush, lensRingPen,
                new EllipseGeometry(new Point(164, 162), 28, 28)));

            var highlightPen = new Pen(new SolidColorBrush(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF)), 4)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            root.Children.Add(new GeometryDrawing(
                null, highlightPen,
                Geometry.Parse("M150,150 A18,18 0 0 1 172,145")));

            var handlePen = new Pen(new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0x9E)), 14)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            root.Children.Add(new GeometryDrawing(
                null, handlePen,
                new LineGeometry(new Point(184, 182), new Point(203, 201))));

            var image = new DrawingImage(root);
            image.Freeze();
            return image;
        }
    }
}
