using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SnapFind
{
    public class OcrBlockInfo
    {
        public string Text { get; set; } = string.Empty;
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Right => X + Width;
        public double Bottom => Y + Height;
        public double CenterY => Y + Height / 2.0;
    }

    public static class OcrLayoutEngine
    {
        private sealed class AssembledLine
        {
            public string Text { get; set; } = string.Empty;
            public double MinX { get; set; }
            public double MaxX { get; set; }
            public double MinY { get; set; }
            public double MaxY { get; set; }
            public double Width => Math.Max(0, MaxX - MinX);
            public double Height => Math.Max(0, MaxY - MinY);
        }

        public static string FormatBlocks(IEnumerable<OcrBlockInfo> rawBlocks, bool smartParagraphMerge = false)
        {
            if (rawBlocks == null) return string.Empty;

            var blocks = rawBlocks
                .Where(block => block != null && !string.IsNullOrWhiteSpace(block.Text))
                .OrderBy(block => block.CenterY)
                .ThenBy(block => block.X)
                .ToList();
            if (blocks.Count == 0) return string.Empty;

            var lines = GroupVisualLines(blocks);
            var assembledLines = lines
                .Select(AssembleHorizontalLine)
                .Where(line => !string.IsNullOrWhiteSpace(line.Text))
                .ToList();
            if (assembledLines.Count == 0) return string.Empty;

            double left = assembledLines.Min(line => line.MinX);
            double characterWidth = Math.Max(1, assembledLines
                .Select(line => line.Height)
                .Where(height => height > 0)
                .DefaultIfEmpty(16)
                .Median() * 0.55);

            // 居中排版（如网页卡片、标题+按钮）每行中心 X 基本对齐而左边缘参差不齐，此时不应在行首硬补缩进空格。
            if (IsCenteredLayout(assembledLines, characterWidth))
            {
                return string.Join(Environment.NewLine, assembledLines.Select(line => line.Text.Trim())).TrimEnd();
            }

            // 常见前置 SVG 图标/徽章（约 1~2 个字符宽度）会被 OCR 忽略，导致该行 MinX 略微右移；
            // 仅当偏移明显大于图标占位宽度时才视作有意义的缩进。
            double minIndentOffset = characterWidth * 2.3;

            return string.Join(Environment.NewLine, assembledLines.Select(line =>
            {
                double offset = Math.Max(0, line.MinX - left);
                if (offset < minIndentOffset)
                {
                    return line.Text.Trim();
                }

                int indentColumns = (int)Math.Round(offset / characterWidth);
                string indent = new string(' ', Math.Min(24, indentColumns));
                return indent + line.Text.Trim();
            })).TrimEnd();
        }

        private static bool IsCenteredLayout(List<AssembledLine> lines, double characterWidth)
        {
            if (lines.Count < 2) return false;

            double minWidth = lines.Min(l => l.Width);
            double maxWidth = lines.Max(l => l.Width);
            if (maxWidth - minWidth < characterWidth * 4) return false;

            double left = lines.Min(l => l.MinX);
            int leftAlignedCount = lines.Count(l => l.MinX - left <= characterWidth);
            if (leftAlignedCount > 1 && leftAlignedCount * 2 >= lines.Count) return false;

            double maxLeftDrift = lines.Max(l => l.MinX - left);
            double medianCenter = lines.Select(l => (l.MinX + l.MaxX) / 2.0).Median();
            double maxCenterDrift = lines.Max(l => Math.Abs((l.MinX + l.MaxX) / 2.0 - medianCenter));
            return maxCenterDrift <= characterWidth && maxLeftDrift > maxCenterDrift * 2.0;
        }

        private static List<List<OcrBlockInfo>> GroupVisualLines(List<OcrBlockInfo> blocks)
        {
            var lines = new List<List<OcrBlockInfo>>();
            foreach (var block in blocks)
            {
                double blockHeight = block.Height > 0 ? block.Height : 15;
                var matchingLine = lines.FirstOrDefault(line =>
                {
                    double lineCenter = line.Average(item => item.CenterY);
                    double lineHeight = line.Average(item => item.Height > 0 ? item.Height : 15);
                    return Math.Abs(block.CenterY - lineCenter) < Math.Min(blockHeight, lineHeight) * 0.55;
                });

                if (matchingLine == null)
                {
                    lines.Add(new List<OcrBlockInfo> { block });
                    continue;
                }

                matchingLine.Add(block);
            }

            return lines
                .OrderBy(line => line.Average(block => block.CenterY))
                .Select(line => line.OrderBy(block => block.X).ToList())
                .ToList();
        }

        private static AssembledLine AssembleHorizontalLine(List<OcrBlockInfo> blocks)
        {
            var text = new StringBuilder();
            OcrBlockInfo? previous = null;
            foreach (var block in blocks)
            {
                string currentText = NormalizeBlockText(block.Text);
                if (string.IsNullOrWhiteSpace(currentText)) continue;

                if (previous != null && text.Length > 0)
                {
                    string previousText = NormalizeBlockText(previous.Text);
                    double gap = block.X - previous.Right;
                    double characterHeight = Math.Max(block.Height, previous.Height);
                    if (ShouldAddHorizontalSpace(previousText, currentText, gap, characterHeight))
                    {
                        text.Append(' ');
                    }
                }

                text.Append(currentText);
                previous = block;
            }

            return new AssembledLine
            {
                Text = text.ToString(),
                MinX = blocks.Min(block => block.X),
                MaxX = blocks.Max(block => block.Right),
                MinY = blocks.Min(block => block.Y),
                MaxY = blocks.Max(block => block.Bottom)
            };
        }

        private static string NormalizeBlockText(string? text)
        {
            return (text ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Trim();
        }

        private static bool ShouldAddHorizontalSpace(string previous, string current, double gap, double characterHeight)
        {
            if (string.IsNullOrEmpty(previous) || string.IsNullOrEmpty(current)) return false;
            char lastCharacter = previous[^1];
            char firstCharacter = current[0];
            if (char.IsWhiteSpace(lastCharacter) || char.IsWhiteSpace(firstCharacter)) return false;

            bool previousIsCjk = IsCjk(lastCharacter);
            bool currentIsCjk = IsCjk(firstCharacter);
            if (previousIsCjk && currentIsCjk)
            {
                return gap > characterHeight * 0.8;
            }

            return gap > characterHeight * 0.25;
        }

        public static bool IsCjk(char c)
        {
            return (c >= 0x4E00 && c <= 0x9FFF) ||
                   (c >= 0x3400 && c <= 0x4DBF) ||
                   (c >= 0x3040 && c <= 0x309F) ||
                   (c >= 0x30A0 && c <= 0x30FF) ||
                   (c >= 0xAC00 && c <= 0xD7AF) ||
                   (c >= 0x3000 && c <= 0x303F) ||
                   (c >= 0xFF00 && c <= 0xFFEF);
        }

        public static bool IsTerminalPunctuation(string text)
        {
            string trimmed = (text ?? string.Empty).TrimEnd();
            if (trimmed.Length == 0) return false;

            char last = trimmed[^1];
            if (trimmed.Length >= 2 && "”’\"'」』".IndexOf(last) >= 0)
            {
                last = trimmed[^2];
            }

            if (last == '.' && IsDottedAbbreviation(trimmed))
            {
                return false;
            }

            return "。！？；!?.".IndexOf(last) >= 0;
        }

        private static bool IsDottedAbbreviation(string text)
        {
            string token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
            if (token.Count(character => character == '.') < 2) return false;
            return token.All(character => char.IsLetter(character) || character == '.');
        }

        public static string MergeParagraphLines(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return string.Empty;
            string normalized = rawText.Replace("\r\n", "\n").Replace('\r', '\n');
            return string.Join("\n", normalized.Split('\n').Select(line => line.TrimEnd())).TrimEnd();
        }
    }

    internal static class OcrLayoutEnumerableExtensions
    {
        public static double Median(this IEnumerable<double> values)
        {
            var ordered = values.OrderBy(value => value).ToList();
            return ordered.Count == 0 ? 0 : ordered[ordered.Count / 2];
        }
    }
}
