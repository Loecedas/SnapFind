using System;
using System.Collections.Generic;
using System.Drawing;

namespace SnapFind.Rapid
{
    internal static class DbNetPostProcessor
    {
        public static List<TextBox> ExtractBoxes(
            ReadOnlySpan<float> probMap,
            int mapW,
            int mapH,
            int origW,
            int origH,
            int padding,
            float ratioW,
            float ratioH,
            float boxThresh,
            float boxScoreThresh,
            float unClipRatio)
        {
            var binary = new byte[mapW * mapH];
            for (int i = 0; i < binary.Length; i++)
            {
                if (probMap[i] > boxThresh) binary[i] = 1;
            }

            List<List<Point>> contours = FindExternalContours(binary, mapW, mapH);
            var boxes = new List<TextBox>();
            const float minSize = 3.0f;

            foreach (List<Point> contour in contours)
            {
                if (contour.Count < 4) continue;

                if (!TryGetMinAreaRect(contour, out PointF[] rectPts, out float minSide)) continue;
                if (minSide < minSize) continue;

                float score = BoxScoreFast(probMap, mapW, mapH, contour);
                if (score < boxScoreThresh) continue;

                PointF[] unclipped = UnClip(rectPts, unClipRatio);
                if (!TryGetMinAreaRect(unclipped, out PointF[] finalRect, out float finalMinSide)) continue;
                if (finalMinSide < minSize + 2f) continue;

                OrderPointsClockwise(finalRect);

                var mapped = new Point[4];
                for (int i = 0; i < 4; i++)
                {
                    int x = (int)MathF.Round(finalRect[i].X / ratioW) - padding;
                    int y = (int)MathF.Round(finalRect[i].Y / ratioH) - padding;
                    mapped[i] = new Point(Math.Clamp(x, 0, origW), Math.Clamp(y, 0, origH));
                }

                boxes.Add(new TextBox { Points = mapped, Score = score });
            }

            return boxes;
        }

        private static List<List<Point>> FindExternalContours(byte[] binary, int width, int height)
        {
            var visited = new bool[width * height];
            var contours = new List<List<Point>>();

            ReadOnlySpan<int> dx = stackalloc int[] { -1, -1, 0, 1, 1, 1, 0, -1 };
            ReadOnlySpan<int> dy = stackalloc int[] { 0, -1, -1, -1, 0, 1, 1, 1 };

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int idx = y * width + x;
                    if (binary[idx] == 0 || visited[idx]) continue;

                    bool leftIsBg = x == 0 || binary[idx - 1] == 0;
                    if (!leftIsBg)
                    {
                        visited[idx] = true;
                        continue;
                    }

                    var contour = TraceMooreContour(binary, width, height, x, y, dx, dy);
                    FloodMarkVisited(binary, visited, width, height, x, y);

                    if (contour.Count >= 4)
                    {
                        contours.Add(contour);
                    }
                }
            }

