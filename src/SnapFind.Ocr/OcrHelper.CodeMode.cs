using System;
using System.Collections.Generic;
using System.Linq;
using SnapFind.Rapid;

namespace SnapFind
{
    /// <summary>
    /// 代码/符号场景的补充识别。
    ///
    /// 问题：代码截图里独占一行的 `{`、`}`、`;` 是极窄的小框，DB 检测的输出分数低于默认
    /// `BoxScoreThresh`(0.5)，整框被当噪声丢掉，于是复制出来的代码少了括号。
    ///
    /// 做法：第一轮照旧用默认阈值；若识别结果看起来像代码，再用更宽松的阈值补扫一遍，
    /// 只把"第一轮完全没有覆盖到"的块并进来，已有结果一律不覆盖，避免误检污染正文。
    /// </summary>
    public static partial class OcrHelper
    {
        /// <summary>补充扫描用的宽松选项：放低检测/文本阈值，并让窄框外扩，避免单字符框被丢弃。</summary>
        private static readonly RapidOcrOptions CodeOptions = RapidOcrOptions.Default with
        {
            DoAngle = false,
            MaxSideLen = 1200,
            ImgResize = 1200,
            TextScore = 0.25f,
            BoxScoreThresh = 0.2f,
            BoxThresh = 0.15f,
            UnClipRatio = 1.8f,
            RecMaxDegreeOfParallelism = Math.Min(2, Environment.ProcessorCount)
        };

        /// <summary>
        /// 判断一张截图是否"像代码"：符号密度够高，且能观察到独占的符号行或等宽对齐的左边缘。
        /// 只用于决定是否多跑一轮宽松扫描，判错也只是多花一次推理。
        /// </summary>
        internal static bool LooksLikeCode(IEnumerable<OcrBlockInfo> blocks)
        {
            var texts = blocks
                .Where(block => block != null && !string.IsNullOrWhiteSpace(block.Text))
                .Select(block => block.Text.Trim())
                .ToList();
            if (texts.Count < 3) return false;

            int symbolChars = texts.Sum(text => text.Count(IsCodeSymbol));
            int totalChars = texts.Sum(text => text.Count(c => !char.IsWhiteSpace(c)));
            if (totalChars == 0) return false;

            double symbolRatio = symbolChars / (double)totalChars;
            bool hasStandaloneSymbol = texts.Any(text =>
                text.Length <= 2 && text.All(c => char.IsPunctuation(c) || char.IsSymbol(c)));
            bool alignedLeftEdges = HasAlignedLeftEdges(blocks);

            return symbolRatio >= 0.12 && (hasStandaloneSymbol || alignedLeftEdges);
        }

        /// <summary>
        /// 把补充扫描的结果并入第一轮：只收第一轮没有覆盖到的块（矩形重叠或中心落入已有块都算覆盖）。
        /// </summary>
        internal static List<OcrBlockInfo> MergeRescueBlocks(
            IEnumerable<OcrBlockInfo> primary, IEnumerable<OcrBlockInfo> rescue)
        {
            var merged = primary
                .Where(block => block != null && !string.IsNullOrWhiteSpace(block.Text))
                .ToList();

            foreach (OcrBlockInfo block in rescue)
            {
                if (block == null || string.IsNullOrWhiteSpace(block.Text)) continue;
                if (!IsPlausibleRescue(block)) continue;
                if (merged.Any(existing => IsCovered(existing, block))) continue;
                merged.Add(block);
            }

            return merged;
        }

        private const string CodeSymbols = "{}()[];:,.<>=+-*/|&!?@#$%^~\\\"'_";

