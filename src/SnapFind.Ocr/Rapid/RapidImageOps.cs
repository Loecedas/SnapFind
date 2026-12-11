using System;
using System.Drawing;
using System.Drawing.Imaging;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SnapFind.Rapid
{
    internal sealed class BgraImage
    {
        public int Width { get; }
        public int Height { get; }
        public int Stride { get; }
        public byte[] Pixels { get; }

        public BgraImage(int width, int height)
        {
            Width = width;
            Height = height;
            Stride = width * 4;
            Pixels = new byte[height * Stride];
        }

        public static unsafe BgraImage FromBitmap(Bitmap bitmap)
        {
            Bitmap source = bitmap;
            Bitmap? normalized = null;
            BitmapData? data = null;

            try
            {
                if (bitmap.PixelFormat != PixelFormat.Format32bppArgb)
                {
                    normalized = bitmap.Clone(
                        new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                        PixelFormat.Format32bppArgb);
                    source = normalized;
                }

                var result = new BgraImage(source.Width, source.Height);
                data = source.LockBits(
                    new Rectangle(0, 0, source.Width, source.Height),
                    ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppArgb);

                byte* srcBase = (byte*)data.Scan0;
                fixed (byte* dstBase = result.Pixels)
                {
                    if (data.Stride == result.Stride && data.Stride > 0)
                    {
                        long totalBytes = (long)result.Stride * source.Height;
                        Buffer.MemoryCopy(srcBase, dstBase, totalBytes, totalBytes);
                    }
                    else
                    {
                        int copyBytes = Math.Min(Math.Abs(data.Stride), result.Stride);
                        for (int y = 0; y < source.Height; y++)
                        {
                            Buffer.MemoryCopy(
                                srcBase + (long)y * data.Stride,
                                dstBase + (long)y * result.Stride,
                                result.Stride,
                                copyBytes);
                        }
                    }
                }

                return result;
            }
            finally
            {
                if (data != null)
                {
                    source.UnlockBits(data);
                }
                normalized?.Dispose();
            }
        }
    }

    internal static class RapidImageOps
    {
        public static unsafe DenseTensor<float> PrepareDetTensor(
            BgraImage src,
            int padding,
            int maxSideLen,
            float[] mean,
            float[] std,
            out int paddedW,
            out int paddedH,
            out int dstW,
            out int dstH,
            out float ratioW,
            out float ratioH)
        {
            paddedW = src.Width + padding * 2;
            paddedH = src.Height + padding * 2;

            int maxDim = Math.Max(paddedW, paddedH);
            float scale = 1.0f;
            if (maxSideLen > 0 && maxDim > maxSideLen)
            {
                scale = (float)maxSideLen / maxDim;
            }

            int rawDstW = (int)(paddedW * scale);
            int rawDstH = (int)(paddedH * scale);
            dstW = Math.Max(32, (int)Math.Round(rawDstW / 32.0) * 32);
            dstH = Math.Max(32, (int)Math.Round(rawDstH / 32.0) * 32);

            ratioW = (float)dstW / paddedW;
            ratioH = (float)dstH / paddedH;

            var tensor = new DenseTensor<float>(new[] { 1, 3, dstH, dstW });
            Span<float> buf = tensor.Buffer.Span;
            int planeSize = dstH * dstW;

            float invStd0 = 1.0f / std[0];
            float invStd1 = 1.0f / std[1];
            float invStd2 = 1.0f / std[2];
            float mean0 = mean[0];
            float mean1 = mean[1];
            float mean2 = mean[2];

            float scaleX = (float)paddedW / dstW;
            float scaleY = (float)paddedH / dstH;
            int srcW = src.Width;
            int srcH = src.Height;
            int srcStride = src.Stride;
            fixed (byte* srcBase = src.Pixels)
            fixed (float* dstBase = buf)
            {
                float* bPlane = dstBase;
                float* gPlane = dstBase + planeSize;
                float* rPlane = dstBase + planeSize * 2;

                for (int y = 0; y < dstH; y++)
                {
                    float fy = (y + 0.5f) * scaleY - 0.5f - padding;
                    int y0 = (int)MathF.Floor(fy);
                    int y1 = y0 + 1;
                    float wy1 = fy - y0;
                    float wy0 = 1.0f - wy1;
                    bool yInside = (uint)y0 < (uint)(srcH - 1);

                    int rowOffset = y * dstW;
                    byte* row0 = yInside ? srcBase + (long)y0 * srcStride : null;
                    byte* row1 = yInside ? row0 + srcStride : null;

                    for (int x = 0; x < dstW; x++)
                    {
                        float fx = (x + 0.5f) * scaleX - 0.5f - padding;
                        int x0 = (int)MathF.Floor(fx);
                        float wx1 = fx - x0;
                        float wx0 = 1.0f - wx1;

                        float b, g, r;
                        if (yInside && (uint)x0 < (uint)(srcW - 1))
                        {
                            byte* p00 = row0 + x0 * 4;
                            byte* p10 = p00 + 4;
                            byte* p01 = row1 + x0 * 4;
                            byte* p11 = p01 + 4;

                            float w00 = wx0 * wy0;
                            float w10 = wx1 * wy0;
                            float w01 = wx0 * wy1;
                            float w11 = wx1 * wy1;

                            b = p00[0] * w00 + p10[0] * w10 + p01[0] * w01 + p11[0] * w11;
                            g = p00[1] * w00 + p10[1] * w10 + p01[1] * w01 + p11[1] * w11;
                            r = p00[2] * w00 + p10[2] * w10 + p01[2] * w01 + p11[2] * w11;
                        }
                        else
                        {
                            int x1 = x0 + 1;
                            SampleBgrWithWhitePadding(srcBase, srcW, srcH, srcStride, x0, y0, out float b00, out float g00, out float r00);
                            SampleBgrWithWhitePadding(srcBase, srcW, srcH, srcStride, x1, y0, out float b10, out float g10, out float r10);
                            SampleBgrWithWhitePadding(srcBase, srcW, srcH, srcStride, x0, y1, out float b01, out float g01, out float r01);
                            SampleBgrWithWhitePadding(srcBase, srcW, srcH, srcStride, x1, y1, out float b11, out float g11, out float r11);

                            float w00 = wx0 * wy0;
                            float w10 = wx1 * wy0;
                            float w01 = wx0 * wy1;
                            float w11 = wx1 * wy1;

                            b = b00 * w00 + b10 * w10 + b01 * w01 + b11 * w11;
                            g = g00 * w00 + g10 * w10 + g01 * w01 + g11 * w11;
                            r = r00 * w00 + r10 * w10 + r01 * w01 + r11 * w11;
                        }

                        int idx = rowOffset + x;
                        bPlane[idx] = (b - mean0) * invStd0;
                        gPlane[idx] = (g - mean1) * invStd1;
                        rPlane[idx] = (r - mean2) * invStd2;
                    }
                }
            }

            return tensor;
        }

        private static unsafe void SampleBgrWithWhitePadding(
            byte* pixels, int width, int height, int stride, int x, int y,
            out float b, out float g, out float r)
        {
            if ((uint)x >= (uint)width || (uint)y >= (uint)height)
            {
                b = 255f;
                g = 255f;
                r = 255f;
                return;
            }

            byte* p = pixels + (long)y * stride + x * 4;
            b = p[0];
            g = p[1];
            r = p[2];
        }

        public static BgraImage WarpPerspectiveCrop(BgraImage src, Point[] boxPoints)
        {
            int cropW = Math.Max(1, (int)MathF.Round(MathF.Max(
                Dist(boxPoints[0], boxPoints[1]),
                Dist(boxPoints[2], boxPoints[3]))));
            int cropH = Math.Max(1, (int)MathF.Round(MathF.Max(
                Dist(boxPoints[0], boxPoints[3]),
                Dist(boxPoints[1], boxPoints[2]))));

            bool rotate90 = cropH >= cropW * 1.5f;
            int outW = rotate90 ? cropH : cropW;
            int outH = rotate90 ? cropW : cropH;

            double[] uPts = rotate90
                ? new double[] { 0, 0, outW - 1, outW - 1 }
                : new double[] { 0, outW - 1, outW - 1, 0 };
            double[] vPts = rotate90
                ? new double[] { outH - 1, 0, 0, outH - 1 }
                : new double[] { 0, 0, outH - 1, outH - 1 };

            double[] sx = { boxPoints[0].X, boxPoints[1].X, boxPoints[2].X, boxPoints[3].X };
            double[] sy = { boxPoints[0].Y, boxPoints[1].Y, boxPoints[2].Y, boxPoints[3].Y };

            double[] h = ComputeHomography(uPts, vPts, sx, sy);

            var dst = new BgraImage(outW, outH);
            byte[] srcPixels = src.Pixels;
            byte[] dstPixels = dst.Pixels;
            int srcW = src.Width;
            int srcH = src.Height;
            int srcStride = src.Stride;

            for (int v = 0; v < outH; v++)
            {
                int dstRow = v * dst.Stride;
                for (int u = 0; u < outW; u++)
                {
                    double denom = h[6] * u + h[7] * v + 1.0;
                    if (Math.Abs(denom) < 1e-9) denom = 1e-9;
                    float fx = (float)((h[0] * u + h[1] * v + h[2]) / denom);
                    float fy = (float)((h[3] * u + h[4] * v + h[5]) / denom);

                    int x0 = Math.Clamp((int)MathF.Floor(fx), 0, srcW - 1);
                    int y0 = Math.Clamp((int)MathF.Floor(fy), 0, srcH - 1);
                    int x1 = Math.Clamp(x0 + 1, 0, srcW - 1);
                    int y1 = Math.Clamp(y0 + 1, 0, srcH - 1);

                    float wx = Math.Clamp(fx - x0, 0f, 1f);
                    float wy = Math.Clamp(fy - y0, 0f, 1f);

                    int o00 = y0 * srcStride + x0 * 4;
                    int o10 = y0 * srcStride + x1 * 4;
                    int o01 = y1 * srcStride + x0 * 4;
                    int o11 = y1 * srcStride + x1 * 4;

                    float w00 = (1f - wx) * (1f - wy);
                    float w10 = wx * (1f - wy);
                    float w01 = (1f - wx) * wy;
                    float w11 = wx * wy;

                    int dOff = dstRow + u * 4;
                    dstPixels[dOff] = (byte)Math.Clamp(srcPixels[o00] * w00 + srcPixels[o10] * w10 + srcPixels[o01] * w01 + srcPixels[o11] * w11 + 0.5f, 0f, 255f);
                    dstPixels[dOff + 1] = (byte)Math.Clamp(srcPixels[o00 + 1] * w00 + srcPixels[o10 + 1] * w10 + srcPixels[o01 + 1] * w01 + srcPixels[o11 + 1] * w11 + 0.5f, 0f, 255f);
                    dstPixels[dOff + 2] = (byte)Math.Clamp(srcPixels[o00 + 2] * w00 + srcPixels[o10 + 2] * w10 + srcPixels[o01 + 2] * w01 + srcPixels[o11 + 2] * w11 + 0.5f, 0f, 255f);
                    dstPixels[dOff + 3] = 255;
                }
            }

            return dst;
        }

        public static BgraImage Rotate180(BgraImage src)
        {
            var dst = new BgraImage(src.Width, src.Height);
            int w = src.Width;
            int h = src.Height;
            for (int y = 0; y < h; y++)
            {
                int srcRow = y * src.Stride;
                int dstRow = (h - 1 - y) * dst.Stride;
                for (int x = 0; x < w; x++)
                {
                    int sOff = srcRow + x * 4;
                    int dOff = dstRow + (w - 1 - x) * 4;
                    dst.Pixels[dOff] = src.Pixels[sOff];
                    dst.Pixels[dOff + 1] = src.Pixels[sOff + 1];
                    dst.Pixels[dOff + 2] = src.Pixels[sOff + 2];
                    dst.Pixels[dOff + 3] = src.Pixels[sOff + 3];
                }
            }
            return dst;
        }

        public static DenseTensor<float> PrepareRecTensor(BgraImage crop, int dstHeight, int? fixedWidth = null)
        {
            int dstWidth = fixedWidth ?? Math.Max(1, (int)Math.Ceiling(dstHeight * (double)crop.Width / Math.Max(1, crop.Height)));
            var tensor = new DenseTensor<float>(new[] { 1, 3, dstHeight, dstWidth });
            Span<float> buf = tensor.Buffer.Span;
            int planeSize = dstHeight * dstWidth;

            const float invStd = 1.0f / 127.5f;
            float scaleX = (float)crop.Width / dstWidth;
            float scaleY = (float)crop.Height / dstHeight;
            byte[] pixels = crop.Pixels;
            int srcW = crop.Width;
            int srcH = crop.Height;
            int srcStride = crop.Stride;

            for (int y = 0; y < dstHeight; y++)
            {
                float fy = (y + 0.5f) * scaleY - 0.5f;
                int y0 = Math.Clamp((int)MathF.Floor(fy), 0, srcH - 1);
                int y1 = Math.Clamp(y0 + 1, 0, srcH - 1);
                float wy = Math.Clamp(fy - y0, 0f, 1f);

                int rowOffset = y * dstWidth;
                for (int x = 0; x < dstWidth; x++)
                {
                    float fx = (x + 0.5f) * scaleX - 0.5f;
                    int x0 = Math.Clamp((int)MathF.Floor(fx), 0, srcW - 1);
                    int x1 = Math.Clamp(x0 + 1, 0, srcW - 1);
                    float wx = Math.Clamp(fx - x0, 0f, 1f);

                    int o00 = y0 * srcStride + x0 * 4;
                    int o10 = y0 * srcStride + x1 * 4;
                    int o01 = y1 * srcStride + x0 * 4;
                    int o11 = y1 * srcStride + x1 * 4;

                    float w00 = (1f - wx) * (1f - wy);
                    float w10 = wx * (1f - wy);
                    float w01 = (1f - wx) * wy;
                    float w11 = wx * wy;

                    float b = pixels[o00] * w00 + pixels[o10] * w10 + pixels[o01] * w01 + pixels[o11] * w11;
                    float g = pixels[o00 + 1] * w00 + pixels[o10 + 1] * w10 + pixels[o01 + 1] * w01 + pixels[o11 + 1] * w11;
                    float r = pixels[o00 + 2] * w00 + pixels[o10 + 2] * w10 + pixels[o01 + 2] * w01 + pixels[o11 + 2] * w11;

                    int idx = rowOffset + x;
                    buf[idx] = (b - 127.5f) * invStd;
                    buf[planeSize + idx] = (g - 127.5f) * invStd;
                    buf[planeSize * 2 + idx] = (r - 127.5f) * invStd;
                }
            }

            return tensor;
        }

        private static float Dist(Point a, Point b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        private static double[] ComputeHomography(double[] ux, double[] vy, double[] sx, double[] sy)
        {
            var a = new double[8, 9];
            for (int i = 0; i < 4; i++)
            {
                double u = ux[i], v = vy[i], x = sx[i], y = sy[i];
                int r1 = i * 2;
                int r2 = i * 2 + 1;

                a[r1, 0] = u; a[r1, 1] = v; a[r1, 2] = 1;
                a[r1, 6] = -x * u; a[r1, 7] = -x * v; a[r1, 8] = x;

                a[r2, 3] = u; a[r2, 4] = v; a[r2, 5] = 1;
                a[r2, 6] = -y * u; a[r2, 7] = -y * v; a[r2, 8] = y;
            }

            for (int col = 0; col < 8; col++)
            {
                int pivot = col;
                double maxVal = Math.Abs(a[col, col]);
                for (int row = col + 1; row < 8; row++)
                {
                    double val = Math.Abs(a[row, col]);
                    if (val > maxVal) { maxVal = val; pivot = row; }
                }

                if (pivot != col)
                {
                    for (int k = col; k < 9; k++)
                    {
                        (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
                    }
                }

                double div = a[col, col];
                if (Math.Abs(div) < 1e-12) continue;

                for (int k = col; k < 9; k++) a[col, k] /= div;

                for (int row = 0; row < 8; row++)
                {
                    if (row == col) continue;
                    double factor = a[row, col];
                    if (Math.Abs(factor) < 1e-12) continue;
                    for (int k = col; k < 9; k++)
                    {
                        a[row, k] -= factor * a[col, k];
                    }
                }
            }

            var h = new double[8];
            for (int i = 0; i < 8; i++) h[i] = a[i, 8];
            return h;
        }
    }
}