            return contours;
        }

        private static List<Point> TraceMooreContour(
            byte[] binary, int width, int height, int startX, int startY,
            ReadOnlySpan<int> dx, ReadOnlySpan<int> dy)
        {
            var contour = new List<Point> { new(startX, startY) };
            int cx = startX, cy = startY;
            int backtrackDir = 0;

            int maxSteps = width * height + 16;
            for (int step = 0; step < maxSteps; step++)
            {
                bool found = false;
                int nextX = cx, nextY = cy, nextBacktrack = 0;

                for (int i = 0; i < 8; i++)
                {
                    int dir = (backtrackDir + i) & 7;
                    int nx = cx + dx[dir];
                    int ny = cy + dy[dir];
                    if ((uint)nx < (uint)width && (uint)ny < (uint)height && binary[ny * width + nx] != 0)
                    {
                        nextX = nx;
                        nextY = ny;
                        nextBacktrack = (dir + 5) & 7;
                        found = true;
                        break;
                    }
                }

                if (!found) break;
                if (nextX == startX && nextY == startY && contour.Count > 2) break;

                contour.Add(new Point(nextX, nextY));
                cx = nextX;
                cy = nextY;
                backtrackDir = nextBacktrack;
            }

            return contour;
        }

        private static void FloodMarkVisited(byte[] binary, bool[] visited, int width, int height, int startX, int startY)
        {
            var queue = new Queue<int>();
            int startIdx = startY * width + startX;
            visited[startIdx] = true;
            queue.Enqueue(startIdx);

            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                int x = idx % width;
                int y = idx / width;

                for (int oy = -1; oy <= 1; oy++)
                {
                    int ny = y + oy;
                    if ((uint)ny >= (uint)height) continue;
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        if (ox == 0 && oy == 0) continue;
                        int nx = x + ox;
                        if ((uint)nx >= (uint)width) continue;
                        int nIdx = ny * width + nx;
                        if (binary[nIdx] != 0 && !visited[nIdx])
                        {
                            visited[nIdx] = true;
                            queue.Enqueue(nIdx);
                        }
                    }
                }
            }
        }

        private static bool TryGetMinAreaRect(IReadOnlyList<Point> points, out PointF[] rect, out float minSide)
        {
            var pts = new PointF[points.Count];
            for (int i = 0; i < points.Count; i++) pts[i] = new PointF(points[i].X, points[i].Y);
            return TryGetMinAreaRect(pts, out rect, out minSide);
        }

        private static bool TryGetMinAreaRect(IReadOnlyList<PointF> points, out PointF[] rect, out float minSide)
        {
            rect = Array.Empty<PointF>();
            minSide = 0f;
            if (points.Count < 3) return false;

            List<PointF> hull = ComputeConvexHull(points);
            if (hull.Count < 3) return false;

            double bestArea = double.MaxValue;
            PointF[]? bestRect = null;
            double bestMinSide = 0;

            for (int i = 0; i < hull.Count; i++)
            {
                PointF p1 = hull[i];
                PointF p2 = hull[(i + 1) % hull.Count];
                double ex = p2.X - p1.X;
                double ey = p2.Y - p1.Y;
                double len = Math.Sqrt(ex * ex + ey * ey);
                if (len < 1e-6) continue;

                double ux = ex / len;
                double uy = ey / len;
                double vx = -uy;
                double vy = ux;

                double minU = double.MaxValue, maxU = double.MinValue;
                double minV = double.MaxValue, maxV = double.MinValue;

                foreach (PointF p in hull)
                {
                    double u = p.X * ux + p.Y * uy;
                    double v = p.X * vx + p.Y * vy;
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                }

                double w = maxU - minU;
                double h = maxV - minV;
                double area = w * h;
                if (area < bestArea)
                {
                    bestArea = area;
                    bestMinSide = Math.Min(w, h);
                    bestRect = new[]
                    {
                        new PointF((float)(minU * ux + minV * vx), (float)(minU * uy + minV * vy)),
                        new PointF((float)(maxU * ux + minV * vx), (float)(maxU * uy + minV * vy)),
                        new PointF((float)(maxU * ux + maxV * vx), (float)(maxU * uy + maxV * vy)),
                        new PointF((float)(minU * ux + maxV * vx), (float)(minU * uy + maxV * vy)),
                    };
                }
            }

            if (bestRect == null) return false;
            rect = bestRect;
            minSide = (float)bestMinSide;
            return true;
        }

        private static List<PointF> ComputeConvexHull(IReadOnlyList<PointF> points)
        {
            var sorted = new List<PointF>(points);
            sorted.Sort((a, b) =>
            {
                int cmp = a.X.CompareTo(b.X);
                return cmp != 0 ? cmp : a.Y.CompareTo(b.Y);
            });

            var hull = new List<PointF>(sorted.Count * 2);
            foreach (PointF p in sorted)
            {
                while (hull.Count >= 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }

            int lowerCount = hull.Count;
            for (int i = sorted.Count - 2; i >= 0; i--)
            {
                PointF p = sorted[i];
                while (hull.Count > lowerCount && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }

            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
            return hull;
        }

        private static double Cross(PointF o, PointF a, PointF b)
        {
            return (double)(a.X - o.X) * (b.Y - o.Y) - (double)(a.Y - o.Y) * (b.X - o.X);
        }

        private static float BoxScoreFast(ReadOnlySpan<float> probMap, int mapW, int mapH, List<Point> contour)
        {
            int xmin = int.MaxValue, xmax = int.MinValue;
            int ymin = int.MaxValue, ymax = int.MinValue;

            foreach (Point p in contour)
            {
                if (p.X < xmin) xmin = p.X;
                if (p.X > xmax) xmax = p.X;
                if (p.Y < ymin) ymin = p.Y;
                if (p.Y > ymax) ymax = p.Y;
            }

            xmin = Math.Clamp(xmin, 0, mapW - 1);
            xmax = Math.Clamp(xmax, 0, mapW - 1);
            ymin = Math.Clamp(ymin, 0, mapH - 1);
            ymax = Math.Clamp(ymax, 0, mapH - 1);

            double sum = 0;
            int count = 0;
            for (int y = ymin; y <= ymax; y++)
            {
                int rowOffset = y * mapW;
                for (int x = xmin; x <= xmax; x++)
                {
                    if (PointInPolygon(x, y, contour))
                    {
                        sum += probMap[rowOffset + x];
                        count++;
                    }
                }
            }

            return count > 0 ? (float)(sum / count) : 0f;
        }

        private static bool PointInPolygon(int px, int py, List<Point> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                int yi = poly[i].Y, yj = poly[j].Y;
                int xi = poly[i].X, xj = poly[j].X;
                bool intersect = ((yi > py) != (yj > py)) &&
                                 (px < (double)(xj - xi) * (py - yi) / (yj - yi + 1e-9) + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        private static PointF[] UnClip(PointF[] rect, float unClipRatio)
        {
            OrderPointsClockwise(rect);

            double area = 0;
            double perimeter = 0;
            for (int i = 0; i < 4; i++)
            {
                PointF a = rect[i];
                PointF b = rect[(i + 1) & 3];
                area += (double)a.X * b.Y - (double)b.X * a.Y;
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                perimeter += Math.Sqrt(dx * dx + dy * dy);
            }

            area = Math.Abs(area) * 0.5;
            if (perimeter < 1e-6 || area < 1e-6) return rect;

            double distance = area * unClipRatio / perimeter;

            var result = new PointF[4];
            for (int i = 0; i < 4; i++)
            {
                PointF prev = rect[(i + 3) & 3];
                PointF curr = rect[i];
                PointF next = rect[(i + 1) & 3];

                (double nx1, double ny1) = OutwardNormal(prev, curr);
                (double nx2, double ny2) = OutwardNormal(curr, next);

                double dot = nx1 * nx2 + ny1 * ny2;
                double denom = 1.0 + dot;
                if (Math.Abs(denom) < 1e-4)
                {
                    result[i] = new PointF((float)(curr.X + nx1 * distance), (float)(curr.Y + ny1 * distance));
                }
                else
                {
                    double scale = distance / denom;
                    result[i] = new PointF(
                        (float)(curr.X + (nx1 + nx2) * scale),
                        (float)(curr.Y + (ny1 + ny2) * scale));
                }
            }

            return result;
        }

        private static (double nx, double ny) OutwardNormal(PointF a, PointF b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) return (0, 0);
            return (dy / len, -dx / len);
        }

        private static void OrderPointsClockwise(PointF[] pts)
        {
            Array.Sort(pts, (a, b) =>
            {
                int cmp = a.X.CompareTo(b.X);
                return cmp != 0 ? cmp : a.Y.CompareTo(b.Y);
            });

            PointF tl, bl, tr, br;
            if (pts[0].Y <= pts[1].Y) { tl = pts[0]; bl = pts[1]; }
            else { tl = pts[1]; bl = pts[0]; }

            if (pts[2].Y <= pts[3].Y) { tr = pts[2]; br = pts[3]; }
            else { tr = pts[3]; br = pts[2]; }

            pts[0] = tl;
            pts[1] = tr;
            pts[2] = br;
            pts[3] = bl;
        }
    }
}
