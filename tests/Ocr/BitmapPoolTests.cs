using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading.Tasks;
using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 缩放位图对象池：复用正确性 + 并发安全。
    ///
    /// 池化的动机是避免每次识别新增一份 LOH 大对象；代价是"同一块内存被多人用"，
    /// 所以这里既验证"归还后能被复用"，也验证"两个识别同时租用不会拿到同一块"。
    /// </summary>
    public class BitmapPoolTests
    {
        [Fact]
        public void Return_ThenRent_SameSize_ReusesInstance()
        {
            BitmapPool.Clear();

            Bitmap first = BitmapPool.Rent(320, 200);
            BitmapPool.Return(first);

            Bitmap second = BitmapPool.Rent(320, 200);

            Assert.Same(first, second);
            BitmapPool.Return(second);
            BitmapPool.Clear();
        }

        [Fact]
        public void Rent_DifferentSize_DoesNotReturnStaleBuffer()
        {
            BitmapPool.Clear();

            Bitmap first = BitmapPool.Rent(320, 200);
            BitmapPool.Return(first);

            Bitmap second = BitmapPool.Rent(640, 400);
            try
            {
                Assert.NotSame(first, second);
                Assert.Equal(640, second.Width);
                Assert.Equal(400, second.Height);
            }
            finally
            {
                BitmapPool.Return(second);
                BitmapPool.Clear();
            }
        }

        [Fact]
        public void Pool_KeepsAtMostTwoBuffers()
        {
            BitmapPool.Clear();

            var rented = new List<Bitmap>();
            for (int i = 0; i < 5; i++) rented.Add(BitmapPool.Rent(200 + i, 100));

            foreach (var bmp in rented) BitmapPool.Return(bmp);

            Assert.True(BitmapPool.Count <= 2, $"池里应当最多 2 块，实际 {BitmapPool.Count}");
            BitmapPool.Clear();
        }

        [Fact]
        public void OversizedBitmap_IsNotPooled()
        {
            BitmapPool.Clear();

            // 5000×1000 = 500 万像素，超过 400 万的池化上限
            Bitmap big = BitmapPool.Rent(5000, 1000);
            BitmapPool.Return(big);

            Assert.Equal(0, BitmapPool.Count);
            BitmapPool.Clear();
        }

        [Fact]
        public void ConcurrentRent_ReturnsDistinctBuffers()
        {
            BitmapPool.Clear();

            Bitmap a = BitmapPool.Rent(400, 300);
            Bitmap b = BitmapPool.Rent(400, 300);

            try
            {
                Assert.NotSame(a, b);
            }
            finally
            {
                BitmapPool.Return(a);
                BitmapPool.Return(b);
                BitmapPool.Clear();
            }
        }

        /// <summary>模拟"主识别 + 后台重赛"并发：各自渲染自己的内容，互不覆盖。</summary>
        [Fact]
        public void ConcurrentRender_DoesNotLeakPixelsBetweenCallers()
        {
            BitmapPool.Clear();

            var results = new Color[16];

            Parallel.For(0, results.Length, i =>
            {
                Color fill = Color.FromArgb(255, i * 8, 0, 255 - i * 8);
                Bitmap bmp = BitmapPool.Rent(160, 120);
                try
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(fill);
                    }
                    results[i] = bmp.GetPixel(80, 60);
                }
                finally
                {
                    BitmapPool.Return(bmp);
                }
            });

            for (int i = 0; i < results.Length; i++)
            {
                Color expected = Color.FromArgb(255, i * 8, 0, 255 - i * 8);
                Assert.Equal(expected.R, results[i].R);
                Assert.Equal(expected.B, results[i].B);
            }

            BitmapPool.Clear();
        }
    }
}