        /// <summary>单个/两个符号的判定：只接受白名单内的符号，避免把形近字（J、1、l）当成括号。</summary>
        internal static bool IsPlausibleSymbolText(string? text)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.Length == 0 || value.Length > 2) return false;
            return value.All(c => CodeSymbols.Contains(c));
        }

        /// <summary>
        /// 补充扫描只接受“看上去像代码”的块：单字符必须是常见符号，多字符至少包含一个符号。
        /// 不加这层过滤的话，孤立的 `{` 往往会被重识别成 `J`、`1` 这类字母/数字，插进正文反而是错的。
        /// </summary>
        private static bool IsPlausibleRescue(OcrBlockInfo block)
        {
            string text = (block.Text ?? string.Empty).Trim();
            if (text.Length == 0) return false;
            if (text.Length <= 2) return IsPlausibleSymbolText(text);
            return text.Any(c => CodeSymbols.Contains(c));
        }

        /// <summary>
        /// 把"极窄、识别成乱码"的块按缩进关系推断成 `{` / `}`。
        /// 依据：Allman 风格下独占一行的左括号，其下一行缩进比它深；右括号则上一行缩进比它深。
        /// 只处理宽 ≤ 高×0.6、高≥8px、且识别结果不是合法符号的块，且缩进差需 ≥ 0.8 个字宽。
        /// </summary>
        internal static void InferBraces(List<OcrBlockInfo> candidates, IEnumerable<OcrBlockInfo> context)
        {
            if (candidates == null || candidates.Count == 0) return;

            var narrow = candidates.Where(IsNarrowGarbage).ToList();
            if (narrow.Count == 0) return;

            var neighbors = context
                .Where(block => block != null && !string.IsNullOrWhiteSpace(block.Text) && !IsNarrowGarbage(block))
                .ToList();
            if (neighbors.Count == 0) return;

            var heights = neighbors.Select(block => block.Height).Where(h => h > 0).OrderBy(h => h).ToList();
            double medianHeight = heights.Count == 0 ? 14 : heights[heights.Count / 2];
            double charWidth = Math.Max(2, medianHeight * 0.55);

            foreach (OcrBlockInfo block in narrow)
            {
                OcrBlockInfo? below = neighbors.Where(b => b.Y > block.Bottom).OrderBy(b => b.Y).FirstOrDefault();
                OcrBlockInfo? above = neighbors.Where(b => b.Bottom < block.Y).OrderByDescending(b => b.Bottom).FirstOrDefault();

                if (below != null && below.X - block.X >= charWidth * 0.8)
                {
                    block.Text = "{";
                }
                else if (above != null && above.X - block.X >= charWidth * 0.8)
                {
                    block.Text = "}";
                }
            }
        }

        private static bool IsNarrowGarbage(OcrBlockInfo block)
        {
            if (block == null || block.Width <= 0 || block.Height < 8) return false;
            if (block.Width > block.Height * 0.6) return false;
            if (IsPlausibleSymbolText(block.Text)) return false;
            return (block.Text ?? string.Empty).Trim().Length <= 2;
        }

        private static bool IsCodeSymbol(char c) =>
            !char.IsWhiteSpace(c) && !char.IsLetterOrDigit(c) && c < 0x2E80;

        private static bool HasAlignedLeftEdges(IEnumerable<OcrBlockInfo> blocks)
        {
            var list = blocks.Where(block => block != null && !string.IsNullOrWhiteSpace(block.Text)).ToList();
            if (list.Count < 3) return false;

            double tolerance = Math.Max(2, MedianHeight(list) * 0.5);
            var clusters = new List<(double X, int Count)>();
            foreach (OcrBlockInfo block in list)
            {
                int index = clusters.FindIndex(cluster => Math.Abs(cluster.X - block.X) <= tolerance);
                if (index >= 0) clusters[index] = (clusters[index].X, clusters[index].Count + 1);
                else clusters.Add((block.X, 1));
            }

            return clusters.Any(cluster => cluster.Count >= Math.Max(3, (int)Math.Round(list.Count * 0.4)));
        }

        private static double MedianHeight(List<OcrBlockInfo> blocks)
        {
            var heights = blocks.Select(block => block.Height).Where(h => h > 0).OrderBy(h => h).ToList();
            return heights.Count == 0 ? 14 : heights[heights.Count / 2];
        }

        private static bool IsCovered(OcrBlockInfo existing, OcrBlockInfo candidate)
        {
            double centerX = candidate.X + candidate.Width / 2;
            double centerY = candidate.Y + candidate.Height / 2;
            bool centerInside = centerX >= existing.X && centerX <= existing.Right
                && centerY >= existing.Y && centerY <= existing.Bottom;
            return centerInside || IntersectionOverUnion(existing, candidate) > 0.2;
        }

        private static double IntersectionOverUnion(OcrBlockInfo a, OcrBlockInfo b)
        {
            double left = Math.Max(a.X, b.X);
            double top = Math.Max(a.Y, b.Y);
            double right = Math.Min(a.Right, b.Right);
            double bottom = Math.Min(a.Bottom, b.Bottom);
            if (right <= left || bottom <= top) return 0;

            double intersection = (right - left) * (bottom - top);
            double union = Math.Max(0, a.Width) * Math.Max(0, a.Height)
                + Math.Max(0, b.Width) * Math.Max(0, b.Height) - intersection;
            return union <= 0 ? 0 : intersection / union;
        }
    }
}
