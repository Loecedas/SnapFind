using System.Windows;
using Xunit;
using Point = System.Windows.Point;

namespace SnapFind.Tests
{
    public class ToastWindowTests
    {
        [Fact]
        public void ComputePlacement_WithAnchorWindow_CentersNearWindowBottom()
        {
            var workArea = new Rect(0, 0, 1920, 1040);
            var anchor = new Rect(400, 150, 900, 740);

            Point pos = ToastWindow.ComputePlacement(anchor, workArea, toastWidth: 300, toastHeight: 56);

            // 水平居中于锚点窗口：400 + (900 - 300) / 2 = 700
            Assert.Equal(700, pos.X);
            // 底部上移 16px：890 - 56 - 16 = 818
            Assert.Equal(818, pos.Y);
        }

        [Fact]
        public void ComputePlacement_WithoutAnchorWindow_PlacesAtWorkAreaBottomRight()
        {
            var workArea = new Rect(0, 0, 1920, 1040);

            Point pos = ToastWindow.ComputePlacement(null, workArea, toastWidth: 300, toastHeight: 56);

            Assert.Equal(1920 - 300 - 16, pos.X);
            Assert.Equal(1040 - 56 - 16, pos.Y);
        }

        [Fact]
        public void ComputePlacement_AnchorPartiallyOffScreen_ClampsInsideWorkArea()
        {
            var workArea = new Rect(0, 0, 1280, 720);
            var anchor = new Rect(1000, 600, 600, 400);

            Point pos = ToastWindow.ComputePlacement(anchor, workArea, toastWidth: 300, toastHeight: 56);

            Assert.True(pos.X <= workArea.Right - 300 - 16);
            Assert.True(pos.Y <= workArea.Bottom - 56 - 16);
        }
    }
}
