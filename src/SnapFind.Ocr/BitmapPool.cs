using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;

namespace SnapFind
{
    /// <summary>
    /// OCR 缩放位图的小型对象池。
    ///
    /// 一次识别的缩放位图可达 5.8 MB，是 LOH 分配，每次新建都会推高提交内存并诱发 Gen2 GC。
    ///
    /// 约束：只复用完全同尺寸的缓冲（张冠李戴会画错）；容量 2（主识别 + 后台重赛）；
    /// 超过 <see cref="MaxPooledPixels"/> 不进池；拿不到就 new，不因池化失败。
    /// </summary>
    internal static class BitmapPool
    {
        private const int Capacity = 2;

        /// <summary>约 16 MB（400 万像素 × 4 字节）以上不进池。</summary>
        private const long MaxPooledPixels = 4_000_000;

        private static readonly ConcurrentStack<Bitmap> Buffers = new();

        private static int _count;

        /// <summary>取一块 32bppArgb 位图；调用方负责用 <see cref="Return"/> 归还。</summary>
        internal static Bitmap Rent(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));

            while (Buffers.TryPop(out Bitmap? cached))
            {
                Interlocked.Decrement(ref _count);

                if (cached.Width == width && cached.Height == height && cached.PixelFormat == PixelFormat.Format32bppArgb)
                {
                    return cached;
                }

                cached.Dispose();
            }

            return new Bitmap(width, height, PixelFormat.Format32bppArgb);
        }

        /// <summary>归还缓冲；尺寸超限或池已满则直接释放。</summary>
        internal static void Return(Bitmap? bitmap)
        {
            if (bitmap == null) return;

            if (bitmap.PixelFormat != PixelFormat.Format32bppArgb
                || (long)bitmap.Width * bitmap.Height > MaxPooledPixels)
            {
                bitmap.Dispose();
                return;
            }

            if (Interlocked.Increment(ref _count) > Capacity)
            {
                Interlocked.Decrement(ref _count);
                bitmap.Dispose();
                return;
            }

            Buffers.Push(bitmap);
        }

        /// <summary>当前池内缓冲数（测试用）。</summary>
        internal static int Count => Volatile.Read(ref _count);

        /// <summary>释放全部缓冲（测试与闲置卸载时用）。</summary>
        internal static void Clear()
        {
            while (Buffers.TryPop(out Bitmap? cached))
            {
                Interlocked.Decrement(ref _count);
                cached.Dispose();
            }
            Interlocked.Exchange(ref _count, 0);
        }
    }
}
